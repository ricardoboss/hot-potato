using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	public ValueTypeSymbol? EventResult(ValueTypeSymbol payload, AstNode use) =>
		AdmissionResult(payload, "Core.Events.EventError", use);

	public ValueTypeSymbol? JobResult(ValueTypeSymbol payload, AstNode use) =>
		AdmissionResult(payload, "Core.Jobs.JobError", use);

	private ValueTypeSymbol? AdmissionResult(ValueTypeSymbol payload, string errorName, AstNode use)
	{
		TypeDefinition Sdk(string name) => valueTypes.Values.Single(definition =>
			definition.Scope is { Source.Package: "$sdk" } scope && Qualified(definition.Declaration, scope) == name);
		if (BindEnum(Sdk(errorName), [], use) is not { } error)
			return null;

		var errorType = new ValueTypeSymbol(null, null, error);
		if (BindStruct(Sdk("Core.Rejected"), [payload, errorType], use) is not { } rejected)
			return null;

		var rejectedType = new ValueTypeSymbol(null, rejected);
		return BindEnum(Sdk("Core.Result"), [PrimitiveType.Void, rejectedType], use) is { } result
			? new(null, null, result)
			: null;
	}
}
