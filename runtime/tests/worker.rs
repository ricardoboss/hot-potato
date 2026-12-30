#![cfg(feature = "native-worker")]

use hotpotato_vm::{scheduler::Scheduler, worker::NativeWorker};
use std::{
	sync::mpsc,
	thread,
	time::{Duration, Instant},
};

#[test]
fn actual_worker_can_block_without_blocking_the_dispatcher() {
	let (release, wait) = mpsc::channel();
	let (started, notice) = mpsc::channel();
	let mut worker = NativeWorker::spawn_with_stack_size(64 * 1024, move |mut input: Vec<u8>| {
		started.send(()).unwrap();
		wait.recv().unwrap();
		input.push(42);
		input
	})
	.unwrap();
	let mut scheduler = Scheduler::<Vec<u8>, Vec<u8>>::with_job_payloads(2, 2).unwrap();
	let id = scheduler.submit_job(1, 0, vec![1], vec![]).unwrap();
	let (selected, input) = scheduler.take_next_job().unwrap();
	assert_eq!(selected, id);
	worker.submit(selected, input).unwrap();
	notice.recv_timeout(Duration::from_secs(2)).unwrap();
	let next = scheduler.submit_job(2, 0, vec![2], vec![]).unwrap();
	assert!(worker.running());
	assert_eq!(worker.poll(), None);
	assert_eq!(scheduler.take_next_job(), None);
	assert_eq!(worker.submit(next, vec![3]), Err((next, vec![3])));
	assert!(scheduler.cancel_job(id));
	release.send(()).unwrap();
	let deadline = Instant::now() + Duration::from_secs(2);
	let completion = loop {
		if let Some(result) = worker.poll() {
			break result;
		}
		assert!(Instant::now() < deadline);
		thread::yield_now();
	};
	assert_eq!(completion, (id, Ok(vec![1, 42])));
	assert!(scheduler.complete_job(id, completion.1.unwrap()).is_err());
	assert!(!worker.running());
	assert_eq!(scheduler.take_next_job(), Some((next, vec![2])));
}

#[test]
fn disconnected_worker_reports_the_active_job_without_fabricating_a_result() {
	let mut worker = NativeWorker::spawn(|_: u32| -> u32 { panic!("test worker panic") }).unwrap();
	let mut scheduler = Scheduler::<u32, u32>::with_job_payloads(1, 1).unwrap();
	let id = scheduler.submit_job(1, 0, 10, vec![]).unwrap();
	let (active, input) = scheduler.take_next_job().unwrap();
	worker.submit(active, input).unwrap();
	let deadline = Instant::now() + Duration::from_secs(2);
	let completion = loop {
		if let Some(result) = worker.poll() {
			break result;
		}
		assert!(Instant::now() < deadline);
		thread::yield_now();
	};
	assert_eq!(completion, (id, Err("native worker stopped")));
	assert!(!worker.running());
	assert_eq!(worker.submit(id, 20), Err((id, 20)));
}
