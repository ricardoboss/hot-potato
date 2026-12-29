use hotpotato_vm::ExecutionLimits;
use hotpotato_vm::application::{
	ApplicationLimits, ApplicationRuntime, ComponentDescription, ComponentError,
	ComponentLifecycle, ComponentTree,
};

type Description = ComponentDescription<u8, &'static str, u32>;

fn description(kind: u8, key: Option<&'static str>, configuration: u32, code: u8) -> Description {
	Description {
		component_type: kind,
		key,
		configuration,
		connections: Vec::new(),
		failure_handler: None,
		code_identity: [code; 32],
	}
}

#[derive(Default)]
struct Fixture {
	chain_depth: Option<u8>,
	desired: Vec<Description>,
	removed: Vec<(u64, Option<u32>)>,
	initialized: Vec<u64>,
	failed: Vec<&'static str>,
	fault_on_child_failure: bool,
	described: Vec<u64>,
}

impl ComponentLifecycle<u8, &'static str, u32, u32, u32> for Fixture {
	type InitializationError = &'static str;
	type Fault = &'static str;

	fn initialize(
		&mut self,
		id: u64,
		description: &Description,
		runtime: &mut ApplicationRuntime<u32>,
	) -> Result<u32, Self::InitializationError> {
		self.initialized.push(id);
		if description.configuration == 999 {
			runtime.objects().unwrap().allocate(id, 7, 16).unwrap();
			Err("invalid configuration")
		} else {
			Ok(description.configuration)
		}
	}

	fn describe_children(
		&mut self,
		id: u64,
		_: &mut u32,
		description: &Description,
		_: &mut ApplicationRuntime<u32>,
	) -> Result<Vec<Description>, Self::Fault> {
		self.described.push(id);
		if let Some(depth) = self.chain_depth {
			let kind = description.component_type + 1;
			return Ok(if kind <= depth {
				vec![crate::description(kind, None, u32::from(kind), 1)]
			} else {
				vec![]
			});
		}
		Ok(if description.component_type == 0 {
			self.desired.clone()
		} else {
			vec![]
		})
	}

	fn remove(&mut self, id: u64, state: Option<u32>) {
		self.removed.push((id, state));
	}

	fn child_failed(
		&mut self,
		_: u64,
		parent_state: &mut u32,
		_: &Description,
		description: Description,
		_: Self::InitializationError,
		runtime: &mut ApplicationRuntime<u32>,
	) -> Result<(), Self::Fault> {
		assert_eq!(runtime.objects().unwrap().bytes(), 0);
		assert_eq!(
			self.removed.last(),
			Some(&(*self.initialized.last().unwrap(), None))
		);
		self.failed.push(description.key.unwrap_or("unkeyed"));
		*parent_state += 1;
		if self.fault_on_child_failure {
			return Err("callback fault");
		}

		Ok(())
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
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 8,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 2,
		timers: 4,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	tree.reconcile(description(0, None, 1, 1), &mut fixture, &mut runtime)
		.unwrap();
	let root = tree.root().unwrap();
	let prior = root.id;
	let clock = root.children()[0].id;
	let battery = root.children()[1].id;
	*tree.state_mut(clock).unwrap() = 65;

	fixture.desired.swap(0, 1);
	tree.reconcile(description(0, None, 1, 2), &mut fixture, &mut runtime)
		.unwrap();
	let root = tree.root().unwrap();
	assert_ne!(root.id, prior);
	assert_eq!(root.children()[0].id, battery);
	assert_eq!(root.children()[1].id, clock);
	assert_eq!(root.children()[1].state, 65);
	assert_eq!(fixture.removed, vec![(prior, Some(1))]);

	fixture.desired[0].configuration = 21;
	tree.reconcile(description(0, None, 1, 2), &mut fixture, &mut runtime)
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
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 8,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 2,
		timers: 4,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime)
		.unwrap();
	let first = tree.root().unwrap().children()[0].id;
	let second = tree.root().unwrap().children()[1].id;
	fixture.desired.swap(0, 1);
	tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime)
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
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 0,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 2,
		timers: 4,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime)
		.unwrap();
	assert_eq!(fixture.failed, vec!["bad"]);
	assert_eq!(tree.root().unwrap().state, 1);
	assert_eq!(tree.root().unwrap().children().len(), 1);
	assert_eq!(
		tree.root().unwrap().children()[0].description.key,
		Some("good")
	);
	assert_eq!(fixture.removed, vec![(fixture.initialized[1], None)]);

	let good = tree.root().unwrap().children()[0].id;
	fixture.desired.remove(0);
	tree.reconcile(description(0, None, 999, 1), &mut fixture, &mut runtime)
		.unwrap_err();
	assert!(tree.root().is_none());
	assert!(fixture.removed.contains(&(good, Some(20))));
	assert!(fixture.removed.contains(&(fixture.initialized[3], None)));
}

#[test]
fn fault_in_child_failure_callback_cleans_up_the_tree() {
	let mut fixture = Fixture {
		desired: vec![
			description(2, Some("good"), 20, 1),
			description(1, Some("bad"), 999, 1),
		],
		fault_on_child_failure: true,
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(8, 4);
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 8,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 2,
		timers: 4,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	assert!(matches!(
		tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime),
		Err(ComponentError::Fault("callback fault"))
	));
	assert!(tree.root().is_none());
	assert_eq!(fixture.failed, vec!["bad"]);
	assert!(
		fixture
			.removed
			.contains(&(fixture.initialized[1], Some(20)))
	);
	assert!(fixture.removed.contains(&(fixture.initialized[2], None)));
	assert!(fixture.removed.contains(&(fixture.initialized[0], Some(1))));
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
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 8,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 2,
		timers: 4,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	assert!(matches!(
		tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime),
		Err(ComponentError::DuplicateKey)
	));
	assert!(tree.root().is_none());
	assert_eq!(fixture.removed.len(), 1);
	fixture.desired.pop();
	let mut shallow = ComponentTree::new(8, 1);
	assert!(matches!(
		shallow.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime),
		Err(ComponentError::LimitExceeded)
	));
	assert!(shallow.root().is_none());
	assert_eq!(fixture.removed.len(), 2);
}

#[test]
fn dispatch_mutates_component_state_and_replacement_invalidates_resources() {
	use hotpotato_vm::scheduler::{
		AdmissionError, EventKey, Handler, PayloadAccess, Rejected, TimerSpec,
	};

	let mut fixture = Fixture {
		desired: vec![description(1, Some("clock"), 10, 1)],
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(8, 4);
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 4,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 1,
		timers: 1,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime)
		.unwrap();
	let id = tree.root().unwrap().children()[0].id;
	let source = EventKey {
		component: id,
		event: 0,
	};
	let handler = Handler {
		component: id,
		function: 0,
		rank: 0,
		access: PayloadAccess::Read,
	};
	runtime
		.scheduler()
		.unwrap()
		.emit(source, 5, vec![handler], false)
		.unwrap();
	tree.dispatch_next(
		&mut runtime,
		&mut fixture,
		|state, _, _, _, _, _, _, _, _, _| {
			*state += 5;
			Ok(())
		},
	)
	.unwrap();
	assert_eq!(tree.root().unwrap().children()[0].state, 15);

	let object = runtime.objects().unwrap().allocate(id, 7, 16).unwrap();
	runtime.objects().unwrap().write(object, id, 7).unwrap()[0] = 42;
	let job = runtime
		.scheduler()
		.unwrap()
		.reserve_job(id, vec![handler])
		.unwrap();
	let (timers, scheduler) = runtime.timers().unwrap();
	timers
		.schedule(
			scheduler,
			TimerSpec {
				source,
				deadline: 100,
				period: None,
				handlers: vec![handler],
				coalescing: false,
			},
		)
		.unwrap();
	assert_eq!(scheduler.reserved(), 2);

	// Replacing the parent alone preserves the unaffected child and its work.
	tree.reconcile(description(0, None, 0, 2), &mut fixture, &mut runtime)
		.unwrap();
	assert_eq!(tree.root().unwrap().children()[0].id, id);
	assert_eq!(runtime.scheduler().unwrap().reserved(), 2);
	assert_eq!(
		runtime.objects().unwrap().read(object, id, 7).unwrap()[0],
		42
	);

	fixture.desired[0].code_identity = [2; 32];
	tree.reconcile(description(0, None, 0, 2), &mut fixture, &mut runtime)
		.unwrap();
	assert_ne!(tree.root().unwrap().children()[0].id, id);
	assert_eq!(runtime.objects().unwrap().objects(), 0);
	assert!(runtime.objects().unwrap().read(object, id, 7).is_err());
	assert_eq!(runtime.scheduler().unwrap().reserved(), 0);
	assert_eq!(runtime.timers().unwrap().0.next_deadline(), None);
	assert_eq!(
		runtime.scheduler().unwrap().complete_job(job, 42),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 42,
		})
	);
}

#[test]
fn callback_fault_releases_component_tree_without_disabling_runtime() {
	use hotpotato_vm::{
		ExecutionError,
		application::ApplicationState,
		scheduler::{EventKey, Handler, PayloadAccess},
	};
	let mut fixture = Fixture::default();
	let mut tree = ComponentTree::new(4, 2);
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 2,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 1,
		timers: 1,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	tree.reconcile(description(0, None, 2, 1), &mut fixture, &mut runtime)
		.unwrap();
	let id = tree.root().unwrap().id;
	runtime
		.scheduler()
		.unwrap()
		.emit(
			EventKey {
				component: id,
				event: 0,
			},
			0,
			vec![Handler {
				component: id,
				function: 1,
				rank: 0,
				access: PayloadAccess::Read,
			}],
			false,
		)
		.unwrap();
	let fault = ExecutionError {
		function_index: 1,
		offset: 0,
		message: "instruction limit exceeded",
	};
	assert_eq!(
		tree.dispatch_next(
			&mut runtime,
			&mut fixture,
			|_, _, _, _, _, _, _, _, _, _| Err::<(), _>(fault)
		),
		Err(fault)
	);
	assert!(tree.root().is_none());
	assert_eq!(runtime.state(), ApplicationState::Faulted(fault));
	assert_eq!(fixture.removed, vec![(id, Some(2))]);
	tree.reconcile(description(0, None, 3, 1), &mut fixture, &mut runtime)
		.unwrap();
	assert_ne!(tree.root().unwrap().id, id);
	assert_eq!(runtime.state(), ApplicationState::Running);
}

#[test]
fn rebuild_reconciles_only_the_requested_subtree() {
	let mut fixture = Fixture {
		desired: vec![description(1, None, 10, 1), description(2, None, 20, 1)],
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(8, 4);
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits::default()).unwrap();
	tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime)
		.unwrap();
	let root = tree.root().unwrap();
	let root_id = root.id;
	let first = root.children()[0].id;
	let second = root.children()[1].id;
	*tree.state_mut(first).unwrap() = 65;
	fixture.described.clear();
	assert!(tree.rebuild(first, &mut fixture, &mut runtime).unwrap());
	assert_eq!(fixture.described, vec![first]);
	assert_eq!(tree.root().unwrap().children()[0].state, 65);
	assert_eq!(tree.root().unwrap().children()[1].id, second);
	assert!(!tree.rebuild(u64::MAX, &mut fixture, &mut runtime).unwrap());
	fixture.desired.truncate(1);
	assert!(tree.rebuild(root_id, &mut fixture, &mut runtime).unwrap());
	assert_eq!(tree.root().unwrap().children().len(), 1);
	assert_eq!(tree.root().unwrap().children()[0].id, first);
	assert!(fixture.removed.contains(&(second, Some(20))));
}

#[test]
fn full_depth_rebuild_and_overflow_cleanup_preserve_order() {
	use hotpotato_vm::application::ApplicationState;

	let mut fixture = Fixture {
		chain_depth: Some(7),
		..Fixture::default()
	};
	let mut tree = ComponentTree::new(16, 8);
	let mut runtime = ApplicationRuntime::<u32>::new(ApplicationLimits::default()).unwrap();
	tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime)
		.unwrap();

	let ids = fixture.initialized.clone();
	assert_eq!(ids.len(), 8);
	let penultimate = ids[6];
	let original_leaf = ids[7];
	*tree.state_mut(penultimate).unwrap() = 65;
	fixture.described.clear();
	fixture.chain_depth = Some(6);
	assert!(
		tree.rebuild(penultimate, &mut fixture, &mut runtime)
			.unwrap()
	);
	assert_eq!(fixture.described, vec![penultimate]);
	assert_eq!(fixture.removed, vec![(original_leaf, Some(7))]);
	assert_eq!(tree.state_mut(penultimate), Some(&mut 65));

	fixture.chain_depth = Some(7);
	assert!(
		tree.rebuild(penultimate, &mut fixture, &mut runtime)
			.unwrap()
	);
	let new_leaf = *fixture.initialized.last().unwrap();
	assert_ne!(new_leaf, original_leaf);
	assert_eq!(tree.state_mut(new_leaf), Some(&mut 7));
	fixture.removed.clear();

	fixture.chain_depth = Some(8);
	assert!(matches!(
		tree.rebuild(new_leaf, &mut fixture, &mut runtime),
		Err(ComponentError::LimitExceeded)
	));
	assert!(tree.root().is_none());
	assert_eq!(runtime.state(), ApplicationState::Stopped);
	let removed = fixture
		.removed
		.iter()
		.map(|(id, _)| *id)
		.collect::<Vec<_>>();
	let mut expected = vec![new_leaf];
	expected.extend(ids[..7].iter().rev());
	assert_eq!(removed, expected);

	fixture.chain_depth = Some(7);
	tree.reconcile(description(0, None, 0, 1), &mut fixture, &mut runtime)
		.unwrap();
	assert!(tree.root().is_some());
	assert_eq!(runtime.state(), ApplicationState::Running);
}
