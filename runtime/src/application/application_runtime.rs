use alloc::collections::TryReserveError;

use crate::{
	ExecutionError, ExecutionLimits,
	memory::ObjectStore,
	scheduler::{
		Admission, Delivery, EventRegistry, Handler, JobId, Rejected, Scheduler, TimerExpiration,
		TimerQueue, TimerTick,
	},
};

use super::{ApplicationLimits, ApplicationState, InlineEventLayout, RebuildRequests};

pub type InlineEventRegistry = EventRegistry<InlineEventLayout>;
pub(crate) type ApplicationServices<'a, T, J> = (
	&'a mut TimerQueue,
	&'a mut Scheduler<T, J>,
	&'a mut ObjectStore,
	&'a mut RebuildRequests,
	&'a mut InlineEventRegistry,
);

/// Owns application scheduling resources separately from the resident deployment runtime.
pub struct ApplicationRuntime<T, J = ()> {
	state: ApplicationState,
	execution: ExecutionLimits,
	scheduler: Scheduler<T, J>,
	timers: TimerQueue,
	events: InlineEventRegistry,
	objects: ObjectStore,
	rebuilds: RebuildRequests,
}

impl<T> ApplicationRuntime<T> {
	pub fn new(limits: ApplicationLimits) -> Result<Self, TryReserveError> {
		Self::with_job_payloads(limits)
	}

	pub fn start_next_job(&mut self) -> Option<JobId> {
		self.take_next_job().map(|(id, ())| id)
	}
}

impl<T, J> ApplicationRuntime<T, J> {
	pub fn with_job_payloads(limits: ApplicationLimits) -> Result<Self, TryReserveError> {
		Ok(Self {
			state: ApplicationState::Stopped,
			execution: limits.execution,
			scheduler: Scheduler::with_job_payloads(limits.event_handlers, limits.native_jobs)?,
			timers: TimerQueue::new(limits.timers)?,
			events: EventRegistry::new(limits.event_sources, limits.event_subscriptions),
			objects: ObjectStore::new(limits.objects, limits.object_bytes),
			rebuilds: RebuildRequests::new(limits.components)?,
		})
	}

	pub fn state(&self) -> ApplicationState {
		self.state
	}

	/// Called after an application has been validated and its root is ready to initialize.
	pub fn activate(&mut self) {
		self.clear_work();
		self.state = ApplicationState::Running;
	}

	pub fn stop(&mut self) {
		self.clear_work();
		self.state = ApplicationState::Stopped;
	}

	pub fn has_pending(&self) -> bool {
		self.state == ApplicationState::Running
			&& (self.scheduler.pending() != 0 || self.rebuilds.pending())
	}

	pub fn next_deadline(&self) -> Option<u64> {
		if self.state == ApplicationState::Running {
			self.timers.next_deadline()
		} else {
			None
		}
	}

	pub fn scheduler(&mut self) -> Option<&mut Scheduler<T, J>> {
		(self.state == ApplicationState::Running).then_some(&mut self.scheduler)
	}

	pub fn next_job_delay(&self, utc: Option<u64>) -> Option<u64> {
		if self.state == ApplicationState::Running {
			self.scheduler.next_job_delay(utc)
		} else {
			None
		}
	}

	pub fn has_running_job(&self) -> bool {
		self.scheduler.has_running_job()
	}

	pub fn take_next_job(&mut self) -> Option<(JobId, J)> {
		self.take_next_job_at(None)
	}

	pub fn take_next_job_at(&mut self, utc: Option<u64>) -> Option<(JobId, J)> {
		if self.state == ApplicationState::Running {
			self.scheduler.take_next_job_at(utc)
		} else {
			None
		}
	}

	/// A worker may finish after its component or application has stopped.
	/// Always release its reservation, returning ownership of discarded results.
	pub fn complete_job(&mut self, job: JobId, payload: T) -> Result<Admission, Rejected<T>> {
		self.scheduler.complete_job(job, payload)
	}

	pub fn timers(&mut self) -> Option<(&mut TimerQueue, &mut Scheduler<T, J>)> {
		(self.state == ApplicationState::Running).then_some((&mut self.timers, &mut self.scheduler))
	}

	pub fn events(&mut self) -> Option<(&mut InlineEventRegistry, &mut Scheduler<T, J>)> {
		(self.state == ApplicationState::Running).then_some((&mut self.events, &mut self.scheduler))
	}

	pub(crate) fn services(&mut self) -> Option<ApplicationServices<'_, T, J>> {
		(self.state == ApplicationState::Running).then_some((
			&mut self.timers,
			&mut self.scheduler,
			&mut self.objects,
			&mut self.rebuilds,
			&mut self.events,
		))
	}

	pub fn objects(&mut self) -> Option<&mut ObjectStore> {
		(self.state == ApplicationState::Running).then_some(&mut self.objects)
	}

	pub(crate) fn next_rebuild(&mut self) -> Option<u64> {
		self.rebuilds.next()
	}

	pub fn invalidate_component(&mut self, component: u64) {
		self.rebuilds.cancel(component);
		self.events.invalidate_component(component);
		self.objects.release_owner(component);
		self.timers
			.invalidate_component(&mut self.scheduler, component);
	}

	pub fn service_timers(
		&mut self,
		now: u64,
		payload: impl FnMut(TimerTick) -> T,
		report: impl FnMut(TimerExpiration<T>),
	) {
		if self.state == ApplicationState::Running {
			self.timers
				.service_due(&mut self.scheduler, now, payload, report);
		}
	}

	/// Called at the activation boundary, before initializing replacement components.
	pub fn remap_handlers(&mut self, map: impl FnMut(Handler) -> Option<usize>) {
		let map = core::cell::RefCell::new(map);
		self.remap_reload_handlers(
			|handler| (map.borrow_mut())(handler),
			|handler| (map.borrow_mut())(handler),
			|_| true,
		);
	}

	pub(crate) fn remap_reload_handlers(
		&mut self,
		pending: impl FnMut(Handler) -> Option<usize>,
		mut subscription: impl FnMut(Handler) -> Option<usize>,
		retain_job: impl FnMut(u64) -> bool,
	) {
		self.timers
			.remap_handlers(&mut self.scheduler, pending, &mut subscription, retain_job);
		self.events.remap_handlers(subscription);
	}

	pub fn dispatch_next<R>(
		&mut self,
		execute: impl FnOnce(
			&mut Scheduler<T, J>,
			&mut TimerQueue,
			&mut ObjectStore,
			&mut RebuildRequests,
			&mut InlineEventRegistry,
			Handler,
			Delivery<'_, T>,
			ExecutionLimits,
		) -> Result<R, ExecutionError>,
	) -> Result<Option<R>, ExecutionError> {
		self.dispatch_next_payload(
			|scheduler, timers, objects, rebuilds, events, handler, payload, limits| {
				execute(
					scheduler,
					timers,
					objects,
					rebuilds,
					events,
					handler,
					Delivery::from_payload(payload, handler.access),
					limits,
				)
			},
		)
	}

	pub(crate) fn dispatch_next_payload<R>(
		&mut self,
		execute: impl FnOnce(
			&mut Scheduler<T, J>,
			&mut TimerQueue,
			&mut ObjectStore,
			&mut RebuildRequests,
			&mut InlineEventRegistry,
			Handler,
			&mut Option<T>,
			ExecutionLimits,
		) -> Result<R, ExecutionError>,
	) -> Result<Option<R>, ExecutionError> {
		if self.state != ApplicationState::Running {
			return Ok(None);
		}

		let timers = &mut self.timers;
		let objects = &mut self.objects;
		let rebuilds = &mut self.rebuilds;
		let events = &mut self.events;
		let limits = self.execution;
		let result = self
			.scheduler
			.dispatch_next_payload(|scheduler, handler, delivery| {
				execute(
					scheduler, timers, objects, rebuilds, events, handler, delivery, limits,
				)
			});

		match result {
			Some(Err(error)) => {
				self.fault(error);

				Err(error)
			},
			Some(Ok(output)) => Ok(Some(output)),
			None => Ok(None),
		}
	}

	pub(super) fn fault(&mut self, error: ExecutionError) {
		self.clear_work();
		self.state = ApplicationState::Faulted(error);
	}

	fn clear_work(&mut self) {
		self.scheduler.clear();
		self.timers.clear();
		self.events.clear();
		self.objects.clear();
		self.rebuilds.clear();
	}
}
