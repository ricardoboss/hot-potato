namespace HotPotato.Compiler.Semantics;

internal sealed record OwnershipState(bool Moved, IReadOnlySet<int> MovedSlots);
