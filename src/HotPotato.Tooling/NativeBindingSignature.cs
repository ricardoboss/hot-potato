using HotPotato.Compiler.Types;

namespace HotPotato.Tooling;

public sealed record NativeBindingSignature(
	string Name,
	byte[] ReturnLayout,
	byte[] Parameters,
	NativeEffect Effects,
	bool Contextual = false,
	byte[]? ValueAccess = null)
{
	internal bool Matches(NativeBindingSignature other) =>
		Name == other.Name &&
		ReturnLayout.AsSpan().SequenceEqual(other.ReturnLayout) &&
		Contextual == other.Contextual &&
		Effects == other.Effects &&
		(ValueAccess is null) == (other.ValueAccess is null) &&
		ValueAccess.AsSpan().SequenceEqual(other.ValueAccess) &&
		Parameters.AsSpan().SequenceEqual(other.Parameters);
}
