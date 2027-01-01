use hotpotato_vm::{
	ExecutionLimits, Program,
	application::{ApplicationLimits, ApplicationRuntime, ApplicationState},
	execute,
	scheduler::{AdmissionError, EventKey, Handler, PayloadAccess, Rejected, TimerSpec},
};

const IMAGE: [u8; 33] = [
	b'H', b'P', b'B', b'C', 2, 0, 1, 0, 1, 0, b'F', 8, 0, 0, 0, 0, 11, 0, 0, 0, 1, 8, 42, 0, 0, 0,
	0, 0, 0, 0, 9, 0, 0,
];

fn handler(component: u64, rank: i32) -> Handler {
	Handler {
		component,
		function: 0,
		rank,
		access: PayloadAccess::Read,
	}
}

fn source(component: u64) -> EventKey {
	EventKey {
		component,
		event: 0,
	}
}

#[test]
fn application_fault_clears_work_without_disabling_runtime() {
	let program = Program::load(&IMAGE).unwrap();
	let mut app = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 3,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 1,
		timers: 1,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits {
			instructions: 1,
			..ExecutionLimits::default()
		},
	})
	.unwrap();
	assert_eq!(app.state(), ApplicationState::Stopped);
	assert!(app.scheduler().is_none());
	app.activate();
	let object = app.objects().unwrap().allocate(1, 7, 16).unwrap();
	let job = app
		.scheduler()
		.unwrap()
		.reserve_job(1, vec![handler(2, 1)])
		.unwrap();
	app.scheduler()
		.unwrap()
		.emit(source(1), 0, vec![handler(2, 0), handler(3, 1)], false)
		.unwrap();
	let (timers, scheduler) = app.timers().unwrap();
	timers
		.schedule(
			scheduler,
			TimerSpec {
				source: source(1),
				deadline: 100,
				period: None,
				handlers: vec![],
				coalescing: false,
			},
		)
		.unwrap();

	let fault = app
		.dispatch_next(|_, _, _, _, _, handler, _, limits| {
			execute(&program, handler.function, &[], limits)
		})
		.unwrap_err();
	assert_eq!(fault.message, "instruction limit exceeded");
	assert_eq!(app.state(), ApplicationState::Faulted(fault));
	assert!(app.scheduler().is_none());
	assert!(app.timers().is_none());
	assert!(app.objects().is_none());
	assert_eq!(
		app.dispatch_next(|_, _, _, _, _, _, _, _| Ok::<(), _>(())),
		Ok(None)
	);

	app.activate();
	assert_eq!(app.scheduler().unwrap().available(), 3);
	assert_eq!(app.timers().unwrap().0.next_deadline(), None);
	assert_eq!(app.objects().unwrap().objects(), 0);
	assert!(app.objects().unwrap().read(object, 1, 7).is_err());
	assert_eq!(
		app.scheduler().unwrap().complete_job(job, 42),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 42,
		})
	);
	assert_eq!(
		app.dispatch_next(|_, _, _, _, _, _, _, _| Ok::<(), _>(())),
		Ok(None)
	);
}

#[test]
fn each_callback_receives_its_own_instruction_budget() {
	let program = Program::load(&IMAGE).unwrap();
	let mut app = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 2,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 0,
		timers: 0,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits {
			instructions: 2,
			..ExecutionLimits::default()
		},
	})
	.unwrap();
	app.activate();
	app.scheduler()
		.unwrap()
		.emit(source(1), 0, vec![handler(2, 0), handler(3, 0)], false)
		.unwrap();

	for _ in 0..2 {
		assert_eq!(
			app.dispatch_next(|_, _, _, _, _, handler, _, limits| {
				execute(&program, handler.function, &[], limits)
			}),
			Ok(Some(Some(42)))
		);
	}
	app.stop();
	assert_eq!(app.state(), ApplicationState::Stopped);
}

#[test]
fn old_job_and_timer_ids_cannot_target_a_new_application() {
	let limits = ApplicationLimits {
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
	};
	let mut old = ApplicationRuntime::<u32>::new(limits).unwrap();
	old.activate();
	let job = old
		.scheduler()
		.unwrap()
		.reserve_job(1, vec![handler(1, 0)])
		.unwrap();
	let (timers, scheduler) = old.timers().unwrap();
	let timer = timers
		.schedule(
			scheduler,
			TimerSpec {
				source: source(1),
				deadline: 100,
				period: None,
				handlers: vec![],
				coalescing: false,
			},
		)
		.unwrap();

	let mut next = ApplicationRuntime::<u32>::new(limits).unwrap();
	next.activate();
	let next_job = next
		.scheduler()
		.unwrap()
		.reserve_job(1, vec![handler(1, 0)])
		.unwrap();
	let (timers, scheduler) = next.timers().unwrap();
	let next_timer = timers
		.schedule(
			scheduler,
			TimerSpec {
				source: source(1),
				deadline: 100,
				period: None,
				handlers: vec![],
				coalescing: false,
			},
		)
		.unwrap();
	assert_ne!(job, next_job);
	assert_ne!(timer, next_timer);
	let (timers, scheduler) = next.timers().unwrap();
	assert!(!timers.cancel(scheduler, timer));
	assert_eq!(
		next.scheduler().unwrap().complete_job(job, 42),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 42,
		})
	);
	assert_eq!(next.start_next_job(), Some(next_job));
	assert!(next.complete_job(next_job, 43).is_ok());
}

#[test]
fn retained_callback_indices_rebind_and_obsolete_subscribers_release_capacity() {
	use hotpotato_vm::scheduler::TimerSpec;
	use std::num::NonZeroU64;

	let mut app = ApplicationRuntime::<u32>::new(ApplicationLimits {
		event_handlers: 7,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 1,
		timers: 2,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	app.activate();
	let keep = Handler {
		function: 1,
		..handler(1, 0)
	};
	let obsolete = Handler {
		function: 2,
		..handler(2, 0)
	};
	let handlers = vec![keep, obsolete];
	app.scheduler()
		.unwrap()
		.emit(source(1), 1, handlers.clone(), false)
		.unwrap();
	let job = app
		.scheduler()
		.unwrap()
		.reserve_job(1, handlers.clone())
		.unwrap();
	let (timers, scheduler) = app.timers().unwrap();
	timers
		.schedule(
			scheduler,
			TimerSpec {
				source: source(1),
				deadline: 100,
				period: None,
				handlers: handlers.clone(),
				coalescing: false,
			},
		)
		.unwrap();
	timers
		.schedule(
			scheduler,
			TimerSpec {
				source: source(1),
				deadline: 100,
				period: NonZeroU64::new(100),
				handlers,
				coalescing: false,
			},
		)
		.unwrap();
	assert_eq!(scheduler.reserved(), 4);
	assert_eq!(scheduler.pending(), 2);

	app.remap_handlers(|handler| (handler.function == 1).then_some(9));
	assert_eq!(app.scheduler().unwrap().reserved(), 2);
	assert_eq!(app.scheduler().unwrap().pending(), 1);
	assert_eq!(app.start_next_job(), Some(job));
	app.complete_job(job, 2).unwrap();
	app.service_timers(
		100,
		|_| 3,
		|expiration| assert!(expiration.admission.is_ok()),
	);
	let mut called = Vec::new();
	while app
		.dispatch_next(|_, _, _, _, _, handler, _, _| {
			called.push(handler.function);
			Ok(())
		})
		.unwrap()
		.is_some()
	{}
	assert_eq!(called, vec![9, 9, 9, 9]);
	assert_eq!(app.scheduler().unwrap().available(), 7);
}

#[test]
fn stopped_application_releases_running_worker_when_it_finishes() {
	let mut app = ApplicationRuntime::<u32>::new(ApplicationLimits {
		native_jobs: 1,
		..ApplicationLimits::default()
	})
	.unwrap();
	app.activate();
	let id = app
		.scheduler()
		.unwrap()
		.reserve_job(1, vec![handler(1, 0)])
		.unwrap();
	assert_eq!(app.start_next_job(), Some(id));
	app.stop();
	assert_eq!(app.start_next_job(), None);
	assert_eq!(
		app.complete_job(id, 42),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 42,
		})
	);
	app.activate();
	assert!(!app.has_pending());
	let next = app
		.scheduler()
		.unwrap()
		.reserve_job(2, vec![handler(2, 0)])
		.unwrap();
	assert_eq!(app.start_next_job(), Some(next));
}

#[test]
fn stopped_runtime_transfers_and_reclaims_owned_job_input_and_completion() {
	let mut app = ApplicationRuntime::<String, Vec<u8>>::with_job_payloads(ApplicationLimits {
		native_jobs: 1,
		..ApplicationLimits::default()
	})
	.unwrap();
	app.activate();
	let id = app
		.scheduler()
		.unwrap()
		.submit_job(1, 0, vec![1, 2, 3], vec![handler(1, 0)])
		.unwrap();
	assert_eq!(app.take_next_job(), Some((id, vec![1, 2, 3])));
	app.stop();
	assert_eq!(
		app.complete_job(id, String::from("old result")),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: String::from("old result"),
		})
	);
	app.activate();
	let next = app
		.scheduler()
		.unwrap()
		.submit_job(2, 0, vec![4], vec![])
		.unwrap();
	assert_eq!(app.take_next_job(), Some((next, vec![4])));
}

#[test]
fn queued_and_running_owned_allocations_share_application_budget() {
	use hotpotato_vm::memory::{ObjectStoreError, OwnedObject};

	let mut app =
		ApplicationRuntime::<OwnedObject, OwnedObject>::with_job_payloads(ApplicationLimits {
			event_handlers: 3,
			native_jobs: 1,
			objects: 3,
			object_bytes: 12,
			..ApplicationLimits::default()
		})
		.unwrap();
	app.activate();
	let handlers = vec![handler(2, 0), handler(3, 10)];
	let detach = |app: &mut ApplicationRuntime<OwnedObject, OwnedObject>, value| {
		let objects = app.objects().unwrap();
		let handle = objects.allocate(1, 10, 4).unwrap();
		objects
			.write(handle, 1, 10)
			.unwrap()
			.copy_from_slice(&[value; 4]);
		objects.detach(handle, 1, 10).unwrap()
	};
	let first = detach(&mut app, 1);
	app.scheduler()
		.unwrap()
		.emit(source(1), first, handlers.clone(), true)
		.unwrap();
	let latest = detach(&mut app, 2);
	app.scheduler()
		.unwrap()
		.emit(source(1), latest, handlers.clone(), true)
		.unwrap();
	assert_eq!(app.objects().unwrap().bytes(), 4);

	let input = detach(&mut app, 3);
	let job = app
		.scheduler()
		.unwrap()
		.submit_job(1, 0, input, vec![handler(1, 0)])
		.unwrap();
	let rejected = detach(&mut app, 4);
	let rejected = app
		.scheduler()
		.unwrap()
		.emit(source(4), rejected, handlers, false)
		.unwrap_err();
	assert_eq!(rejected.reason, AdmissionError::QueueFull);
	assert_eq!(rejected.payload.bytes(), [4; 4]);
	let restored = app.objects().unwrap().attach(rejected.payload, 1).unwrap();
	assert_eq!(
		app.objects().unwrap().read(restored, 1, 10).unwrap(),
		[4; 4]
	);
	app.objects().unwrap().release(restored, 1, 10).unwrap();

	let (id, running) = app.take_next_job().unwrap();
	assert_eq!(id, job);
	app.stop();
	app.activate();
	assert_eq!(app.objects().unwrap().bytes(), 4);
	assert_eq!(
		app.objects().unwrap().allocate(2, 20, 9),
		Err(ObjectStoreError::ByteLimit)
	);
	let discarded = app.complete_job(id, running).unwrap_err();
	assert_eq!(discarded.reason, AdmissionError::InvalidReservation);
	drop(discarded);
	assert_eq!(app.objects().unwrap().bytes(), 0);
	assert_eq!(app.objects().unwrap().objects(), 0);
}
