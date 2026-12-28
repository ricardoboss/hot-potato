using HotPotato.Compiler.Ir;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private readonly List<IrSlot> constructorStorage = [];
	private readonly HashSet<int> initializedConfiguration = [];

	private void InitializeConstructorStorage()
	{
		if (function.ConfigurationConstructor is not { } component)
			return;

		foreach (var property in component.Configuration.Values)
		{
			var slot = NewSlot(property.Field.Type);
			constructorStorage.Add(slot);
			if (property.Initializer is not null)
			{
				Emit(new IrInstruction.LoadGlobal(
					slot,
					component.ConfigurationDefault(property),
					property.Declaration.Span));
				_ = initializedConfiguration.Add(property.Field.Index);
			}
		}
	}

	private ComponentFieldSymbol? FindConstructorProperty(AstNode node)
	{
		if (function.ConfigurationConstructor is not { } constructor)
			return null;

		var name = node.Kind == AstKind.Identifier && Find(node.Value) is null ||
		           node is { Kind: AstKind.MemberAccess, Children: [{ Kind: AstKind.Identifier, Value: "this", }], }
			? node.Value : null;
		return name is null ? null : constructor.Configuration.GetValueOrDefault(name);
	}

	private IrSlot ReadConstructorProperty(ComponentFieldSymbol property, AstNode node)
	{
		if (!initializedConfiguration.Contains(property.Field.Index))
			Fail(node, "HP2002", $"Configuration property '{property.Field.Name}' is not initialized.");

		return constructorStorage[property.Field.Index];
	}

	private void WriteConstructorProperty(ComponentFieldSymbol property, IrSlot value, AstNode node)
	{
		Emit(new IrInstruction.Copy(constructorStorage[property.Field.Index], value, node.Span));
		_ = initializedConfiguration.Add(property.Field.Index);
	}

	private void FinishConstructor(AstNode node)
	{
		foreach (var property in function.ConfigurationConstructor!.Configuration.Values)
			_ = ReadConstructorProperty(property, node);

		ReleaseOwnedBindings(node);
		Terminate(new IrTerminator.Return(constructorStorage, node.Span));
	}

	private HashSet<int> ConfigurationSnapshot() => [.. initializedConfiguration];

	private void RestoreConfiguration(IReadOnlySet<int> snapshot)
	{
		initializedConfiguration.Clear();
		initializedConfiguration.UnionWith(snapshot);
	}
}
