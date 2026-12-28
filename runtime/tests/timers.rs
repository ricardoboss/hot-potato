use std::num::NonZeroU64;

use hotpotato_vm::scheduler::{
	Admission, AdmissionError, EventKey, Handler, PayloadAccess, Rejected, Scheduler, TimerQueue,
	TimerSpec,
};

fn spec(owner: u64, deadline: u64, period: Option<NonZeroU64>) -> TimerSpec {
	TimerSpec {
		source: EventKey {
			component: owner,
			event: 0,
		},
		deadline,
		period,
		handlers: vec![Handler {
			component: owner,
			function: 0,
			rank: 0,
			access: PayloadAccess::Read,
		}],
		coalescing: false,
	}
}

#[test]
fn periodic_deadlines_do_not_drift_after_late_dispatch() {
	let mut timers = TimerQueue::new(2).unwrap();
	let mut queue = Scheduler::new(3, 0).unwrap();
	let periodic = timers
		.schedule(&mut queue, spec(1, 100, NonZeroU64::new(100)))
		.unwrap();
	assert!(timers.pop_due(&mut queue, 99, |_| ()).is_none());

	for deadline in [100, 200, 300] {
		let expiration = timers.pop_due(&mut queue, 350, |_| ()).unwrap();
		let tick = expiration.tick;
		let admission = expiration.admission;
		assert_eq!((tick.id, tick.deadline), (periodic, deadline));
		assert_eq!(admission, Ok(Admission::Queued));
	}
	assert!(timers.pop_due(&mut queue, 350, |_| ()).is_none());
	assert_eq!(timers.next_deadline(), Some(400));
}

#[test]
fn one_shot_can_rearm_for_a_delay_after_work() {
	let mut timers = TimerQueue::new(1).unwrap();
	let mut queue = Scheduler::new(1, 0).unwrap();
	let first = timers.schedule(&mut queue, spec(1, 100, None)).unwrap();
	assert_eq!(
		timers.pop_due(&mut queue, 120, |_| ()).unwrap().tick.id,
		first
	);
	assert!(timers.next_deadline().is_none());
	queue.dispatch_next(|_, _, _| ()).unwrap();

	let after_job = timers
		.schedule(&mut queue, spec(1, 250 + 100, None))
		.unwrap();
	assert_ne!(first, after_job);
	assert!(timers.pop_due(&mut queue, 349, |_| ()).is_none());
	assert_eq!(
		timers.pop_due(&mut queue, 350, |_| ()).unwrap().tick.id,
		after_job
	);
}

#[test]
fn capacity_deadline_order_and_component_cancellation() {
	let mut timers = TimerQueue::new(3).unwrap();
	let mut queue = Scheduler::new(4, 0).unwrap();
	let first = timers.schedule(&mut queue, spec(1, 100, None)).unwrap();
	let second = timers.schedule(&mut queue, spec(2, 100, None)).unwrap();
	let earlier = timers.schedule(&mut queue, spec(2, 50, None)).unwrap();
	assert_eq!(
		timers.schedule(&mut queue, spec(3, 100, None)),
		Err(AdmissionError::TimerQueueFull)
	);
	assert_eq!(
		timers.pop_due(&mut queue, 100, |_| ()).unwrap().tick.id,
		earlier
	);
	assert_eq!(
		timers.pop_due(&mut queue, 100, |_| ()).unwrap().tick.id,
		first
	);
	timers.invalidate_component(&mut queue, 2);
	assert!(!timers.cancel(&mut queue, second));
	assert!(timers.next_deadline().is_none());
	assert_eq!(queue.reserved(), 0);
	assert_eq!(queue.available(), 3);
}

#[test]
fn one_shot_reserves_every_handler_before_arming() {
	let mut timers = TimerQueue::new(3).unwrap();
	let mut queue = Scheduler::new(3, 0).unwrap();
	let mut once = spec(1, 100, None);
	once.handlers.push(Handler {
		component: 2,
		..once.handlers[0]
	});
	let timer = timers.schedule(&mut queue, once).unwrap();
	assert_eq!(queue.reserved(), 2);

	let external = spec(3, 0, None);
	assert_eq!(
		queue.emit(external.source, 1, external.handlers, false),
		Ok(Admission::Queued)
	);
	assert_eq!(queue.available(), 0);
	assert_eq!(
		timers.schedule(&mut queue, spec(4, 200, None)),
		Err(AdmissionError::QueueFull)
	);
	let expiration = timers.pop_due(&mut queue, 100, |_| 42).unwrap();
	let (tick, result) = (expiration.tick, expiration.admission);
	assert_eq!(tick.id, timer);
	assert_eq!(result, Ok(Admission::Queued));
	assert_eq!(queue.pending(), 3);
	assert_eq!(queue.reserved(), 0);
}

#[test]
fn canceled_one_shots_release_reservations_and_periodic_ticks_report_overflow() {
	let mut timers = TimerQueue::new(2).unwrap();
	let mut queue = Scheduler::new(1, 0).unwrap();
	let one = timers.schedule(&mut queue, spec(1, 100, None)).unwrap();
	timers
		.schedule(&mut queue, spec(2, 50, NonZeroU64::new(50)))
		.unwrap();
	assert_eq!(
		timers.pop_due(&mut queue, 50, |_| 42).unwrap().admission,
		Err(Rejected {
			reason: AdmissionError::QueueFull,
			payload: 42,
		})
	);
	assert!(timers.cancel(&mut queue, one));
	assert_eq!(queue.available(), 1);
	assert_eq!(
		timers.pop_due(&mut queue, 100, |_| 43).unwrap().admission,
		Ok(Admission::Queued)
	);
}

#[test]
fn overdue_periodic_timer_admits_only_available_slots_and_reports_remaining_ticks_once() {
	let mut timers = TimerQueue::new(1).unwrap();
	let mut queue = Scheduler::new(3, 0).unwrap();
	timers
		.schedule(&mut queue, spec(1, 10, NonZeroU64::new(10)))
		.unwrap();
	let mut results = Vec::new();
	timers.service_due(
		&mut queue,
		60_000,
		|tick| tick.deadline,
		|expiration| results.push(expiration),
	);
	assert_eq!(results.len(), 4);
	assert_eq!(
		results[..3]
			.iter()
			.map(|expiration| expiration.tick.deadline)
			.collect::<Vec<_>>(),
		vec![10, 20, 30]
	);
	assert!(
		results[..3]
			.iter()
			.all(|expiration| expiration.admission == Ok(Admission::Queued)
				&& expiration.missed == 0)
	);
	assert_eq!(
		results[3].admission,
		Err(Rejected {
			reason: AdmissionError::QueueFull,
			payload: 40
		})
	);
	assert_eq!(results[3].missed, 5_997);
	assert_eq!(timers.next_deadline(), Some(60_010));
	assert_eq!(queue.pending(), 3);
}

#[test]
fn overdue_coalescing_periodic_timer_retains_latest_tick_without_overflow() {
	use hotpotato_vm::scheduler::Delivery;
	let mut timers = TimerQueue::new(1).unwrap();
	let mut queue = Scheduler::new(1, 0).unwrap();
	let mut periodic = spec(1, 10, NonZeroU64::new(10));
	periodic.coalescing = true;
	timers.schedule(&mut queue, periodic).unwrap();
	assert_eq!(
		timers
			.pop_due(&mut queue, 10, |tick| tick.deadline)
			.unwrap()
			.admission,
		Ok(Admission::Queued)
	);
	let expiration = timers
		.pop_due(&mut queue, 60_005, |tick| tick.deadline)
		.unwrap();
	assert_eq!(expiration.tick.deadline, 60_000);
	assert_eq!(expiration.admission, Ok(Admission::Coalesced));
	assert_eq!(expiration.missed, 0);
	assert_eq!(timers.next_deadline(), Some(60_010));
	assert_eq!(
		queue.dispatch_next(|_, _, delivery| match delivery {
			Delivery::Read(payload) => *payload,
			_ => unreachable!(),
		}),
		Some(60_000)
	);
}

#[test]
fn overdue_timer_with_no_subscribers_advances_without_repeated_work() {
	let mut timers = TimerQueue::new(1).unwrap();
	let mut queue = Scheduler::new(0, 0).unwrap();
	let mut periodic = spec(1, 10, NonZeroU64::new(10));
	periodic.handlers.clear();
	timers.schedule(&mut queue, periodic).unwrap();
	let expiration = timers.pop_due(&mut queue, 60_000, |_| ()).unwrap();
	assert_eq!(expiration.admission, Ok(Admission::NoSubscribers));
	assert_eq!(expiration.missed, 0);
	assert!(timers.pop_due(&mut queue, 60_000, |_| ()).is_none());
}
