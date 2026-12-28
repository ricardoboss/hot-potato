use hotpotato_vm::scheduler::{
	Admission, AdmissionError, Delivery, EventRegistry, EventResourceError, Handler, PayloadAccess,
	Rejected, Scheduler,
};

fn handler(component: u64, function: usize, rank: i32, access: PayloadAccess) -> Handler {
	Handler {
		component,
		function,
		rank,
		access,
	}
}

#[test]
fn persistent_sources_preserve_payload_ownership_and_coalescing() {
	let mut events = EventRegistry::new(2, 3);
	let mut queue = Scheduler::new(3, 0).unwrap();
	let source = events
		.create(
			1,
			vec![
				handler(2, 0, 0, PayloadAccess::Mutable),
				handler(3, 1, 1, PayloadAccess::Read),
				handler(4, 2, -1, PayloadAccess::Move),
			],
			true,
		)
		.unwrap();

	assert_eq!(
		events.emit(&mut queue, 1, source, String::from("first")),
		Ok(Admission::Queued)
	);
	assert_eq!(
		events.emit(&mut queue, 1, source, String::from("latest")),
		Ok(Admission::Coalesced)
	);
	assert_eq!(
		events.emit(&mut queue, 2, source, String::from("wrong owner")),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: String::from("wrong owner"),
		})
	);
	let mut observed = Vec::new();
	while queue
		.dispatch_next(|_, handler, payload| {
			let value = match payload {
				Delivery::Mutable(value) => {
					value.push_str(" changed");
					value.clone()
				},
				Delivery::Read(value) => value.clone(),
				Delivery::Move(value) => value,
			};
			observed.push((handler.function, value));
		})
		.is_some()
	{}

	assert_eq!(
		observed,
		[
			(0, String::from("latest changed")),
			(1, String::from("latest changed")),
			(2, String::from("latest changed")),
		]
	);
	assert_eq!(
		events.emit(&mut queue, 1, source, String::from("again")),
		Ok(Admission::Queued)
	);
}

#[test]
fn invalidation_and_remapping_release_subscriptions_and_reject_stale_handles() {
	let mut events = EventRegistry::new(2, 2);
	let mut queue = Scheduler::new(2, 0).unwrap();
	let source = events
		.create(1, vec![handler(2, 0, 0, PayloadAccess::Read)], false)
		.unwrap();
	assert_eq!(
		events.create(
			1,
			vec![
				handler(2, 1, 0, PayloadAccess::Move),
				handler(3, 2, 0, PayloadAccess::Move),
			],
			false
		),
		Err(EventResourceError::MultipleConsumers)
	);
	assert_eq!(
		events.create(
			1,
			vec![
				handler(2, 1, 0, PayloadAccess::Read),
				handler(3, 2, 0, PayloadAccess::Read),
			],
			false
		),
		Err(EventResourceError::SubscriptionLimit)
	);
	events.remap_handlers(|_| Some(7));
	events.emit(&mut queue, 1, source, 12).unwrap();
	assert_eq!(
		queue.dispatch_next(|_, handler, _| handler.function),
		Some(7)
	);

	events.invalidate_component(2);
	queue.invalidate_component(2);
	assert_eq!(
		events.emit(&mut queue, 1, source, 12),
		Ok(Admission::NoSubscribers)
	);
	let other = events
		.create(1, vec![handler(3, 0, 0, PayloadAccess::Read)], false)
		.unwrap();
	assert_eq!(
		events.create(1, vec![], false),
		Err(EventResourceError::SourceLimit)
	);
	events.emit(&mut queue, 1, other, 13).unwrap();
	events.invalidate_component(1);
	queue.invalidate_component(1);
	assert_eq!(queue.pending(), 0);

	let replacement = events.create(1, vec![], false).unwrap();
	assert_ne!(source, replacement);
	assert_eq!(
		events.emit(&mut queue, 1, source, 14),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 14,
		})
	);
	events.clear();
	assert_eq!(
		events.emit(&mut queue, 1, replacement, 15),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 15,
		})
	);
}

#[test]
fn application_owns_event_sources_and_remaps_retained_connections() {
	use hotpotato_vm::application::{ApplicationLimits, ApplicationRuntime};

	let mut application = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_sources: 1,
		event_subscriptions: 1,
		event_handlers: 1,
		..ApplicationLimits::default()
	})
	.unwrap();
	assert!(application.events().is_none());
	application.activate();
	let (events, _) = application.events().unwrap();
	let source = events
		.register(
			1,
			vec![handler(2, 0, 0, PayloadAccess::Read)],
			false,
			hotpotato_vm::application::InlineEventLayout {
				declaration: None,
				words: vec![hotpotato_vm::ScalarType::U32],
			},
		)
		.unwrap();
	application.remap_handlers(|_| Some(9));
	let (events, queue) = application.events().unwrap();
	events.emit(queue, 1, source, 42).unwrap();
	assert_eq!(
		queue.dispatch_next(|_, handler, _| handler.function),
		Some(9)
	);
	application.invalidate_component(2);
	let (events, queue) = application.events().unwrap();
	assert_eq!(
		events.emit(queue, 1, source, 42),
		Ok(Admission::NoSubscribers)
	);

	application.stop();
	application.activate();
	let (events, queue) = application.events().unwrap();
	assert_eq!(
		events.emit(queue, 1, source, 42),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 42,
		})
	);
}

#[test]
fn replacing_connections_retains_admitted_handlers_but_never_redirects_payloads() {
	let mut events = EventRegistry::new(1, 2);
	let mut queue = Scheduler::new(4, 0).unwrap();
	let first = handler(2, 0, 0, PayloadAccess::Read);
	let retained = handler(3, 1, 1, PayloadAccess::Read);
	let replacement = handler(2, 2, 0, PayloadAccess::Read);
	let source = events.create(1, vec![first, retained], false).unwrap();
	assert_eq!(
		events.emit(&mut queue, 1, source, 42),
		Ok(Admission::Queued)
	);
	assert_eq!(
		events.rebind(&mut queue, 1, source, vec![first, retained, replacement]),
		Err(EventResourceError::SubscriptionLimit)
	);
	assert_eq!(queue.pending(), 2);

	events
		.rebind(&mut queue, 1, source, vec![replacement, retained])
		.unwrap();
	assert_eq!(queue.pending(), 1);
	assert_eq!(
		events.emit(&mut queue, 1, source, 43),
		Ok(Admission::Queued)
	);
	let mut observed = Vec::new();
	while queue
		.dispatch_next(|_, handler, payload| {
			let Delivery::Read(value) = payload else {
				panic!("expected read")
			};
			observed.push((handler.function, *value));
		})
		.is_some()
	{}

	assert_eq!(observed, [(2, 43), (1, 42), (1, 43)]);
	assert_eq!(queue.available(), 4);
}
