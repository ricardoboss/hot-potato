namespace HotPotato.Cli;

internal sealed record DeviceCandidate(string Port, ushort VendorId, ushort ProductId, string Name, bool Recognized)
{
	public string Label => $"{Port} — {Name} ({VendorId:X4}:{ProductId:X4})";
}
