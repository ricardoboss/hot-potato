using HotPotato.Compiler.Ir;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed class LocalBinding(IrSlot slot, AstNode declaration, bool immutable, bool parameter = false)
{
    public IrSlot Slot { get; } = slot;
    public AstNode Declaration { get; } = declaration;
    public bool Immutable { get; } = immutable;
    public bool Parameter { get; } = parameter;
    public bool Read { get; set; }
}
