use crate::scheduler::JobId;
use std::{
	io,
	sync::mpsc::{Receiver, SyncSender, TryRecvError, TrySendError, sync_channel},
	thread,
};

/// The resident runtime owns this worker, independently of application replacement.
/// Both channels are bounded and the dispatcher never waits for the worker.
pub struct NativeWorker<J, R> {
	requests: SyncSender<(JobId, J)>,
	completions: Receiver<(JobId, R)>,
	running: Option<JobId>,
}

impl<J: Send + 'static, R: Send + 'static> NativeWorker<J, R> {
	pub fn spawn(execute: impl FnMut(J) -> R + Send + 'static) -> io::Result<Self> {
		Self::spawn_with_builder(thread::Builder::new(), execute)
	}

	pub fn spawn_with_stack_size(
		stack_size: usize,
		execute: impl FnMut(J) -> R + Send + 'static,
	) -> io::Result<Self> {
		Self::spawn_with_builder(thread::Builder::new().stack_size(stack_size), execute)
	}

	fn spawn_with_builder(
		builder: thread::Builder,
		mut execute: impl FnMut(J) -> R + Send + 'static,
	) -> io::Result<Self> {
		let (requests, incoming) = sync_channel::<(JobId, J)>(1);
		let (outgoing, completions) = sync_channel(1);
		builder.name("hotpotato-native".into()).spawn(move || {
			while let Ok((id, task)) = incoming.recv() {
				let result = execute(task);
				if outgoing.send((id, result)).is_err() {
					break;
				}
			}
		})?;
		Ok(Self {
			requests,
			completions,
			running: None,
		})
	}

	pub fn running(&self) -> bool {
		self.running.is_some()
	}

	/// Transfer the task without blocking. A rejected submission gives it back.
	pub fn submit(&mut self, id: JobId, task: J) -> Result<(), (JobId, J)> {
		if self.running.is_some() {
			return Err((id, task));
		}
		self.requests
			.try_send((id, task))
			.map_err(|error| match error {
				TrySendError::Full(task) | TrySendError::Disconnected(task) => task,
			})?;
		self.running = Some(id);
		Ok(())
	}

	/// A disconnected worker is reported against the job it was executing.
	pub fn poll(&mut self) -> Option<(JobId, Result<R, &'static str>)> {
		let id = self.running?;
		match self.completions.try_recv() {
			Ok((completed, result)) => {
				self.running = None;
				if completed == id {
					Some((id, Ok(result)))
				} else {
					Some((id, Err("native job completion identity mismatch")))
				}
			},
			Err(TryRecvError::Empty) => None,
			Err(TryRecvError::Disconnected) => {
				self.running = None;
				Some((id, Err("native worker stopped")))
			},
		}
	}
}
