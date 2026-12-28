use std::num::NonZeroU64;

use hotpotato_vm::scheduler::{AdmissionError, TimerQueue};

#[test]
fn periodic_deadlines_do_not_drift_after_late_dispatch() {
	let mut timers = TimerQueue::new(2).unwrap();
	let periodic = timers.schedule(1, 100, NonZeroU64::new(100)).unwrap();
	assert!(timers.pop_due(99).is_none());

	for deadline in [100, 200, 300] {
		let tick = timers.pop_due(350).unwrap();
		assert_eq!((tick.id, tick.deadline), (periodic, deadline));
	}
	assert!(timers.pop_due(350).is_none());
	assert_eq!(timers.next_deadline(), Some(400));
}

#[test]
fn one_shot_can_rearm_for_a_delay_after_work() {
	let mut timers = TimerQueue::new(1).unwrap();
	let first = timers.schedule(1, 100, None).unwrap();
	assert_eq!(timers.pop_due(120).unwrap().id, first);
	assert!(timers.next_deadline().is_none());

	let after_job = timers.schedule(1, 250 + 100, None).unwrap();
	assert_ne!(first, after_job);
	assert!(timers.pop_due(349).is_none());
	assert_eq!(timers.pop_due(350).unwrap().id, after_job);
}

#[test]
fn capacity_deadline_order_and_component_cancellation() {
	let mut timers = TimerQueue::new(3).unwrap();
	let first = timers.schedule(1, 100, None).unwrap();
	let second = timers.schedule(2, 100, None).unwrap();
	let earlier = timers.schedule(2, 50, None).unwrap();
	assert_eq!(
		timers.schedule(3, 100, None),
		Err(AdmissionError::TimerQueueFull)
	);
	assert_eq!(timers.pop_due(100).unwrap().id, earlier);
	assert_eq!(timers.pop_due(100).unwrap().id, first);
	timers.invalidate_component(2);
	assert!(!timers.cancel(second));
	assert!(timers.next_deadline().is_none());
}
