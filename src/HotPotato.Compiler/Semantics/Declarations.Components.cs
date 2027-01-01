using HotPotato.Compiler.Types;
using HotPotato.Syntax.Ast;

namespace HotPotato.Compiler.Semantics;

internal sealed partial class Declarations
{
	public Dictionary<string, ComponentSymbol> Components { get; } = new(StringComparer.Ordinal);

	private ClassBaseReference? FindSdkBase(TypeDefinition definition, string qualified)
	{
		var current = definition;
		Dictionary<string, ClassArgument> substitutions = new(StringComparer.Ordinal);
		HashSet<string> visited = new(StringComparer.Ordinal);

		while (visited.Add(current.Name))
		{
			if (current.Declaration.Children.FirstOrDefault(child => child.Kind == AstKind.BaseClass) is not
			    {
				    Value: { } name,
			    } baseClass ||
			    FindClasses(name, current.Scope) is not [var parent])
				return null;

			var raw = baseClass.Children.SingleOrDefault()?.Children ?? [];
			var parameters = GenericClassParameters(parent);

			if (raw.Count != parameters.Count)
				return null;

			List<ClassArgument> arguments = [];
			foreach (var argument in raw)
				arguments.Add(argument is { Kind: AstKind.Type, Value: { } parameter, Children.Count: 0, } &&
				              substitutions.TryGetValue(parameter, out var bound)
					? bound
					: new(argument, current.Scope));

			if (parent.Scope is { Source.Package: "$sdk", } scope && Qualified(parent.Declaration, scope) == qualified)
				return new(parent, arguments);

			substitutions = parameters.Zip(arguments)
				.ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal);
			current = parent;
		}

		return null;
	}

	private bool IsSdkBase(TypeDefinition definition, string qualified) =>
		FindSdkBase(definition, qualified) is not null;

	private bool IsConcreteDescription(TypeDefinition definition) =>
		!HasModifier(definition.Declaration, "abstract") &&
		(IsSdkBase(definition, "Core.Components.StatefulComponent") ||
		 IsSdkBase(definition, "Core.Components.StatelessComponent"));

	private void CollectComponent(AstNode node, SourceScope? scope)
	{
		var definition = classTypes[Key(node, scope)];

		if (node.Children.Where(child => child.Kind == AstKind.Attributes)
		    .SelectMany(child => child.Children)
		    .Any(attribute => attribute.Value is "Stateful" or "Stateless"))
		{
			Report(node, "HP2002", "Component classes must extend the SDK component base classes.");

			return;
		}

		if (IsSdkBase(definition, "Core.Components.ComponentState"))
		{
			foreach (var member in node.Children.Where(child => child.Kind == AstKind.Event))
				Unsupported(member, "Events on component state; declare output events on the description");

			return;
		}

		var stateBaseReference = FindSdkBase(definition, "Core.Components.StatefulComponent");
		var sdkStateful = stateBaseReference is not null;
		var sdkStateless = IsSdkBase(definition, "Core.Components.StatelessComponent");
		var state = definition;

		if (sdkStateful)
		{
			if (node.Children.Any(child =>
				    child.Kind is AstKind.Field or AstKind.Function))
			{
				Unsupported(node, "Component description fields and methods");

				return;
			}

			var parent = node.Children.Single(child => child.Kind == AstKind.BaseClass);

			if (stateBaseReference!.Arguments is not [{ Type.Value: { } stateName, Scope: var stateScope, }] ||
			    FindClasses(stateName, stateScope) is not [var declaredState])
			{
				Report(parent, "HP2002", "A stateful description requires its concrete state class.");

				return;
			}

			var reference = FindSdkBase(declaredState, "Core.Components.ComponentState");

			if (reference is null)
			{
				Report(parent, "HP2002", "A state class must extend ComponentState<TDescription, E>.");

				return;
			}

			var stateBase = declaredState.Declaration.Children.Single(child => child.Kind == AstKind.BaseClass);

			if (reference.Arguments is not [{ Type.Value: { } descriptionName, Scope: var descriptionScope, }, _] ||
			    FindClasses(descriptionName, descriptionScope) is not [var associated] ||
			    associated.Name != definition.Name)
			{
				Report(stateBase, "HP2002", $"State class '{stateName}' must refer to description '{node.Value}'.");

				return;
			}

			state = declaredState;
		}

		CollectComponentInstance(definition, state, sdkStateful, sdkStateless);
	}

	private void CollectConfiguration(ComponentSymbol component)
	{
		foreach (var property in component.Declaration.Children.Where(child => child.Kind == AstKind.Property))
		{
			if (property.Value == "Key")
			{
				Report(property, "HP2002", "Key is inherited from ComponentDescription.");

				continue;
			}

			if (property.Value == "InitializationFailed" && component.StateTypeName != component.Name)
			{
				Report(property, "HP2002", "InitializationFailed is inherited from StatefulComponent.");

				continue;
			}

			var accessors = property.Children.Where(child => child.Kind == AstKind.Accessor).ToList();

			if (accessors.Count != 2 ||
			    !accessors.Any(accessor => accessor.Value == "get") ||
			    !accessors.Any(accessor => accessor.Value == "init") ||
			    accessors.Any(accessor => accessor.Children.Any(child => child.Kind != AstKind.Visibility)))
			{
				Report(property,
					"HP2002",
					"Component configuration requires auto-properties with get and init accessors.");

				continue;
			}

			var typeNode = property.Children.FirstOrDefault(child => child.Kind == AstKind.Type);

			if (!TryValueType(typeNode, property, out var type, component.Scope))
				continue;

			if (type.IsOwned ||
			    type.Layout.Count == 0 ||
			    type.Layout.Any(word => !word.IsInteger() && word != PrimitiveType.Bool))
			{
				Unsupported(property, "Configuration requiring owned or native resource values");

				continue;
			}

			var initializer = property.Children.LastOrDefault(child => child.Kind is not
				(AstKind.Type or AstKind.Visibility or AstKind.Accessor));
			if (!component.Configuration.TryAdd(property.Value!,
				    new(property.Value!,
					    component.Configuration.Values.Sum(field => field.Type.Layout.Count),
					    type,
					    property,
					    initializer)))
				Report(property, "HP2003", $"Duplicate configuration property '{property.Value}'.");
		}
	}

	private void CollectEvents(ComponentSymbol component)
	{
		foreach (var member in component.Declaration.Children.Where(child => child.Kind == AstKind.Event))
		{
			if (HasModifier(member, "static"))
			{
				Report(member, "HP2002", "Component events must belong to a live component.");

				continue;
			}

			if (member.Value == "Key" ||
			    member.Value == "InitializationFailed" && component.StateTypeName != component.Name ||
			    component.Configuration.ContainsKey(member.Value!) ||
			    component.Events.ContainsKey(member.Value!))
			{
				Report(member, "HP2003", $"Duplicate component member '{member.Value}'.");

				continue;
			}

			var attributes = member.Children.Where(child => child.Kind == AstKind.Attributes)
				.SelectMany(child => child.Children)
				.ToList();

			if (attributes.Any(attribute => attribute.Value != "Coalescing") || attributes.Count > 1)
			{
				Report(member, "HP2002", "Only the Coalescing attribute is allowed on an event.");

				continue;
			}

			var typeNode = member.Children.FirstOrDefault(child => child.Kind == AstKind.Type);

			if (!TryValueType(typeNode, member, out var type, component.Scope))
				continue;

			if (!SupportsEventPayload(type))
			{
				Unsupported(member, "Events containing native resources or nested component descriptions");

				continue;
			}

			component.Events.Add(member.Value!,
				new(member.Value!, component.Events.Count, type, attributes.Count != 0, member));
		}
	}

	internal static bool SupportsEventPayload(ValueTypeSymbol type) =>
		type.Layout.All(word => word.IsInteger() || word == PrimitiveType.Bool || word.IsOwnedHandleSlot()) &&
		(type.ListElement?.Layout.All(word => word.IsInteger() || word == PrimitiveType.Bool) != false) &&
		(type.Structure?.Fields.Values.All(field => SupportsEventPayload(field.Type)) != false) &&
		(type.Enumeration?.Cases.Values.All(member => member.Payload.All(SupportsEventPayload)) != false);

	private void CollectComponentInstance(TypeDefinition description,
		TypeDefinition state,
		bool sdkStateful,
		bool sdkStateless)
	{
		var node = state.Declaration;
		var scope = state.Scope;
		var declaredMethods = node.Children.Where(child => child.Kind == AstKind.Function).ToList();
		var usesInheritance = HasModifier(node, "abstract") ||
		                      node.Children.Any(child => child.Kind == AstKind.BaseClass) ||
		                      declaredMethods.Any(method => HasModifier(method, "abstract") ||
		                                                    HasModifier(method, "override") ||
		                                                    HasModifier(method, "virtual"));
		var contracts = usesInheritance ? BindClassMethods(node, scope) : null;

		if (usesInheritance && contracts is null)
			return;

		if (HasModifier(node, "abstract"))
		{
			if (node.Children.Any(child => child.Kind is AstKind.Field or AstKind.Property or AstKind.Constructor))
				Unsupported(node, "Concrete storage on abstract classes");

			return;
		}

		if (!sdkStateful && !sdkStateless)
		{
			Unsupported(node, "Ordinary classes");

			return;
		}

		if (node.Children.Any(child => child.Kind is AstKind.GenericParameters or AstKind.GenericConstraintClause))
		{
			Unsupported(node, "Generic component classes");

			return;
		}

		var component = new ComponentSymbol(description.Name, description.Declaration, description.Scope)
		{
			StateTypeName = state.Name,
			StateScope = state.Scope,
		};

		CollectConfiguration(component);
		CollectEvents(component);

		if (!Components.TryAdd(component.Name, component))
		{
			Report(node, "HP2003", $"Duplicate component '{node.Value}'.");

			return;
		}

		var constructors = description.Declaration.Children.Where(child => child.Kind == AstKind.Constructor).ToList();

		if (constructors.Count > 1)
			Unsupported(constructors[1], "Constructor overloads");
		else if (constructors is [var constructor])
		{
			if (constructor.Value != description.Declaration.Value)
				Report(constructor, "HP2002", "A constructor must have the name of its description class.");
			else
				CollectFunction(constructor, description.Scope, configurationConstructor: component);
		}

		foreach (var member in node.Children.Where(child =>
			         child.Kind is not (AstKind.Attributes or AstKind.Visibility or AstKind.BaseClass)))
		{
			if (member.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "static", }))
			{
				Unsupported(member, "Static component members");

				continue;
			}

			if (sdkStateless && member.Kind is AstKind.Property or AstKind.Event or AstKind.Constructor)
				continue;

			if (sdkStateful && member.Value == "Description")
			{
				Report(member, "HP2002", "Description is an inherited read-only property.");

				continue;
			}

			if (member.Kind is AstKind.Field or AstKind.Property)
			{
				if (sdkStateless)
				{
					Report(member, "HP2002", "A stateless component cannot have persistent instance fields.");

					continue;
				}

				var typeNode = member.Children.FirstOrDefault(child => child.Kind == AstKind.Type);

				if (!TryType(typeNode, member, out var type, scope))
					continue;

				if (type.IsOwnedHandleSlot())
				{
					Unsupported(member, "Owned component state fields");

					continue;
				}

				if (type == PrimitiveType.Void)
				{
					Report(member, "HP2002", "A field cannot have type void.");

					continue;
				}

				if (member.Children.Any(child => child.Kind == AstKind.Attributes))
				{
					Unsupported(member, "Attributes on fields");

					continue;
				}

				var writable = true;
				var debugReadable = false;
				if (member.Kind == AstKind.Property)
				{
					if (!TryStateAccessors(member, out writable, out debugReadable))
						continue;

					debugReadable &= type.AllowsDebugInvocation();
				}

				var initializer = member.Kind == AstKind.Property
					? member.Children.LastOrDefault(child => child.Kind is not
						(AstKind.Type or AstKind.Visibility or AstKind.Accessor))
					: member.Children[^1] == typeNode ? null : member.Children[^1];
				if (!component.Fields.TryAdd(member.Value!,
					    new(new(component.Fields.Count, member.Value!, type), member, initializer)
					    {
						    Writable = writable,
						    DebugReadable = debugReadable,
					    }))
					Report(member,
						"HP2003",
						$"Duplicate {(member.Kind == AstKind.Field ? "field" : "property")} '{member.Value}'.");
			}
			else if (member.Kind != AstKind.Function)
				Unsupported(member, $"Component member '{member.Kind.DisplayName()}'");
		}

		var methods = contracts is null
			? declaredMethods.Select(method => (Method: method, Contract: (ClassMethodContract?)null))
			: contracts.Select(contract => (Method: contract.Declaration, Contract: (ClassMethodContract?)contract));

		foreach (var (method, contract) in methods)
		{
			if (method.Children.Any(child => child is { Kind: AstKind.Modifier, Value: "static", }))
				continue;

			if (method.Value is "DescribeChildren" or "OnConfigurationChanged" &&
			    contract?.DeclaringType.Scope?.Source.Package == "$sdk")
				continue;

			if (component.Fields.ContainsKey(method.Value!) ||
			    sdkStateless && component.Configuration.ContainsKey(method.Value!))
			{
				Report(method, "HP2003", $"Duplicate member '{method.Value}'.");

				continue;
			}

			CollectFunction(method,
				contract is null ? scope : contract.DeclaringType.Scope,
				component,
				contract: contract);
		}
	}

	private bool TryStateAccessors(AstNode property, out bool writable, out bool debugReadable)
	{
		writable = false;
		debugReadable = false;
		var accessors = property.Children.Where(child => child.Kind == AstKind.Accessor).ToList();
		var getters = accessors.Where(accessor => accessor.Value == "get").ToList();
		var setters = accessors.Where(accessor => accessor.Value == "set").ToList();
		if (getters is not [var getter] || setters.Count > 1 || accessors.Count != getters.Count + setters.Count ||
		    accessors.Any(accessor => accessor.Children.Any(child => child.Kind != AstKind.Visibility)))
		{
			Report(property,
				"HP2002",
				"Component state requires auto-properties with a get accessor and optional set accessor.");

			return false;
		}

		var visibility = Visibility(property);
		var explicitAccessors = accessors.Where(accessor =>
			accessor.Children.Any(child => child.Kind == AstKind.Visibility)).ToList();
		if (explicitAccessors.Count > 1 || explicitAccessors is [var restricted] &&
		    (accessors.Count != 2 ||
		     (visibility, Visibility(restricted)) is not (("public", "private" or "protected" or "internal") or
			    ("protected" or "internal", "private"))))
		{
			Report(property, "HP2002", "Only one accessor may specify visibility more restrictive than the property.");

			return false;
		}

		writable = setters.Count == 1;
		debugReadable = visibility == "public" && getter.Children.All(child => child.Kind != AstKind.Visibility);

		return true;
	}
}
