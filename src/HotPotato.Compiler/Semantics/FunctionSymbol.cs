using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed record FunctionSymbol(
	string Name,
	ValueTypeSymbol ReturnType,
	IReadOnlyList<ParameterSymbol> Parameters,
	AstNode Declaration,
	AstNode Body,
	SourceScope? Scope = null,
	ComponentSymbol? Component = null)
{
	public byte? ExternalEffects { get; init; }

	public bool ExternalContext { get; init; }

	public bool JobOnly => ExternalEffects is { } effects && (effects & 8) == 0 &&
		(ReturnType.IsOwned || Parameters.Any(parameter => parameter.Type.IsOwned));

	public bool EntryPoint { get; init; }

	public ClassMethodContract? ClassContract { get; init; }

	public ComponentSymbol? ConfigurationConstructor { get; init; }

	public bool Initializer { get; init; }

	public bool ChildDescriptions { get; init; }
	public bool ConfigurationChanged { get; init; }

	public EnumSymbol? InitializationError { get; init; }
}
