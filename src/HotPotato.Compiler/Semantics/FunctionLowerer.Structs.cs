using HotPotato.Compiler.Ir;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class FunctionLowerer
{
	private BoundValue LowerStructConstruction(AstNode node)
	{
		var type = TypeOf(node.Children[0]);
		var structure = type.Structure;
		if (structure is null)
			Unsupported(node, "Object construction");

		if (node.Children.Any(child => child is { Kind: AstKind.ArgumentList, Children.Count: > 0, }))
			Unsupported(node, "Struct constructors");

		var target = NewValue(type);
		HashSet<string> initialized = new(StringComparer.Ordinal);

		foreach (var initializer in node.Children.FirstOrDefault(child => child.Kind == AstKind.ObjectInitializer)
			         ?.Children ?? [])
		{
			if (!structure.Fields.TryGetValue(initializer.Value!, out var field) ||
			    !field.Public ||
			    !field.Initializable)
				Fail(initializer, "HP2004", $"Unknown or inaccessible initializer '{initializer.Value}'.");

			if (!initialized.Add(field.Name))
				Fail(initializer, "HP2003", $"Duplicate initializer '{field.Name}'.");

			var value = ConvertValue(LowerExpression(initializer.Children.Single(), field.Type),
				field.Type,
				initializer);
			CopyValue(FieldValue(target, field), value, initializer);
		}

		foreach (var field in structure.Fields.Values.Where(field => !initialized.Contains(field.Name)))
		{
			if (!field.Type.IsDefaultable)
				Fail(node, "HP2002", $"Struct member '{field.Name}' requires an initializer.");

			foreach (var slot in FieldValue(target, field).Slots)
				Emit(new IrInstruction.Constant(slot, 0, node.Span));
		}

		return target;
	}

	private BoundValue SelectStructField(BoundValue receiver, AstNode node, bool write = false)
	{
		StructField? field = null;
		if (receiver.Type.Structure?.Fields.TryGetValue(node.Value!, out field) != true ||
		    field is null ||
		    !field.Public ||
		    (write && !field.Writable))
			Fail(node, "HP2004", $"Unknown or inaccessible struct member '{node.Value}'.");

		return FieldValue(receiver, field);
	}

	private static BoundValue FieldValue(BoundValue receiver, StructField field) =>
		new(field.Type, [.. receiver.Slots.Skip(field.Offset).Take(field.Type.Layout.Count)]);
}
