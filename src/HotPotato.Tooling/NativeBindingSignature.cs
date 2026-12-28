namespace HotPotato.Tooling;

public sealed record NativeBindingSignature(string Name, byte ReturnType, byte[] Parameters, byte Effects)
{
	internal bool Matches(NativeBindingSignature other) =>
		Name == other.Name &&
		ReturnType == other.ReturnType &&
		Effects == other.Effects &&
		Parameters.AsSpan().SequenceEqual(other.Parameters);
}
