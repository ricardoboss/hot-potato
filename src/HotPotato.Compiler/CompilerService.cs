using System.Collections.Concurrent;
using HotPotato.Compiler.Caching;
using HotPotato.Compiler.Ir;
using HotPotato.Compiler.Semantics;
using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler;

public sealed partial class CompilerService(string? target = null)
{
	private static readonly ConcurrentDictionary<string, Lazy<SdkDeclarationSet>> sdkDeclarations =
		new(StringComparer.Ordinal);
	private readonly TargetManifest? selectedTarget = target is null ? null : TargetManifest.Get(target);

	private SdkDeclarationSet SdkDeclarations =>
		sdkDeclarations.GetOrAdd(selectedTarget?.Id ?? "", _ => new(() => LoadSdk(selectedTarget))).Value;

	public CompilationResult Compile(string text, string? path = null, bool reportUnusedImports = false) =>
		Compile(new HotPotatoParserService().Parse(text, path), reportUnusedImports);

	public CompilationResult Compile(ParseResult parsed, bool reportUnusedImports = false) =>
		CompileCore([(ParsedSource.From(parsed), null)], reportUnusedImports: reportUnusedImports);

	public CompilationResult Compile(
		IReadOnlyList<ProjectSource> sources,
		IReadOnlyDictionary<ApplicationResourceLimit, uint>? limits = null,
		CompilationCache? cache = null,
		bool reportUnusedImports = false)
	{
		cache?.Prepare(sources);
		var parser = new HotPotatoParserService();
		var result = CompileCore([
				.. sources.Select(source => (
					cache?.Parse(source, parser) ??
					ParsedSource.From(parser.Parse(source.Source.Text, source.Source.Path)),
					(ProjectSource?)source)),
			],
			cache,
			reportUnusedImports);

		if (result.Program is not { } program || limits is null || limits.Count == 0)
			return result;

		program = program with
		{
			ResourceLimits = limits,
		};
		var diagnostics = ResourceLimitAnalyzer.Analyze(program);

		return result with
		{
			Program = diagnostics.All(diagnostic => diagnostic.IsWarning) ? program : null,
			Diagnostics = [.. result.Diagnostics, .. diagnostics],
		};
	}

	private Declarations CollectDeclarations(
		IReadOnlyList<(AstNode Ast, ProjectSource? Project)> units,
		List<SyntaxDiagnostic> diagnostics,
		bool editorAnalysis = false,
		bool reportUnusedImports = false)
	{
		var declarations = new Declarations(diagnostics, editorAnalysis, reportUnusedImports);
		var (sdkUnits, sdkDiagnostics) = SdkDeclarations;
		diagnostics.AddRange(sdkDiagnostics);
		foreach (var (ast, project) in sdkUnits)
			declarations.PredeclareValueTypes(ast, project, trustedSdk: true);
		foreach (var (ast, project) in sdkUnits)
			declarations.Collect(ast, project, trustedSdk: true);
		foreach (var (ast, project) in units)
			declarations.PredeclareValueTypes(ast, project);
		foreach (var (ast, project) in units)
			declarations.Collect(ast, project);
		declarations.ValidateImports();

		return declarations;
	}

	private CompilationResult CompileCore(
		IReadOnlyList<(ParsedSource Parsed, ProjectSource? Project)> units,
		CompilationCache? cache = null,
		bool reportUnusedImports = false)
	{
		var source = units.Count == 0 ? new("") : units[0].Parsed.Source;
		var diagnostics = units.SelectMany(unit => unit.Parsed.Diagnostics).ToList();
		var asts = units.Select(unit => (unit.Parsed.Ast, unit.Project))
			.Where(unit => unit.Ast is not null)
			.Select(unit => (Ast: unit.Ast!, unit.Project))
			.ToList();
		reportUnusedImports &= asts.Any(unit => unit.Ast.Children.Any(node => node.Kind == AstKind.Import));
		// Cached IR does not record the semantic lookups that chose imported symbols.
		if (reportUnusedImports)
			cache = null;

		var declarations = CollectDeclarations(asts, diagnostics, reportUnusedImports: reportUnusedImports);
		var (sdkUnits, _) = SdkDeclarations;

		foreach (var component in declarations.Components.Values)
		foreach (var field in component.Fields.Values.Where(field => field.DebugReadable))
			if (declarations.Functions.ContainsKey($"{component.Name}.{field.Field.Name}"))
				diagnostics.Add(new("HP2003",
					$"Debug getter '{component.Name}.{field.Field.Name}' conflicts with a function.",
					field.Declaration.Span));

		if (diagnostics.Count != 0)
			return new(source, null, diagnostics);

		var keys = cache is null
			? null
			: new CompilationCacheKeys(
				[.. asts.Where(unit => unit.Project is not null).Select(unit => (unit.Ast!, unit.Project!))],
				sdkUnits);
		var functions = CachedFunctionLowering.Lower(declarations, diagnostics, cache, keys);

		ComponentEffects.Validate(functions, declarations, diagnostics);
		var initializers = new Dictionary<string, IrFunction>(StringComparer.Ordinal);

		var defaults = declarations.Functions.Values
			.SelectMany(function => function.Parameters.Where(parameter => parameter.DefaultValue is not null)
				.Select(parameter => new GlobalSymbol(parameter.DefaultKey(function.Name),
					parameter.Type.Scalar!.Value,
					parameter.Declaration,
					parameter.DefaultValue!,
					function.Scope)))
			.ToDictionary(global => global.Name, StringComparer.Ordinal);

		Dictionary<string, IReadOnlyList<string>> configurationDefaults = new(StringComparer.Ordinal);

		foreach (var component in declarations.Components.Values)
		foreach (var property in component.Configuration.Values)
			if (property.Initializer is { } expression)
			{
				var name = component.ConfigurationDefault(property);
				var body = new AstNode(AstKind.Block,
					expression.Span,
					null,
					[new(AstKind.Return, expression.Span, null, [expression])]);
				var symbol = new FunctionSymbol(name, property.Type, [], property.Declaration, body, component.Scope);

				if (new FunctionLowerer(symbol, declarations, diagnostics).Lower() is { } initializer)
				{
					initializers.Add(name, initializer);
					configurationDefaults.Add(name,
					[
						.. Enumerable.Range(0, property.Type.Layout.Count)
							.Select(word => component.ConfigurationDefault(property, word))
					]);
				}
			}

		foreach (var global in declarations.Globals.Values.Concat(defaults.Values))
		{
			var expression = global.Initializer;
			var body = new AstNode(AstKind.Block,
				expression.Span,
				null,
				[new(AstKind.Return, expression.Span, null, [expression])]);
			var symbol = new FunctionSymbol($"$constant:{global.Name}",
				global.Type,
				[],
				global.Declaration,
				body,
				global.Scope);
			if (new FunctionLowerer(symbol, declarations, diagnostics).Lower() is { } initializer)
				initializers.Add(global.Name, initializer);
		}

		foreach (var component in declarations.Components.Values)
		foreach (var field in component.Fields.Values)
			if (field.Initializer is { } expression)
			{
				var body = new AstNode(AstKind.Block,
					expression.Span,
					null,
					[new(AstKind.Return, expression.Span, null, [expression])]);
				var name = FieldInitializer(component, field);
				var symbol = new FunctionSymbol(
					name,
					field.Field.Type,
					[],
					field.Declaration,
					body,
					component.StateScope);
				if (new FunctionLowerer(symbol, declarations, diagnostics).Lower() is { } initializer)
					initializers.Add(name, initializer);
			}

		if (diagnostics.Count != 0)
			return new(source, null, diagnostics);

		var evaluator = new ConstantEvaluator(functions, initializers, configurationDefaults);
		var evaluated = evaluator.Evaluate(diagnostics).ToDictionary(global => global.Name, StringComparer.Ordinal);

		if (diagnostics.Count != 0)
			return new(source, null, diagnostics);

		PruneUnusedSdkFunctions(functions, declarations);
		var referencedMethods = functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions)
			.Select(instruction => instruction switch
			{
				IrInstruction.Call call => call.Function,
				IrInstruction.BindCallback callback => callback.Function,
				IrInstruction.ConnectEvent connection => connection.Handler,

				_ => null,
			})
			.OfType<string>()
			.ToHashSet(StringComparer.Ordinal);
		functions.RemoveAll(function =>
			function.Initializer is null &&
			!function.ChildDescriptions &&
			!referencedMethods.Contains(function.Name) &&
			declarations.Functions[function.Name] is
			{
				ClassContract.DeclaringType.Scope.Source.Package: "$sdk",
			} symbol &&
			symbol.Declaration.Children.Any(child =>
				child is { Kind: AstKind.Visibility, Value: "protected", }));
		var emittedMethods = functions.Select(function => function.Name).ToHashSet(StringComparer.Ordinal);

		var components = declarations.Components.Values.Select(component =>
			{
				var fields = component.Fields.Values.Select(field => field.Field with
					{
						InitialBits =
						field.Initializer is null ? 0 : evaluated[FieldInitializer(component, field)].Bits,
					})
					.ToList();
				IReadOnlyList<string> methods =
				[
					.. component.Methods.Values.Select(method => method.Name).Where(emittedMethods.Contains)
				];
				var identity =
					ComponentFingerprint.Compute(component, fields, methods, functions, evaluated, declarations);

				return new IrComponent(component.Name, fields, methods, identity)
				{
					Configuration =
					[
						.. component.Configuration.Values.SelectMany(property =>
							Enumerable.Range(0, property.Type.Layout.Count).Select(property.Field))
					],
					Events =
					[
						.. component.Events.Values.Select(member =>
							new IrEvent(member.Name, member.Payload.Layout, member.Coalescing))
					],
					DebugGetters =
					[
						.. component.Fields.Values.Where(field => field.DebugReadable)
							.Select(field => DebugGetter(component, field))
					],
				};
			})
			.ToList();
		var referencedDefaults = functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions)
			.OfType<IrInstruction.LoadGlobal>()
			.Select(load => load.Name)
			.ToHashSet(StringComparer.Ordinal);
		var configurationWords = configurationDefaults.Values.SelectMany(names => names)
			.ToHashSet(StringComparer.Ordinal);
		var globals = evaluated.Values.Where(global =>
				declarations.Globals.ContainsKey(global.Name) ||
				((defaults.ContainsKey(global.Name) || configurationWords.Contains(global.Name)) &&
				 referencedDefaults.Contains(global.Name)))
			.ToList();

		var referenced = functions.SelectMany(function => function.Blocks)
			.SelectMany(block => block.Instructions)
			.Select(instruction => instruction switch
			{
				IrInstruction.Call call => call.Function,
				IrInstruction.ScheduleJob job => job.Function,
				_ => null,
			})
			.OfType<string>()
			.ToHashSet(StringComparer.Ordinal);
		functions.RemoveAll(function => function.ExternalEffects is not null && !referenced.Contains(function.Name));

		if (reportUnusedImports)
			declarations.ReportUnusedImports(asts, units[0].Parsed.Source);

		return new(source,
			new(functions, globals)
			{
				Components = components,
			},
			diagnostics);
	}

	private static SdkDeclarationSet LoadSdk(TargetManifest? target)
	{
		var diagnostics = new List<SyntaxDiagnostic>();
		var assembly = typeof(CompilerService).Assembly;
		const string prefix = "HotPotato.Sdk.";

		var sdkUnits = new List<(AstNode Ast, ProjectSource Project)>();
		var resources = assembly.GetManifestResourceNames();
		foreach (var resource in resources.Where(name => name.StartsWith(prefix, StringComparison.Ordinal)))
			Load(resource, resource[prefix.Length..^".hp".Length], "sdk");

		if (target is not null)
		{
			var targetPrefix = $"{TargetManifest.DeclarationPrefix}{target.Id}/";

			foreach (var declaration in target.Declarations)
			{
				var name = $"{targetPrefix}{declaration}.hp";
				var resource = resources.SingleOrDefault(value => value.Replace('\\', '/') == name) ??
				               throw new InvalidOperationException($"Missing target SDK declaration: {name}.");
				Load(resource, declaration, $"sdk/targets/{target.Id}");
			}
		}

		return new(sdkUnits, diagnostics);

		void Load(string resource, string ns, string directory)
		{
			using var stream = assembly.GetManifestResourceStream(resource)!;
			using var reader = new StreamReader(stream);
			var parsedSdk = new HotPotatoParserService().Parse(reader.ReadToEnd(), $"{directory}/{ns}.hp");
			diagnostics.AddRange(parsedSdk.Diagnostics);

			if (AstBuilder.Build(parsedSdk) is { } sdk)
			{
				ProjectSource sdkProject = new(parsedSdk.Source, "$sdk", ns, $"{ns}.hp", new HashSet<string>());
				sdkUnits.Add((sdk, sdkProject));
			}
		}
	}

	private static string FieldInitializer(ComponentSymbol component, ComponentFieldSymbol field) =>
		$"$field:{component.Name}:{field.Field.Name}";

	private static IrFunction DebugGetter(ComponentSymbol component, ComponentFieldSymbol property)
	{
		var field = property.Field;
		var span = property.Declaration.Span;
		var value = new IrSlot(0, field.Type);

		return new($"{component.Name}.{field.Name}",
			[field.Type],
			[],
			[value],
			[new(0, [new IrInstruction.LoadField(value, field, span)], new IrTerminator.Return([value], span))],
			span)
		{
			DebugCallable = true,
			NonBlocking = true,
		};
	}
}
