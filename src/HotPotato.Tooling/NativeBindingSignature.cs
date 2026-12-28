namespace HotPotato.Tooling;

public sealed record NativeBindingSignature(
	string Name,
	byte[] ReturnLayout,
	byte[] Parameters,
	byte Effects,
	bool Contextual = false)
{
	internal bool Matches(NativeBindingSignature other) =>
		Name == other.Name &&
		ReturnLayout.AsSpan().SequenceEqual(other.ReturnLayout) &&
		Contextual == other.Contextual &&
		Effects == other.Effects &&
		Parameters.AsSpan().SequenceEqual(other.Parameters);
}
