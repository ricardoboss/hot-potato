using HotPotato.Compiler.Ir;

namespace HotPotato.Compiler.Semantics;

internal sealed class BlockBuilder(int id)
{
    public int Id { get; } = id;
    public List<IrInstruction> Instructions { get; } = [];
    public IrTerminator? Terminator { get; set; }

    public IrBlock Build() => new(Id, Instructions.ToArray(),
        Terminator ?? throw new InvalidOperationException("IR block is missing a terminator."));
}
