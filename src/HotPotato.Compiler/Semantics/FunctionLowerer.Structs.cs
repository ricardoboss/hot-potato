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

		var arguments = node.Children.FirstOrDefault(child => child.Kind == AstKind.ArgumentList)?.Children ?? [];
		if (arguments.Count != 0 && !structure.IsValueKey)
			Unsupported(node, "Struct constructors");

		var target = NewValue(type);
		HashSet<string> initialized = new(StringComparer.Ordinal);
		if (structure.IsValueKey && arguments.Count != 0)
		{
			if (arguments is not [{ Value: null, Children.Count: 1 }])
				Fail(node, "HP2005", "ValueKey requires one positional value argument.");

			var expression = arguments[0].Children[0];
			var field = structure.Fields["Value"];
			CopyValue(FieldValue(target, field),
				ConvertValue(LowerExpression(expression, field.Type), field.Type, expression), expression);
			_ = initialized.Add(field.Name);
		}

		foreach (var initializer in node.Children.FirstOrDefault(child => child.Kind == AstKind.ObjectInitializer)
			         ?.Children ?? [])
		{
			if (!structure.Fields.TryGetValue(initializer.Value!, out var field) ||
			    !field.Accessible(function.Scope?.Source.Package) ||
			    !field.Initializable)
				Fail(initializer, "HP2004", $"Unknown or inaccessible initializer '{initializer.Value}'.");

			if (!initialized.Add(field.Name))
				Fail(initializer, "HP2003", $"Duplicate initializer '{field.Name}'.");

			var guarded = initialized.Any(name => name != field.Name && structure.Fields[name].Type.IsOwned);
			var expression = initializer.Children.Single();
			var value = ConvertValue(WithTemporaryGuard(guarded, () => LowerExpression(expression, field.Type)),
				field.Type,
				initializer);
			CopyValue(FieldValue(target, field), value, initializer);
		}

		foreach (var field in structure.Fields.Values.Where(field => !initialized.Contains(field.Name)))
		{
			if (structure.IsValueKey)
				Fail(node, "HP2002", "A value key requires an explicit value.");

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
		    !field.Accessible(function.Scope?.Source.Package) ||
		    (write && !field.Writable))
			Fail(node, "HP2004", $"Unknown or inaccessible struct member '{node.Value}'.");

		return FieldValue(receiver, field);
	}

	private BoundValue? FindLocalValue(AstNode node, out LocalBinding? binding, bool write = false)
	{
		if (node.Kind == AstKind.Identifier)
		{
			binding = Find(node.Value);
			return binding?.Value;
		}

		if (node.Kind == AstKind.MemberAccess &&
		    FindLocalValue(node.Children[0], out binding, write) is { Type.Structure: not null, } receiver)
			return SelectStructField(receiver, node, write);

		if (node.Kind == AstKind.IndexAccess &&
		    FindLocalValue(node.Children[0], out binding, write) is { Type.FixedArray: { } array, } storage &&
		    TryStaticIndex(node.Children[1], out var index))
		{
			if (index >= ushort.MaxValue || array.Length is { } length && index >= length)
				Fail(node.Children[1], "HP2010", "Fixed array index is out of bounds.");

			return ArrayElement(storage, array, index);
		}

		binding = null;
		return null;
	}

	private static BoundValue FieldValue(BoundValue receiver, StructField field) =>
		receiver.Slots.Count == 0
			? new(field.Type, [], $"{receiver.SymbolicProjection}f:{field.Name}/")
			: new(field.Type, [.. receiver.Slots.Skip(field.Offset).Take(field.Type.Layout.Count)]);
}
