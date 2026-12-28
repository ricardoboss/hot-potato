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
			var value = NewValue(property.Type);
			constructorStorage.AddRange(value.Slots);
			if (property.Initializer is not null)
			{
				for (var word = 0; word < value.Slots.Count; word++)
					Emit(new IrInstruction.LoadGlobal(
						value.Slots[word],
						component.ConfigurationDefault(property, word),
						property.Declaration.Span));
				_ = initializedConfiguration.Add(property.Offset);
			}
		}
	}

	private ConfigurationPropertySymbol? FindConstructorProperty(AstNode node)
	{
		if (function.ConfigurationConstructor is not { } constructor)
			return null;

		var name = node.Kind == AstKind.Identifier && Find(node.Value) is null ||
		           node is { Kind: AstKind.MemberAccess, Children: [{ Kind: AstKind.Identifier, Value: "this", }], }
			? node.Value : null;
		return name is null ? null : constructor.Configuration.GetValueOrDefault(name);
	}

	private static BoundValue ConfigurationValue(IReadOnlyList<IrSlot> slots, ConfigurationPropertySymbol property) =>
		new(property.Type, [.. slots.Skip(property.Offset).Take(property.Type.Layout.Count)]);

	private BoundValue ReadConstructorProperty(ConfigurationPropertySymbol property, AstNode node)
	{
		if (!initializedConfiguration.Contains(property.Offset))
			Fail(node, "HP2002", $"Configuration property '{property.Name}' is not initialized.");

		return ConfigurationValue(constructorStorage, property);
	}

	private void WriteConstructorProperty(ConfigurationPropertySymbol property, BoundValue value, AstNode node)
	{
		CopyValue(ConfigurationValue(constructorStorage, property), value, node);
		_ = initializedConfiguration.Add(property.Offset);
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
