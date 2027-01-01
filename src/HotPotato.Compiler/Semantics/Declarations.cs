using HotPotato.Compiler.Types;
using HotPotato.Syntax;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations(
	List<SyntaxDiagnostic> diagnostics,
	bool editorAnalysis = false,
	bool reportUnusedImports = false)
{
	private readonly List<(SourceScope Scope, AstNode Import)> imports = [];
	private readonly List<ProjectSource> sources = [];
	private readonly List<AstNode> standaloneImports = [];
	private readonly HashSet<string> sdkTypes = new(StringComparer.Ordinal);
	private readonly HashSet<(ProjectSource? Source, string Namespace)>? usedImports = reportUnusedImports ? [] : null;

	public Dictionary<string, FunctionSymbol> Functions { get; } = new(StringComparer.Ordinal);

	public Dictionary<string, GlobalSymbol> Globals { get; } = new(StringComparer.Ordinal);

	public void Collect(AstNode root, ProjectSource? project, bool trustedSdk = false)
	{
		var scope = project is null
			? null
			: new SourceScope(project, [.. root.Children.Where(n => n.Kind == AstKind.Import).Select(n => n.Value!)]);
		if (project is not null)
			sources.Add(project);

		foreach (var node in root.Children)
		{
			if (Visibility(node) == "protected")
			{
				Report(node, "HP2002", "Protected visibility is only valid on class members.");

				continue;
			}

			if (node.Kind == AstKind.Struct)
				foreach (var member in node.Children.Where(child =>
					         Visibility(child) == "protected" ||
					         child.Children.Any(accessor =>
						         accessor.Kind == AstKind.Accessor && Visibility(accessor) == "protected")))
					Report(member, "HP2002", "Protected visibility is only valid on class members.");

			if (node.Kind == AstKind.Struct)
				foreach (var member in node.Children.Where(child => child.Kind == AstKind.Event))
					Unsupported(member, "Events on structs");

			switch (node.Kind)
			{
				case AstKind.Import when scope is null:
					standaloneImports.Add(node);

					break;
				case AstKind.Import:
					imports.Add((scope, node));

					break;
				case AstKind.Class or AstKind.Struct when trustedSdk:
					_ = sdkTypes.Add(Qualified(node, scope!));
					if (node.Kind == AstKind.Struct && valueTypes.ContainsKey(Key(node, scope)))
						ValidateValueType(node, scope);

					break;
				case AstKind.PrimitiveDeclaration:
					CollectPrimitiveInterfaces(node, scope, trustedSdk);

					break;
				case AstKind.Interface:
					ValidateInterface(node, scope);

					break;
				case AstKind.Struct or AstKind.Enum:
					ValidateValueType(node, scope);

					break;
				case AstKind.Class:
					CollectComponent(node, scope);

					break;
				case AstKind.Function:
					CollectFunction(node, scope, trustedSdk: trustedSdk);

					break;
				case AstKind.Constant:
					CollectGlobal(node, scope);

					break;
				default:
					Unsupported(node, $"Top-level declaration '{node.Kind.DisplayName()}'");

					break;
			}
		}
	}

	public void ValidateImports()
	{
		foreach (var import in standaloneImports)
			if (!sources.Any(source => source.Package == "$sdk" && source.Namespace == import.Value))
				Report(import, "HP2004", $"Unknown or inaccessible namespace '{import.Value}'.");

		foreach (var (scope, import) in imports)
		{
			var name = import.Value!;
			if (!sources.Any(source =>
				    (source.Package == "$sdk" ||
				     source.Package == scope.Source.Package ||
				     scope.Source.Dependencies.Contains(source.Package)) &&
				    (source.Namespace == name || source.Namespace.StartsWith(name + ".", StringComparison.Ordinal))))
				Report(import, "HP2004", $"Unknown or inaccessible namespace '{name}'.");
		}
	}

	private void CollectFunction(AstNode node,
		SourceScope? scope,
		ComponentSymbol? component = null,
		bool trustedSdk = false,
		ClassMethodContract? contract = null,
		ComponentSymbol? configurationConstructor = null)
	{
		if (BindFunction(node, scope, component, trustedSdk, contract, configurationConstructor) is not { } symbol)
			return;

		Functions.Add(symbol.Name, symbol);
		if (configurationConstructor is not null)
			configurationConstructor.Constructor = symbol;
		else
			component?.Methods.Add(node.Value!, symbol);
	}

	private FunctionSymbol? BindFunction(
		AstNode node,
		SourceScope? scope,
		ComponentSymbol? component = null,
		bool trustedSdk = false,
		ClassMethodContract? contract = null,
		ComponentSymbol? configurationConstructor = null,
		string? specializationName = null,
		IReadOnlyDictionary<string, ValueTypeSymbol>? typeArguments = null,
		IReadOnlyDictionary<string, GenericConstantArgument>? constantArguments = null)
	{
		if (HasModifier(node, "abstract") ||
		    (component is null && (HasModifier(node, "override") || HasModifier(node, "virtual"))))
		{
			Report(node, "HP2002", "Abstract, virtual and override methods must be declared in a class.");

			return null;
		}

		var external = node.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "external", });

		if (external && !trustedSdk)
		{
			Report(node, "HP2002", "External functions must be declared in a native binding manifest.");

			return null;
		}

		if (node.Children.Any(child => child.Kind == AstKind.AccessMode))
		{
			Unsupported(node, "Ownership-qualified returns");
			return null;
		}

		var genericDefinition = specializationName is null &&
		                        node.Children.Any(child => child.Kind == AstKind.GenericParameters);
		if (genericDefinition)
		{
			if (external || configurationConstructor is not null)
			{
				Unsupported(node, "Generic native functions and constructors");
				return null;
			}

			if (GenericParameters(node, scope) is not { } parametersByKind)
				return null;

			(typeArguments, constantArguments) = parametersByKind;
		}

		var substitutions = contract?.ValueArguments;
		if (typeArguments is not null)
		{
			if (substitutions?.Keys.Any(typeArguments.ContainsKey) == true)
			{
				Report(node, "HP2003", "A method generic parameter cannot shadow a class generic parameter.");

				return null;
			}

			substitutions = substitutions is null
				? typeArguments
				: substitutions.Concat(typeArguments).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
		}

		ValueTypeSymbol returnType;

		if (configurationConstructor is { } constructor)
		{
			var layout = new StructSymbol($"$configuration:{constructor.Name}");
			layout.Layout.AddRange(constructor.Configuration.Values.SelectMany(property => property.Type.Layout));
			returnType = layout.Layout.Count == 0 ? PrimitiveType.Void : new ValueTypeSymbol(null, layout);
		}
		else if (!TryValueType(node.Children.FirstOrDefault(n => n.Kind is AstKind.Type or AstKind.ArrayType),
			         node,
			         out returnType,
			         scope,
			         allowDescription: true,
			         substitutions: substitutions, constants: constantArguments))
			return null;

		var parameters = new List<ParameterSymbol>();
		var parameterList = node.Children.FirstOrDefault(n => n.Kind == AstKind.ParameterList);
		var positionalDefault = false;

		foreach (var group in parameterList?.Children ?? [])
		{
			var named = group.Kind == AstKind.NamedParameters;
			IEnumerable<AstNode> entries = named ? group.Children : [group];

			foreach (var parameter in entries)
			{
				var accessNode = parameter.Children.FirstOrDefault(child => child.Kind == AstKind.AccessMode);
				var typeIndex = accessNode is null ? 0 : 1;

				if (parameter.Kind != AstKind.Parameter ||
				    parameter.Children.Count < typeIndex + 1 ||
				    parameter.Children.Count > typeIndex + 2 ||
				    parameter.Children[typeIndex].Kind is not (AstKind.Type or AstKind.ArrayType or AstKind.CallableType))
				{
					Unsupported(parameter, "Ownership-qualified parameters");

					return null;
				}

				if (!TryValueType(parameter.Children[typeIndex],
					    parameter,
					    out var type,
					    scope,
					    allowDescription: true,
					    substitutions: substitutions, constants: constantArguments))
					return null;

				if (type.IsVoid)
				{
					Report(parameter, "HP2002", "A parameter cannot have type void.");

					return null;
				}

				if (parameters.Any(p => p.Name == parameter.Value))
				{
					Report(parameter, "HP2003", $"Duplicate parameter '{parameter.Value}'.");

					return null;
				}

				var access = accessNode?.Value switch
				{
					null => ParameterAccess.Copy,
					"move" => ParameterAccess.Move,
					"borrow" => ParameterAccess.Borrow,
					"borrowmutable" => ParameterAccess.BorrowMutable,
					_ => ParameterAccess.Copy,
				};

				if (type.Scalar == PrimitiveType.StringHandle && access == ParameterAccess.BorrowMutable)
				{
					Report(parameter, "HP2002", "Strings are immutable and cannot be borrowed mutably.");

					return null;
				}

				if (type.IsOwned && access == ParameterAccess.Copy)
				{
					Report(parameter, "HP2002", "Owned parameters require move or borrow.");

					return null;
				}

				if (!type.IsOwned && accessNode is not null && access != ParameterAccess.Borrow)
				{
					Unsupported(parameter, "Ownership-qualified non-list parameters");

					return null;
				}

				var defaultValue = parameter.Children.Count == typeIndex + 2 ? parameter.Children[^1] : null;
				if (defaultValue is not null && typeArguments is not null)
				{
					Unsupported(parameter, "Default arguments on generic functions");
					return null;
				}


				if (defaultValue is not null && (type.Scalar is null || type.IsOwned))
				{
					Unsupported(parameter, "Composite parameter defaults");

					return null;
				}

				if (!named && defaultValue is null && positionalDefault)
				{
					Report(parameter, "HP2002", "A required positional parameter cannot follow an optional one.");

					return null;
				}

				positionalDefault |= !named && defaultValue is not null;
				parameters.Add(new(parameter.Value!, type, parameter, named, defaultValue, access));
			}
		}

		var name = specializationName ?? (configurationConstructor is { } configured
			? $"$constructor:{configured.Name}"
			: (component, external, scope) switch
			{
				(null, true, { Source.Package: "$sdk", } sdkScope) => Qualified(node, sdkScope),
				(null, _, _) => Key(node, scope),
				_ => component.StateMemberName(node.Value!),
			});

		if (specializationName is null && configurationConstructor is null && component is null &&
		    scope is not null && !CheckDuplicate(node, scope))
			return null;

		if (specializationName is null && Functions.ContainsKey(name))
		{
			Unsupported(node, "Function overloads");

			return null;
		}

		if (Globals.ContainsKey(name))
		{
			Report(node, "HP2003", $"Duplicate declaration '{name}'.");

			return null;
		}

		foreach (var attribute in node.Children.Where(n => n.Kind == AstKind.Attributes).SelectMany(n => n.Children))
			if (attribute.Value is not ("Pure" or "NoAlloc" or "MayBlock" or "ReadOnly" or "EntryPoint") &&
			    !(external && attribute.Value == "RuntimeContext") &&
			    !(contract is not null && attribute.Value is "Children" or "Initialize" or "ConfigurationChanged"))
			{
				Unsupported(attribute, $"Attribute '{attribute.Value}'");

				return null;
			}

		var entryPoint = node.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children)
			.Any(attribute => attribute.Value == "EntryPoint");

		if (entryPoint &&
		    (component is not null ||
		     external ||
		     parameters.Count != 0 ||
		     returnType.Scalar != PrimitiveType.ComponentDescription))
		{
			Report(node,
				"HP2002",
				"An entry point must be a nonblocking global function " +
				"returning ComponentDescription without parameters.");

			return null;
		}

		if (entryPoint && Functions.Values.Any(function => function.EntryPoint))
		{
			Report(node, "HP2003", "An application can declare only one entry point.");

			return null;
		}

		var childDescriptions = node.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children)
			.Any(attribute => attribute.Value == "Children");

		if (childDescriptions &&
		    (component is null ||
		     external ||
		     parameters.Count != 0 ||
		     returnType.ListElement is not { Scalar: PrimitiveType.ComponentDescription, DescriptionClass: null, }))
		{
			Report(node, "HP2002", "DescribeChildren must return List<ComponentDescription> without parameters.");

			return null;
		}

		var initialize = node.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children)
			.Any(attribute => attribute.Value == "Initialize");
		EnumSymbol? initializationError = null;

		if (initialize)
		{
			if (component is null ||
			    external ||
			    entryPoint ||
			    parameters.Count != 0 ||
			    returnType.Enumeration is not { IsResult: true, } result ||
			    result.Cases["Ok"].Payload.Count != 0)
			{
				Report(node,
					"HP2002",
					"An initializer must be a nonblocking component method without parameters " +
					"returning Result<void, E> where E is an enum or void.");

				return null;
			}

			if (result.Cases.TryGetValue("Error", out var errorCase))
			{
				if (errorCase.Payload is not [{ Enumeration: { } error, }])
				{
					Report(node, "HP2002", "Initializer errors must be an enum or void.");

					return null;
				}

				initializationError = error;
			}

			if (component.Methods.Values.Any(method => method.Initializer))
			{
				Report(node, "HP2003", "A component can declare only one initializer.");

				return null;
			}
		}

		var configurationChanged = node.Children.Where(child => child.Kind == AstKind.Attributes)
			.SelectMany(child => child.Children)
			.Any(attribute => attribute.Value == "ConfigurationChanged");
		if (configurationChanged &&
		    (component is null || !returnType.IsVoid ||
		     parameters is not [{ Access: ParameterAccess.Borrow, } previous, ] ||
		     previous.Type.DescriptionClass != component.Name))
		{
			Report(node, "HP2002", "A configuration-change callback must borrow the previous description and return void.");
			return null;
		}

		return new FunctionSymbol(name,
			returnType,
			parameters,
			node,
			external ? node : node.Children.Single(n => n.Kind == AstKind.Block),
			scope,
			component)
		{
			ExternalEffects = external ? ExternalEffects(node) : null,
			ExternalContext = external &&
			                  node.Children.Where(child => child.Kind == AstKind.Attributes)
				                  .SelectMany(child => child.Children)
				                  .Any(attribute => attribute.Value == "RuntimeContext"),
			EntryPoint = entryPoint,
			ClassContract = contract,
			ConfigurationConstructor = configurationConstructor,
			ChildDescriptions = childDescriptions,
			Initializer = initialize,
			ConfigurationChanged = configurationChanged,
			InitializationError = initializationError,
			GenericArguments = typeArguments,
			TypeSubstitutions = substitutions,
			GenericConstants = constantArguments,
			IsGenericDefinition = genericDefinition,
		};
	}

	private void CollectGlobal(AstNode node, SourceScope? scope)
	{
		var typeNode = node.Children.FirstOrDefault(n => n.Kind == AstKind.Type);

		if (!TryType(typeNode, node, out var type))
			return;

		if (type.IsOwnedHandleSlot())
		{
			Unsupported(node, "Owned global constants");

			return;
		}

		if (type == PrimitiveType.Void)
		{
			Report(node, "HP2002", "A constant cannot have type void.");

			return;
		}

		if (node.Children.Any(n => n.Kind == AstKind.Attributes))
		{
			Unsupported(node, "Attributes on constants");

			return;
		}

		var name = Key(node, scope);

		if (scope is not null && !CheckDuplicate(node, scope))
			return;

		if (Functions.ContainsKey(name) || Globals.ContainsKey(name))
		{
			Report(node, "HP2003", $"Duplicate declaration '{node.Value}'.");

			return;
		}

		Globals.Add(name, new(name, type, node, node.Children[^1], scope));
	}

	private static NativeEffect ExternalEffects(AstNode node)
	{
		var effects = NativeEffect.None;
		foreach (var attribute in node.Children.Where(child => child.Kind == AstKind.Attributes)
			         .SelectMany(child => child.Children))
			effects |= attribute.Value switch
			{
				"Pure" => NativeEffect.Pure,
				"ReadOnly" => NativeEffect.ReadOnly,
				"NoAlloc" => NativeEffect.NoAlloc,
				"MayBlock" => NativeEffect.MayBlock,
				"RuntimeContext" => NativeEffect.None,
				_ => throw new InvalidOperationException("Unknown native effect."),
			};

		return effects;
	}

	public FunctionSymbol[] FindFunctions(string name, SourceScope? scope) =>
		Find(Functions.Values.Where(symbol => symbol.Component is null && symbol.ConfigurationConstructor is null &&
		                                  !HasModifier(symbol.Declaration, "static") &&
		                                  (symbol.GenericArguments is null || symbol.IsGenericDefinition)),
			name,
			scope,
			symbol => (symbol.Declaration, symbol.Scope));

	public GlobalSymbol[] FindGlobals(string name, SourceScope? scope) =>
		Find(Globals.Values, name, scope, symbol => (symbol.Declaration, symbol.Scope));

	private T[] Find<T>(IEnumerable<T> symbols,
		string name,
		SourceScope? scope,
		Func<T, (AstNode Declaration, SourceScope? Scope)> describe)
	{
		if (scope is null)
		{
			List<T> matches = [];
			var hasLocal = false;
			foreach (var symbol in symbols)
			{
				var (declaration, owner) = describe(symbol);
				if (owner is null && declaration.Value == name)
				{
					if (!hasLocal)
						matches.Clear();

					hasLocal = true;
					matches.Add(symbol);

					continue;
				}

				if (!hasLocal && owner?.Source.Package == "$sdk" && Visibility(declaration) == "public" &&
				    (Qualified(declaration, owner) == name || declaration.Value == name &&
				        standaloneImports.Any(import => import.Value == owner.Source.Namespace)))
					matches.Add(symbol);
			}

			if (!hasLocal && !name.Contains('.'))
				foreach (var symbol in matches)
					RecordImport(null, describe(symbol).Scope!.Source.Namespace);

			return [.. matches];
		}

		var available = symbols.Where(symbol =>
			{
				var (declaration, owner) = describe(symbol);

				if (owner is null)
					return false;
				var sameFile = owner.Source.Source.Path == scope.Source.Source.Path;
				var samePackage = owner.Source.Package == scope.Source.Package;

				return sameFile ||
				       Visibility(declaration) switch
				       {
					       "public" => owner.Source.Package == "$sdk" ||
					                   samePackage ||
					                   scope.Source.Dependencies.Contains(owner.Source.Package),
					       "internal" => samePackage,
					       _ => false,
				       };
			})
			.ToArray();

		if (name.Contains('.'))
			return
			[
				.. available.Where(symbol =>
				{
					var (declaration, owner) = describe(symbol);

					return Qualified(declaration, owner!) == name;
				})
			];

		var local = available.Where(symbol =>
				describe(symbol).Declaration.Value == name &&
				describe(symbol).Scope!.Source.Source.Path == scope.Source.Source.Path)
			.ToArray();

		if (local.Length > 0)
			return local;

		var sameNamespace = available.Where(symbol =>
				describe(symbol).Declaration.Value == name &&
				describe(symbol).Scope!.Source.Namespace == scope.Source.Namespace)
			.ToArray();

		if (sameNamespace.Length > 0)
			return sameNamespace;

		var importedSymbols = available.Where(symbol =>
				describe(symbol).Declaration.Value == name &&
				scope.Imports.Contains(describe(symbol).Scope!.Source.Namespace, StringComparer.Ordinal))
			.ToArray();
		foreach (var symbol in importedSymbols)
			RecordImport(scope, describe(symbol).Scope!.Source.Namespace);

		return importedSymbols;
	}


	private void RecordImport(SourceScope? scope, string @namespace)
	{
		if (usedImports is not null && scope?.Source.Package != "$sdk" &&
		    scope?.Source.Namespace != @namespace)
			usedImports.Add((scope?.Source, @namespace));
	}

	public void ReportUnusedImports(
		IReadOnlyList<(AstNode Ast, ProjectSource? Project)> units,
		SourceText standaloneSource)
	{
		if (usedImports is null)
			return;

		void PreserveName(string name, SourceScope? scope, bool includeValues)
		{
			_ = FindClasses(name, scope);
			_ = FindValueTypes(name, scope);
			foreach (var qualified in sdkTypes.Where(type => type.EndsWith("." + name, StringComparison.Ordinal)))
				_ = IsSdkType(name, qualified, scope);

			if (includeValues)
			{
				_ = FindFunctions(name, scope);
				_ = FindGlobals(name, scope);
			}
		}

		void PreserveDeferredReferences(AstNode node, SourceScope? scope, bool deferred = false)
		{
			// Generic declarations may never be instantiated; some class members are not lowered.
			deferred |= node.Children.Any(child => child.Kind == AstKind.GenericParameters) ||
			            node.Kind == AstKind.Function && !Functions.Values.Any(function =>
				            function.Declaration == node && function.Scope?.Source == scope?.Source);
			if (node.Value is { } name &&
			    (node.Kind is AstKind.Type or AstKind.BaseClass or AstKind.TypeConstraint ||
			     deferred && node.Kind is AstKind.Identifier or AstKind.InterpolationVariable))
				PreserveName(name, scope, deferred);

			foreach (var child in node.Children)
				PreserveDeferredReferences(child, scope, deferred);
		}

		foreach (var (ast, project) in units)
		{
			var scope = project is null ? null : imports.FirstOrDefault(entry => entry.Scope.Source == project).Scope;
			if (project is not null && scope is null)
				continue;

			if (project is null && standaloneImports.Count == 0)
				continue;

			PreserveDeferredReferences(ast, scope);

			// A documentation link can also refer to an imported symbol.
			foreach (var line in (project?.Source ?? standaloneSource).Text.Split('\n'))
				if (line.TrimStart().StartsWith("///", StringComparison.Ordinal))
					foreach (System.Text.RegularExpressions.Match match in
					         System.Text.RegularExpressions.Regex.Matches(line, @"\[([a-zA-Z_][a-zA-Z0-9_]*)(?:\.[a-zA-Z_][a-zA-Z0-9_]*)*\]"))
						PreserveName(match.Groups[1].Value, scope, includeValues: true);
		}

		void ReportUnused(AstNode import, SourceScope? scope)
		{
			if (!usedImports.Contains((scope?.Source, import.Value!)))
				diagnostics.Add(new(EditorDiagnosticCodes.UnusedImport, $"Unused import '{import.Value}'.", import.Span)
				{
					IsWarning = true,
				});
		}

		foreach (var import in standaloneImports)
			ReportUnused(import, null);

		foreach (var (scope, import) in imports)
			if (scope.Source.Package != "$sdk")
				ReportUnused(import, scope);
	}

	private bool CheckDuplicate(AstNode node, SourceScope scope)
	{
		var declarations = Functions.Values.Where(symbol => symbol.Component is null &&
		                                                   (symbol.GenericArguments is null || symbol.IsGenericDefinition))
			.Select(symbol => (symbol.Declaration, symbol.Scope))
			.Concat(Globals.Values.Select(symbol => (symbol.Declaration, symbol.Scope)));

		foreach (var (other, owner) in declarations)
		{
			if (owner is null || Qualified(other, owner) != Qualified(node, scope))
				continue;
			var sameFile = owner.Source.Source.Path == scope.Source.Source.Path;
			var samePackage = owner.Source.Package == scope.Source.Package;
			var bothVisible = Visibility(other) != "private" && Visibility(node) != "private";
			var bothPublic = Visibility(other) == "public" && Visibility(node) == "public";

			if (!sameFile && !(samePackage && bothVisible) && !bothPublic)
				continue;

			Report(node,
				"HP2003",
				$"Duplicate declaration '{Qualified(node, scope)}' " +
				$"(also in {other.Span.Path}:{other.Span.Line}:{other.Span.Column}).");

			return false;
		}

		return true;
	}

	private static string Visibility(AstNode node) =>
		node.Children.FirstOrDefault(child => child.Kind == AstKind.Visibility)?.Value ?? "private";

	private static string Qualified(AstNode node, SourceScope scope) => $"{scope.Source.Namespace}.{node.Value}";

	private static string Key(AstNode node, SourceScope? scope) => scope is null
		? node.Value!
		: Visibility(node) switch
		{
			"public" => Qualified(node, scope),
			"internal" => $"$internal:{scope.Source.Package}:{Qualified(node, scope)}",
			_ => $"$private:{scope.Source.Package}:{scope.Source.RelativePath}:{Qualified(node, scope)}",
		};

	public bool IsSdkType(string? name, string qualified, SourceScope? scope)
	{
		if (!sdkTypes.Contains(qualified))
			return false;
		if (name == qualified)
			return true;
		var separator = qualified.LastIndexOf('.');

		var @namespace = qualified[..separator];
		if (name != qualified[(separator + 1)..])
			return false;

		if (scope?.Source.Namespace == @namespace)
			return true;

		var imported = scope is null
			? standaloneImports.Any(import => import.Value == @namespace)
			: scope.Imports.Contains(@namespace, StringComparer.Ordinal);
		if (imported)
			RecordImport(scope, @namespace);

		return imported;
	}

	public ComponentSymbol[] FindComponents(string name, SourceScope? scope) =>
		Find(Components.Values, name, scope, symbol => (symbol.Declaration, symbol.Scope));

	private bool TryType(AstNode? node,
		AstNode fallback,
		out PrimitiveType type,
		SourceScope? scope = null,
		bool allowDescription = false)
	{
		if (allowDescription &&
		    node is { Kind: AstKind.Type, Children.Count: 0, } &&
		    IsSdkType(node.Value, "Core.Components.ComponentDescription", scope))
		{
			type = PrimitiveType.ComponentDescription;

			return true;
		}

		if (allowDescription &&
		    node is { Kind: AstKind.Type, Children.Count: 0, } &&
		    IsSdkType(node.Value, "Core.Timers.TimerTick", scope))
		{
			type = PrimitiveType.TimerTick;

			return true;
		}

		if (node is { Kind: AstKind.Type, Children.Count: 0, } && PrimitiveTypes.TryParse(node.Value, out type))
			return true;
		type = default;
		if (node is not null)
			Unsupported(node, $"Type '{node.Value ?? node.Kind.DisplayName()}'");
		else
			diagnostics.Add(new("HP2001", "This type is not implemented yet.", fallback.Span));

		return false;
	}

	private void Unsupported(AstNode node, string feature) =>
		Report(node, "HP2001", $"{feature} is not implemented yet.");

	private void Report(AstNode node, string code, string message) =>
		diagnostics.Add(new(code, message, node.Span));
}
