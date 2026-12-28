use alloc::vec::Vec;

use super::{
	Admission, AdmissionError, EventKey, EventResourceError, Handler, Rejected, Scheduler,
	event_resource::EventResource,
};

/// Persistent event sources owned by live component instances.
/// The application controls the separate source and subscription budgets.
pub struct EventRegistry {
	resources: Vec<EventResource>,
	source_capacity: usize,
	subscription_capacity: usize,
	generation: u32,
	next_id: u32,
}

impl EventRegistry {
	pub fn new(source_capacity: usize, subscription_capacity: usize) -> Self {
		Self {
			resources: Vec::new(),
			source_capacity,
			subscription_capacity,
			generation: super::generation::next_generation(),
			next_id: 0,
		}
	}

	pub fn create(
		&mut self,
		owner: u64,
		handlers: Vec<Handler>,
		coalescing: bool,
	) -> Result<u64, EventResourceError> {
		if self.resources.len() >= self.source_capacity {
			return Err(EventResourceError::SourceLimit);
		}

		Scheduler::<()>::validate_handlers(&handlers)
			.map_err(|_| EventResourceError::MultipleConsumers)?;
		let occupied: usize = self
			.resources
			.iter()
			.map(|event| event.handlers.len())
			.sum();
		if handlers.len() > self.subscription_capacity - occupied {
			return Err(EventResourceError::SubscriptionLimit);
		}

		let id = self
			.next_id
			.checked_add(1)
			.ok_or(EventResourceError::SourceLimit)?;
		self.resources
			.try_reserve(1)
			.map_err(|_| EventResourceError::OutOfMemory)?;
		let handle = (u64::from(self.generation) << 32) | u64::from(id);
		self.next_id = id;
		self.resources.push(EventResource {
			source: EventKey {
				component: owner,
				event: handle,
			},
			handlers,
			coalescing,
		});

		Ok(handle)
	}

	pub fn emit<T, J>(
		&self,
		scheduler: &mut Scheduler<T, J>,
		owner: u64,
		handle: u64,
		payload: T,
	) -> Result<Admission, Rejected<T>> {
		let source = EventKey {
			component: owner,
			event: handle,
		};
		let Some(event) = self.resources.iter().find(|event| event.source == source) else {
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload,
			});
		};

		scheduler.emit(source, payload, event.handlers.as_slice(), event.coalescing)
	}

	pub fn invalidate_component(&mut self, component: u64) {
		self.resources.retain_mut(|event| {
			if event.source.component == component {
				return false;
			}

			event
				.handlers
				.retain(|handler| handler.component != component);
			true
		});
	}

	pub fn remap_handlers(&mut self, mut map: impl FnMut(Handler) -> Option<usize>) {
		for event in &mut self.resources {
			super::remap_handlers::remap(&mut event.handlers, &mut map);
		}
	}

	pub fn clear(&mut self) {
		self.resources.clear();
	}
}
