using HotPotato.Compiler.Types;
using HotPotato.Syntax;

namespace HotPotato.Compiler.Ir;

public sealed record IrFunction(
	string Name,
	IReadOnlyList<PrimitiveType> ReturnLayout,
	IReadOnlyList<IrSlot> Parameters,
	IReadOnlyList<IrSlot> Slots,
	IReadOnlyList<IrBlock> Blocks,
	SourceSpan Span)
{
	public NativeEffect? ExternalEffects { get; init; }

	public bool ExternalContext { get; init; }

	public byte[]? ExternalValueAccess { get; init; }

	public bool EntryPoint { get; init; }

	public bool DebugCallable { get; init; }

	public byte[]? DebugResultType { get; init; }

	public bool DebugResultUsesInlineArray { get; init; }

	public bool MayBlock { get; init; }

	public IrInitializer? Initializer { get; init; }

	public bool ChildDescriptions { get; init; }
	public bool ConfigurationChanged { get; init; }
}
