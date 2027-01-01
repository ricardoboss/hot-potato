using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	internal IReadOnlyList<CompletionSymbol> CompleteAt(int offset, AstNode? receiver)
	{
		PrepareEditorScope(offset);
		if (receiver is not null)
			return CompleteMembers(receiver);

		var result = new List<CompletionSymbol>();
		foreach (var scope in scopes)
		foreach (var binding in scope.Values)
			result.Add(new(binding.Name, CompletionKind.Variable, binding.Value.Type.Name,
				Definition: Declarations.EditorDefinition(binding.Declaration, function.Scope)));

		if (function.Component is { } component)
		{
			foreach (var field in component.Fields.Values)
				if (FindField(field.Field.Name) is not null)
					result.Add(new(field.Field.Name,
						field.Declaration.Kind == AstKind.Property ? CompletionKind.Property : CompletionKind.Field,
						field.Field.Type.DisplayName(),
						Definition: Declarations.EditorDefinition(field.Declaration, component.StateScope)));

			foreach (var method in component.Methods.Values)
				if (FindComponentMethod(method.Declaration.Value) is not null)
					result.Add(Declarations.FunctionCompletion(method));

			if (component.StateTypeName != component.Name)
				result.Add(new("Description", CompletionKind.Property, component.Name));
		}

		result.AddRange(declarations.VisibleCompletions(function.Scope));

		return result;
	}

	private void PrepareEditorScope(int offset)
	{
		EnterScope();
		current = NewBlock();
		foreach (var parameter in function.Parameters)
			scopes.Peek().TryAdd(parameter.Name,
				new(parameter.Name,
					NewValue(parameter.Type, parameter.Name),
					parameter.Declaration,
					false,
					parameter: true,
					access: parameter.Access));

		CollectLocals(function.Body, offset);
	}

	private void CollectLocals(AstNode node, int offset)
	{
		if (node.Kind == AstKind.Block)
			EnterScope();

		if (node is
		    {
			    Kind: AstKind.MatchArm,
			    Children: [{ Kind: AstKind.DoErrorPattern, Children: [var type, var binding] }, var body],
		    } && binding.Value is not (null or "_") && body.Span.Start <= offset)
		{
			EnterScope();
			try
			{
				scopes.Peek().TryAdd(binding.Value, new(binding.Value, NewValue(TypeOf(type)), binding, true));
			}
			catch (LoweringException)
			{
				// An unresolved error type must not hide other visible names.
			}
		}

		foreach (var child in node.Children)
		{
			if (child.Span.Start >= offset)
				break;

			if (child is { Kind: AstKind.Variable, Value: not null, } &&
			    child.Span.Start + child.Span.Length <= offset &&
			    IsComplete(child))
			{
				try
				{
					LowerVariable(child);
				}
				catch (LoweringException)
				{
					// A broken initializer does not invalidate the other declarations in scope.
				}
			}
			else if (child.Span.Start + child.Span.Length >= offset)
			{
				CollectLocals(child, offset);

				break;
			}
		}
	}

	private static bool IsComplete(AstNode node) => node.Kind != AstKind.Invalid &&
	                                                (node.Kind is not (AstKind.Identifier or AstKind.MemberAccess
		                                                 or AstKind.Type) ||
	                                                 node.Value is not null) &&
	                                                node.Children.All(IsComplete);

	private IReadOnlyList<CompletionSymbol> CompleteMembers(AstNode receiver)
	{
		var result = new List<CompletionSymbol>();

		try
		{
			if (receiver is { Kind: AstKind.Identifier, Value: "Description", } &&
			    function.Component is { } component &&
			    Find("Description") is null)
			{
				foreach (var property in component.Configuration.Values)
					if (ConfigurationAccessible(component, property, "get"))
						result.Add(new(property.Name, CompletionKind.Property, property.Type.Name,
							Definition: Declarations.EditorDefinition(property.Declaration, component.Scope)));

				return result;
			}

			var type = NaturalType(receiver);
			if (type?.Structure is { } structure)
				foreach (var field in structure.Fields.Values.Where(field => field.Accessible(function.Scope?.Source.Package)))
					result.Add(new(field.Name, CompletionKind.Field, field.Type.Name));

			if (type?.FixedArray is not null)
				result.Add(new("Length", CompletionKind.Property, "u32"));

			if (type?.ListElement is not null)
			{
				result.Add(new("Length", CompletionKind.Property, "u32"));
				result.Add(new("Add", CompletionKind.Function, $"void ({type.ListElement.Name} value)"));
			}

			if (type?.Scalar == PrimitiveType.StringHandle)
			{
				result.Add(new("ByteLength", CompletionKind.Property, "u32"));
				result.Add(new("Clone", CompletionKind.Function, "string ()"));
			}

			if (type?.Scalar == PrimitiveType.TimerTick)
			{
				result.Add(new("Deadline", CompletionKind.Property, "u64"));
				result.Add(new("Timer", CompletionKind.Property, "Timer"));
			}

			if (type?.Scalar == PrimitiveType.TimerHandle)
				result.Add(new("Tick", CompletionKind.Property, "Event<TimerTick>"));

			var name = QualifiedName(receiver);
			var native = NativeMemberNamespace(type?.Scalar);
			var staticTimer = native is null && declarations.IsSdkType(name, "Core.Timers.Timer", function.Scope);
			if (staticTimer)
				native = "Core.Timers.Timer";

			if (native is not null)
				foreach (var method in declarations.Functions.Values.Where(method =>
					         method.Name.StartsWith(native + ".", StringComparison.Ordinal) &&
					         (staticTimer
						         ? method.Parameters.FirstOrDefault()?.Type.Scalar != PrimitiveType.TimerHandle
						         : method.Parameters.FirstOrDefault()?.Type.Scalar == type!.Scalar)))
					result.Add(Declarations.FunctionCompletion(method, instance: !staticTimer));

			if (type is null &&
			    name is not null &&
			    declarations.FindEnum(name, function.Scope, receiver) is { } enumeration)
				foreach (var member in enumeration.Cases.Values)
					result.Add(new(member.Name, CompletionKind.EnumMember, enumeration.Name));
		}
		catch (LoweringException)
		{
			// Incomplete syntax can have no resolvable receiver type yet.
		}

		return result;
	}
}
