use hotpotato_vm::{
	application::{NativeJob, NativeJobResult},
	deployment::Deployment,
	worker::NativeWorker,
};

const COMPLETION_POLL_MS: u64 = 10;
const WORKER_STACK_BYTES: usize = 8192;

type Worker = NativeWorker<NativeJob, Result<NativeJobResult, &'static str>>;

/// The worker belongs to the resident firmware, not the uploaded application.
#[derive(Default)]
pub struct ResidentWorker {
	worker: Option<Worker>,
}

impl ResidentWorker {
	pub fn deadline(&self, now: u64) -> Option<u64> {
		self.worker
			.as_ref()
			.is_some_and(Worker::running)
			.then(|| now.saturating_add(COMPLETION_POLL_MS))
	}

	pub fn next_job_wake(&self, deployment: &Deployment, now: u64) -> Option<u64> {
		if self.worker.as_ref().is_some_and(Worker::running) {
			return None;
		}

		deployment.next_job_wake(now, crate::clock::utc_milliseconds())
	}

	pub fn poll(&mut self, deployment: &mut Deployment, now: u64) {
		let completion = self.worker.as_mut().and_then(Worker::poll);
		if let Some((id, result)) = completion {
			if result.is_err() {
				self.worker = None;
			}
			deployment.complete_native_job(id, result.and_then(|outcome| outcome), now);
		}
	}

	pub fn start(&mut self, deployment: &mut Deployment, now: u64) {
		if self.worker.as_ref().is_some_and(Worker::running) {
			return;
		}
		let Some((id, task)) = deployment.take_native_job_at(crate::clock::utc_milliseconds())
		else {
			return;
		};
		if self.worker.is_none() {
			match Worker::spawn_with_stack_size(WORKER_STACK_BYTES, NativeJob::execute) {
				Ok(worker) => self.worker = Some(worker),
				Err(_) => {
					deployment.complete_native_job(id, Err("could not start native worker"), now);
					return;
				},
			}
		}
		if self
			.worker
			.as_mut()
			.expect("worker started")
			.submit(id, task)
			.is_err()
		{
			self.worker = None;
			deployment.complete_native_job(id, Err("native worker unavailable"), now);
		}
	}
}
