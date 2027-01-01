using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	internal EditorSignature? SignatureForCall(int offset, AstNode callee, int activeArgument, string? named)
	{
		try
		{
			PrepareEditorScope(offset);
			if (ResolveFunction(callee) is not { } target)
				return null;

			var isInstance = callee.Kind == AstKind.MemberAccess &&
			                 NativeMemberNamespace(NaturalType(callee.Children[0])?.Scalar) is not null;
			var parameters = target.Parameters.Skip(isInstance ? 1 : 0).Select(parameter =>
			{
				var label = target.Scope?.Source.Source.Text.Substring(
					parameter.Declaration.Span.Start, parameter.Declaration.Span.Length).Trim() ??
				            $"{parameter.Type.Name} {parameter.Name}";

				return new EditorParameter(parameter.Name, label, parameter.Named);
			}).ToArray();
			var active = named is not null
				? Array.FindIndex(parameters, parameter => parameter.Named && parameter.Name == named)
				: activeArgument;
			if (active >= parameters.Length)
				active = -1;

			var positional = string.Join(", ", parameters.Where(parameter => !parameter.Named).Select(p => p.Label));
			var namedLabels = string.Join(", ", parameters.Where(parameter => parameter.Named).Select(p => p.Label));
			var arguments = positional + (namedLabels.Length == 0 ? "" : (positional.Length == 0 ? "" : ", ") +
				"{" + namedLabels + "}");
			var genericParameters = target.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.GenericParameters);
			var genericLabel = genericParameters is null ? "" : $"<{string.Join(", ", genericParameters.Children.Select(child => child.Value))}>";
			var label = $"{target.ReturnType.Name} {target.Declaration.Value}{genericLabel}({arguments})";

			return new(label, parameters, active >= 0 ? active : null,
				Declarations.EditorDefinition(target.Declaration, target.Scope));
		}
		catch (LoweringException)
		{
			return null;
		}
	}
}
