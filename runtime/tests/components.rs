use hotpotato_vm::application::{
	ComponentDescription, ComponentError, ComponentLifecycle, ComponentTree,
};

type Description = ComponentDescription<u8, &'static str, u32>;

fn description(kind: u8, key: Option<&'static str>, configuration: u32, code: u8) -> Description {
	Description {
		component_type: kind,
		key,
		configuration,
		code_identity: [code; 32],
	}
}

#[derive(Default)]
struct Fixture {
	desired: Vec<Description>,
	removed: Vec<(u64, Option<u32>)>,
	initialized: Vec<u64>,
	failed: Vec<&'static str>,
}

impl ComponentLifecycle<u8, &'static str, u32, u32> for Fixture {
	type InitializationError = &'static str;
	type Fault = &'static str;

	fn initialize(
		&mut self,
		id: u64,
		description: &Description,
	) -> Result<u32, Self::InitializationError> {
		self.initialized.push(id);
		if description.configuration == 999 {
			Err("invalid configuration")
		} else {
			Ok(description.configuration)
		}
	}

	fn describe_children(
		&mut self,
		_: u64,
		_: &u32,
		description: &Description,
	) -> Result<Vec<Description>, Self::Fault> {
		Ok(if description.component_type == 0 {
			self.desired.clone()
		} else {
			vec![]
		})
	}

	fn remove(&mut self, id: u64, state: Option<u32>) {
		self.removed.push((id, state));
	}

	fn child_failed(&mut self, _: u64, description: Description, _: Self::InitializationError) {
		self.failed.push(description.key.unwrap_or("unkeyed"));
	}
}

#[test]
fn unchanged_children_survive_parent_replacement_and_keyed_reordering() {
	let mut fixture = Fixture {
		desired: vec![
			description(1, Some("clock"), 10, 1),
			description(1, Some("battery"), 20, 1),
		],
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(8, 4);
	tree.reconcile(description(0, None, 1, 1), &mut fixture)
		.unwrap();
	let root = tree.root().unwrap();
	let prior = root.id;
	let clock = root.children()[0].id;
	let battery = root.children()[1].id;
	*tree.state_mut(clock).unwrap() = 65;

	fixture.desired.swap(0, 1);
	tree.reconcile(description(0, None, 1, 2), &mut fixture)
		.unwrap();
	let root = tree.root().unwrap();
	assert_ne!(root.id, prior);
	assert_eq!(root.children()[0].id, battery);
	assert_eq!(root.children()[1].id, clock);
	assert_eq!(root.children()[1].state, 65);
	assert_eq!(fixture.removed, vec![(prior, Some(1))]);

	fixture.desired[0].configuration = 21;
	tree.reconcile(description(0, None, 1, 2), &mut fixture)
		.unwrap();
	let root = tree.root().unwrap();
	assert_ne!(root.children()[0].id, battery);
	assert_eq!(root.children()[1].id, clock);
	assert_eq!(root.children()[1].state, 65);
	assert_eq!(fixture.removed.last(), Some(&(battery, Some(20))));
}

#[test]
fn unkeyed_components_match_type_and_position() {
	let mut fixture = Fixture {
		desired: vec![description(1, None, 10, 1), description(2, None, 20, 1)],
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(8, 4);
	tree.reconcile(description(0, None, 0, 1), &mut fixture)
		.unwrap();
	let first = tree.root().unwrap().children()[0].id;
	let second = tree.root().unwrap().children()[1].id;
	fixture.desired.swap(0, 1);
	tree.reconcile(description(0, None, 0, 1), &mut fixture)
		.unwrap();
	assert_ne!(tree.root().unwrap().children()[0].id, second);
	assert_ne!(tree.root().unwrap().children()[1].id, first);
	assert!(fixture.removed.contains(&(first, Some(10))));
	assert!(fixture.removed.contains(&(second, Some(20))));
}

#[test]
fn failed_child_is_cleaned_up_and_other_children_remain_active() {
	let mut fixture = Fixture {
		desired: vec![
			description(1, Some("bad"), 999, 1),
			description(2, Some("good"), 20, 1),
		],
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(8, 4);
	tree.reconcile(description(0, None, 0, 1), &mut fixture)
		.unwrap();
	assert_eq!(fixture.failed, vec!["bad"]);
	assert_eq!(tree.root().unwrap().children().len(), 1);
	assert_eq!(
		tree.root().unwrap().children()[0].description.key,
		Some("good")
	);
	assert_eq!(fixture.removed, vec![(fixture.initialized[1], None)]);

	let good = tree.root().unwrap().children()[0].id;
	fixture.desired.remove(0);
	tree.reconcile(description(0, None, 999, 1), &mut fixture)
		.unwrap_err();
	assert!(tree.root().is_none());
	assert!(fixture.removed.contains(&(good, Some(20))));
	assert!(fixture.removed.contains(&(fixture.initialized[3], None)));
}

#[test]
fn limits_and_duplicate_keys_stop_the_tree_and_release_state() {
	let mut fixture = Fixture {
		desired: vec![
			description(1, Some("same"), 10, 1),
			description(2, Some("same"), 20, 1),
		],
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(8, 4);
	assert!(matches!(
		tree.reconcile(description(0, None, 0, 1), &mut fixture),
		Err(ComponentError::DuplicateKey)
	));
	assert!(tree.root().is_none());
	assert_eq!(fixture.removed.len(), 1);
	fixture.desired.pop();
	let mut shallow = ComponentTree::new(8, 1);
	assert!(matches!(
		shallow.reconcile(description(0, None, 0, 1), &mut fixture),
		Err(ComponentError::LimitExceeded)
	));
	assert!(shallow.root().is_none());
	assert_eq!(fixture.removed.len(), 2);
}
