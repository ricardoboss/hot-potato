use hotpotato_vm::scheduler::{
	Admission, AdmissionError, Delivery, EventKey, Handler, PayloadAccess, Rejected, Scheduler,
};

fn source(component: u64, event: u64) -> EventKey {
	EventKey { component, event }
}

fn handler(component: u64, function: usize, rank: i32, access: PayloadAccess) -> Handler {
	Handler {
		component,
		function,
		rank,
		access,
	}
}

#[test]
fn ranked_fifo_and_ownership_order() {
	let mut queue = Scheduler::new(4, 1).unwrap();
	queue
		.emit(
			source(1, 0),
			String::from("first"),
			vec![
				handler(2, 1, 5, PayloadAccess::Read),
				handler(2, 2, -10, PayloadAccess::Move),
				handler(2, 3, 1, PayloadAccess::Mutable),
			],
			false,
		)
		.unwrap();
	queue
		.emit(
			source(3, 0),
			String::from("second"),
			vec![handler(4, 4, 1, PayloadAccess::Read)],
			false,
		)
		.unwrap();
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
			(3, String::from("first changed")),
			(4, String::from("second")),
			(1, String::from("first changed")),
			(2, String::from("first changed")),
		]
	);
	assert_eq!(queue.available(), 4);
}

#[test]
fn a_consumer_waits_for_borrowers_without_preempting_unrelated_higher_rank_work() {
	let mut queue = Scheduler::new(3, 0).unwrap();
	queue
		.emit(
			source(1, 0),
			String::from("owned"),
			vec![
				handler(2, 1, 10, PayloadAccess::Mutable),
				handler(2, 2, 0, PayloadAccess::Move),
			],
			false,
		)
		.unwrap();
	queue
		.emit(
			source(3, 0),
			String::from("unrelated"),
			vec![handler(4, 3, 5, PayloadAccess::Read)],
			false,
		)
		.unwrap();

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
			(3, String::from("unrelated")),
			(1, String::from("owned changed")),
			(2, String::from("owned changed")),
		]
	);
}

#[test]
fn emission_rejects_all_handlers_and_returns_payload() {
	let mut queue = Scheduler::new(2, 1).unwrap();
	let readers = vec![
		handler(2, 1, 0, PayloadAccess::Read),
		handler(3, 2, 0, PayloadAccess::Read),
	];
	queue
		.emit(
			source(1, 0),
			String::from("existing"),
			vec![readers[0]],
			false,
		)
		.unwrap();

	assert_eq!(
		queue.emit(source(1, 1), String::from("owned"), readers, false),
		Err(Rejected {
			reason: AdmissionError::QueueFull,
			payload: String::from("owned"),
		})
	);
	assert_eq!(queue.pending(), 1);
	assert_eq!(
		queue.emit(
			source(1, 2),
			String::from("one owner"),
			vec![
				handler(2, 1, 0, PayloadAccess::Move),
				handler(3, 2, 0, PayloadAccess::Move),
			],
			false,
		),
		Err(Rejected {
			reason: AdmissionError::MultipleConsumers,
			payload: String::from("one owner"),
		})
	);
	assert_eq!(queue.pending(), 1);
}

#[test]
fn equal_rank_uses_registration_order() {
	let mut queue = Scheduler::new(3, 0).unwrap();
	queue
		.emit(
			source(1, 0),
			1u32,
			vec![
				handler(2, 10, 0, PayloadAccess::Read),
				handler(2, 11, 0, PayloadAccess::Read),
			],
			false,
		)
		.unwrap();
	queue
		.emit(
			source(3, 0),
			2,
			vec![handler(4, 12, 0, PayloadAccess::Read)],
			false,
		)
		.unwrap();

	for expected in [10, 11, 12] {
		assert_eq!(
			queue.dispatch_next(|_, handler, _| handler.function),
			Some(expected)
		);
	}
}

#[test]
fn coalesce_only_before_dispatch_and_retain_positions() {
	let mut queue = Scheduler::new(4, 1).unwrap();
	let key = source(1, 0);
	let readers = vec![
		handler(2, 10, 1, PayloadAccess::Read),
		handler(3, 11, 2, PayloadAccess::Read),
	];
	assert_eq!(
		queue.emit(key, 1, readers.as_slice(), true),
		Ok(Admission::Queued)
	);
	queue
		.emit(
			source(4, 0),
			99,
			vec![handler(4, 12, 1, PayloadAccess::Read)],
			false,
		)
		.unwrap();
	assert_eq!(
		queue.emit(key, 2, readers.as_slice(), true),
		Ok(Admission::Coalesced)
	);
	assert_eq!(queue.pending(), 3);

	let first = queue.dispatch_next(|_, handler, payload| match payload {
		Delivery::Read(value) => (handler.function, *value),
		_ => panic!("expected read delivery"),
	});
	assert_eq!(first, Some((10, 2)));
	assert_eq!(queue.emit(key, 3, readers, true), Ok(Admission::Queued));

	let expected = [(12, 99), (10, 3), (11, 2), (11, 3)];
	for expected in expected {
		assert_eq!(
			queue.dispatch_next(|_, handler, payload| match payload {
				Delivery::Read(value) => (handler.function, *value),
				_ => panic!("expected read delivery"),
			}),
			Some(expected)
		);
	}
	assert_eq!(queue.pending(), 0);
}

#[test]
fn coalescing_reuses_slots_when_queue_is_full() {
	let mut queue = Scheduler::new(1, 0).unwrap();
	let key = source(1, 2);
	let readers = vec![handler(2, 3, 0, PayloadAccess::Read)];
	queue.emit(key, 1, readers.as_slice(), true).unwrap();
	assert_eq!(queue.available(), 0);
	assert_eq!(
		queue.emit(key, 2, readers.as_slice(), true),
		Ok(Admission::Coalesced)
	);
	assert_eq!(
		queue.emit(source(1, 3), 9, readers.as_slice(), true),
		Err(Rejected {
			reason: AdmissionError::QueueFull,
			payload: 9,
		})
	);
	assert_eq!(
		queue.dispatch_next(|_, _, payload| match payload {
			Delivery::Read(value) => *value,
			_ => panic!("expected read"),
		}),
		Some(2)
	);
}

#[test]
fn job_completion_uses_reserved_capacity() {
	let mut queue = Scheduler::new(3, 1).unwrap();
	let handlers = vec![
		handler(2, 1, 2, PayloadAccess::Read),
		handler(3, 2, 0, PayloadAccess::Move),
	];
	let job = queue.reserve_job(1, handlers.clone()).unwrap();
	assert_eq!(queue.reserved(), 2);
	assert_eq!(
		queue.reserve_job(1, vec![]),
		Err(AdmissionError::JobQueueFull)
	);
	queue
		.emit(
			source(4, 0),
			String::from("unrelated"),
			vec![handler(4, 3, 1, PayloadAccess::Read)],
			false,
		)
		.unwrap();
	assert_eq!(queue.available(), 0);
	assert_eq!(
		queue.emit(source(4, 1), String::from("rejected"), handlers, false),
		Err(Rejected {
			reason: AdmissionError::QueueFull,
			payload: String::from("rejected"),
		})
	);
	assert_eq!(
		queue.complete_job(job, String::from("premature")),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: String::from("premature")
		})
	);
	assert_eq!(queue.reserved(), 2);
	assert_eq!(queue.start_next_job(), Some(job));
	assert_eq!(
		queue.complete_job(job, String::from("completion")),
		Ok(Admission::Queued)
	);
	assert_eq!((queue.pending(), queue.reserved()), (3, 0));

	for expected in [3, 1, 2] {
		assert_eq!(
			queue.dispatch_next(|_, handler, _| handler.function),
			Some(expected)
		);
	}
	assert_eq!(queue.available(), 3);
}

#[test]
fn component_removal_invalidates_owned_work_and_subscriptions() {
	let mut queue = Scheduler::new(6, 2).unwrap();
	let obsolete = queue
		.reserve_job(1, vec![handler(2, 1, 0, PayloadAccess::Read)])
		.unwrap();
	let unrelated = queue
		.reserve_job(
			3,
			vec![
				handler(1, 2, 0, PayloadAccess::Read),
				handler(4, 3, 0, PayloadAccess::Read),
			],
		)
		.unwrap();
	queue
		.emit(
			source(1, 1),
			10,
			vec![handler(4, 4, 0, PayloadAccess::Read)],
			false,
		)
		.unwrap();
	queue
		.emit(
			source(3, 1),
			20,
			vec![
				handler(1, 5, 0, PayloadAccess::Read),
				handler(4, 6, 0, PayloadAccess::Read),
			],
			false,
		)
		.unwrap();

	queue.invalidate_component(1);
	assert_eq!((queue.pending(), queue.reserved()), (1, 1));
	assert_eq!(
		queue.complete_job(obsolete, 42),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 42,
		})
	);
	assert_eq!(queue.start_next_job(), Some(unrelated));
	queue.complete_job(unrelated, 43).unwrap();

	assert_eq!(
		queue.dispatch_next(|_, handler, _| handler.function),
		Some(6)
	);
	assert_eq!(
		queue.dispatch_next(|_, handler, _| handler.function),
		Some(3)
	);
	assert_eq!(queue.available(), 6);
}

#[test]
fn callback_can_submit_but_cannot_dispatch_recursively() {
	let mut queue = Scheduler::new(1, 1).unwrap();
	let readers = vec![handler(2, 1, 0, PayloadAccess::Read)];
	queue
		.emit(source(1, 0), 42, readers.clone(), false)
		.unwrap();
	assert_eq!(
		queue.dispatch_next(|queue, _, _| {
			queue.emit(source(1, 0), 43, readers, false).unwrap();
			assert!(queue.dispatch_next(|_, _, _| ()).is_none());
			1
		}),
		Some(1)
	);
	assert_eq!(
		queue.dispatch_next(|_, _, delivery| match delivery {
			Delivery::Read(value) => *value,
			_ => panic!("expected read"),
		}),
		Some(43)
	);
}

#[test]
fn cancel_job_releases_slots_and_late_completion_returns_payload() {
	let mut queue = Scheduler::new(1, 1).unwrap();
	let job = queue
		.reserve_job(1, vec![handler(2, 1, 0, PayloadAccess::Read)])
		.unwrap();
	assert_eq!(queue.available(), 0);
	assert!(queue.cancel_job(job));
	assert_eq!(queue.available(), 1);
	assert_eq!(
		queue.complete_job(job, 5),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 5,
		})
	);
}

#[test]
fn ranked_worker_starts_only_one_job_with_fifo_ties() {
	let mut queue = Scheduler::<u32>::new(3, 3).unwrap();
	let first = queue.reserve_ranked_job(1, 5, vec![]).unwrap();
	let urgent = queue.reserve_ranked_job(2, 1, vec![]).unwrap();
	let equal = queue.reserve_ranked_job(3, 1, vec![]).unwrap();

	assert_eq!(queue.start_next_job(), Some(urgent));
	assert_eq!(queue.start_next_job(), None);
	assert_eq!(queue.complete_job(urgent, 42), Ok(Admission::NoSubscribers));
	assert_eq!(queue.start_next_job(), Some(equal));
	assert_eq!(queue.complete_job(equal, 43), Ok(Admission::NoSubscribers));
	assert_eq!(queue.start_next_job(), Some(first));
}

#[test]
fn canceled_running_job_holds_capacity_until_worker_finishes() {
	let mut queue = Scheduler::new(1, 1).unwrap();
	let callback = handler(1, 1, 0, PayloadAccess::Read);
	let job = queue.reserve_job(1, vec![callback]).unwrap();
	assert_eq!(queue.start_next_job(), Some(job));
	assert!(queue.cancel_job(job));
	assert_eq!(queue.available(), 1);
	assert_eq!(
		queue.reserve_job(1, vec![]),
		Err(AdmissionError::JobQueueFull)
	);
	assert_eq!(queue.start_next_job(), None);
	assert_eq!(
		queue.complete_job(job, 42),
		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: 42,
		})
	);
	assert!(queue.reserve_job(2, vec![]).is_ok());
}

#[test]
fn replacing_application_does_not_start_second_worker_or_deliver_old_result() {
	let mut queue = Scheduler::new(3, 2).unwrap();
	let job = queue
		.reserve_job(1, vec![handler(1, 1, 0, PayloadAccess::Read)])
		.unwrap();
	assert_eq!(queue.start_next_job(), Some(job));
	queue.reserve_job(1, vec![]).unwrap();
	queue.invalidate_component(1);
	queue.clear();
	assert_eq!(queue.available(), 3);

	let replacement = queue
		.reserve_job(2, vec![handler(2, 2, 0, PayloadAccess::Read)])
		.unwrap();
	assert_eq!(queue.start_next_job(), None);
	assert!(queue.complete_job(job, 42).is_err());
	assert_eq!(queue.pending(), 0);
	assert_eq!(queue.start_next_job(), Some(replacement));
	assert_eq!(queue.complete_job(replacement, 43), Ok(Admission::Queued));
	assert_eq!(
		queue.dispatch_next(|_, handler, _| handler.component),
		Some(2)
	);
}

#[test]
fn admitted_owned_jobs_transfer_only_to_the_single_worker() {
	let mut queue = Scheduler::<u32, String>::with_job_payloads(2, 2).unwrap();
	let first = queue
		.submit_job(
			1,
			5,
			String::from("slow"),
			vec![handler(1, 2, 0, PayloadAccess::Read)],
		)
		.unwrap();
	let urgent = queue
		.submit_job(
			2,
			1,
			String::from("urgent"),
			vec![handler(2, 1, 0, PayloadAccess::Read)],
		)
		.unwrap();
	assert_eq!(
		queue.submit_job(3, 0, String::from("rejected"), vec![]),
		Err(Rejected {
			reason: AdmissionError::JobQueueFull,
			payload: String::from("rejected"),
		})
	);
	assert_eq!(
		queue.take_next_job(),
		Some((urgent, String::from("urgent")))
	);
	assert_eq!(queue.take_next_job(), None);
	assert!(queue.cancel_job(urgent));
	assert_eq!(queue.take_next_job(), None);
	assert!(queue.complete_job(urgent, 42).is_err());
	assert_eq!(queue.take_next_job(), Some((first, String::from("slow"))));
	assert_eq!(queue.complete_job(first, 1), Ok(Admission::Queued));
}

#[test]
fn canceling_queued_owned_work_drops_its_payload_without_starting_it() {
	use std::{cell::Cell, rc::Rc};
	struct Task(Rc<Cell<usize>>);
	impl Drop for Task {
		fn drop(&mut self) {
			self.0.set(self.0.get() + 1);
		}
	}
	let dropped = Rc::new(Cell::new(0));
	let mut queue = Scheduler::<u32, Task>::with_job_payloads(1, 1).unwrap();
	let job = queue
		.submit_job(1, 0, Task(dropped.clone()), vec![])
		.ok()
		.unwrap();
	assert_eq!(dropped.get(), 0);
	assert!(queue.cancel_job(job));
	assert_eq!(dropped.get(), 1);
	assert!(queue.take_next_job().is_none());
}

#[test]
fn utc_jobs_wait_without_blocking_immediate_work_and_run_once() {
	let mut queue = Scheduler::<u32, u32>::with_job_payloads(4, 3).unwrap();
	let callback = || vec![handler(1, 0, 0, PayloadAccess::Read)];
	let late = queue
		.submit_job_at(1, -2, 1, callback(), Some(2_000))
		.unwrap();
	let early = queue
		.submit_job_at(1, -1, 2, callback(), Some(1_000))
		.unwrap();
	let immediate = queue.submit_job(1, 5, 3, callback()).unwrap();
	assert_eq!(queue.reserved(), 3);
	assert_eq!(queue.next_job_delay(None), Some(0));
	assert_eq!(queue.take_next_job_at(None), Some((immediate, 3)));
	assert!(queue.take_next_job_at(Some(3_000)).is_none());
	assert_eq!(queue.next_job_delay(Some(3_000)), None);
	queue.complete_job(immediate, 3).unwrap();
	assert!(queue.take_next_job_at(None).is_none());
	assert_eq!(queue.next_job_delay(Some(800)), Some(200));
	assert!(queue.take_next_job_at(Some(999)).is_none());
	// Both jobs become overdue on first valid time; rank determines the dispatch order.
	assert_eq!(queue.take_next_job_at(Some(3_000)), Some((late, 1)));
	queue.complete_job(late, 1).unwrap();
	// A correction backwards only delays work not yet started.
	assert!(queue.take_next_job_at(Some(500)).is_none());
	assert_eq!(queue.take_next_job_at(Some(1_000)), Some((early, 2)));
	queue.complete_job(early, 2).unwrap();
	assert!(queue.take_next_job_at(Some(3_000)).is_none());
	assert_eq!(queue.reserved(), 0);
	assert_eq!(queue.pending(), 3);
}
