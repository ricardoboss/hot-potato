use super::{
	ApplicationRuntime, ComponentDescription, ComponentLifecycle, InlineEventLayout, NativeJob,
	RuntimeEvent, initialization_failure::InitializationFailure, prepared_root::PreparedRoot,
};
use crate::{
	ExecutionLimits, NativeContext, Program, ScalarType,
	vm::{execute_component_descriptions, execute_component_words_with_context},
};
use alloc::{format, string::String, vec::Vec};

pub(super) struct VmLifecycle<'a, 'image> {
	program: &'a Program<'image>,
	pub(super) previous: Option<&'a Program<'image>>,
	limits: ExecutionLimits,
	now: u64,
	pub(super) prepared_root: Option<(usize, Vec<u8>)>,
	pub(super) diagnostics: Vec<String>,
}

impl<'a, 'image> VmLifecycle<'a, 'image> {
	pub(super) fn new(program: &'a Program<'image>, limits: ExecutionLimits, now: u64) -> Self {
		Self {
			program,
			previous: None,
			limits,
			now,
			prepared_root: None,
			diagnostics: Vec::new(),
		}
	}

	fn index(
		&self,
		description: &ComponentDescription<String, Vec<u8>, Vec<u8>>,
	) -> Result<usize, &'static str> {
		let index = self
			.program
			.component_index(&description.component_type)
			.ok_or("component type not found")?;
		if self
			.program
			.component(index)
			.is_none_or(|layout| layout.code_identity() != &description.code_identity)
		{
			return Err("component code identity mismatch");
		}

		Ok(index)
	}
}

impl ComponentLifecycle<String, Vec<u8>, Vec<u8>, Vec<u8>, RuntimeEvent, NativeJob>
	for VmLifecycle<'_, '_>
{
	type InitializationError = InitializationFailure;
	type Fault = String;

	fn preserves_instance(
		&self,
		old: &ComponentDescription<String, Vec<u8>, Vec<u8>>,
		new: &ComponentDescription<String, Vec<u8>, Vec<u8>>,
	) -> bool {
		old.preserves_instance(new)
			|| (old.same_identity(new)
				&& (old.configuration == new.configuration
					|| self.program.supports_configuration_updates())
				&& (old.code_identity == new.code_identity
					|| self.previous.is_some_and(|previous| {
						let old_type = previous
							.component_index(&old.component_type)
							.and_then(|index| previous.component(index));
						let new_type = self
							.program
							.component_index(&new.component_type)
							.and_then(|index| self.program.component(index));
						old_type.zip(new_type).is_some_and(|(old_type, new_type)| {
							old_type.code_identity() == &old.code_identity
								&& new_type.compatible_layout(&old_type)
						})
					})))
	}

	fn configuration_changed(
		&mut self,
		owner: u64,
		state: &mut Vec<u8>,
		previous: &mut Vec<u8>,
		description: &ComponentDescription<String, Vec<u8>, Vec<u8>>,
		runtime: &mut ApplicationRuntime<RuntimeEvent, NativeJob>,
	) -> Result<(), String> {
		let component = self.index(description)?;
		if previous.len() != description.configuration.len() {
			return Err("incompatible configuration layout".into());
		}
		if let Some(index) = self.program.functions().position(|function| {
			function.is_configuration_changed() && function.component() == Some(component)
		}) {
			let (timers, scheduler, objects, rebuilds, events) =
				runtime.services().ok_or("application is stopped")?;
			let argument = crate::vm::snapshot_description(objects, component, previous)?;
			let context = NativeContext::new(
				owner, self.now, timers, scheduler, objects, rebuilds, events,
			)
			.for_description(&description.configuration);
			let result = execute_component_words_with_context(
				self.program,
				component,
				index,
				state,
				&[argument],
				self.limits,
				Some(context),
			);
			if let Some(objects) = runtime.objects() {
				objects.release_owner(crate::memory::TEMP_OWNER);
			}
			result.map_err(|error| crate::named_invocation::format_fault(self.program, error))?;
		}
		// Reuse the already charged live configuration allocation.
		previous.copy_from_slice(&description.configuration);
		Ok(())
	}

	fn configure_connections(
		&mut self,
		owner: u64,
		description: &mut ComponentDescription<String, Vec<u8>, Vec<u8>>,
		runtime: &mut ApplicationRuntime<RuntimeEvent, NativeJob>,
	) -> Result<(), InitializationFailure> {
		let component = self.index(description)?;
		let connections = core::mem::take(&mut description.connections);
		let (events, scheduler) = runtime.events().ok_or("application is stopped")?;
		// Remove disconnected outputs before admitting new subscriptions.
		for event in 0.. {
			if self.program.event_layout(component, event).is_none() {
				break;
			}
			let event = event as u16;
			if !connections
				.iter()
				.any(|connection| connection.event == event)
				&& let Some(handle) = events.find(owner, |layout| layout.declaration == Some(event))
			{
				events.remove(scheduler, owner, handle);
			}
		}

		// Release subscriptions before growing other outputs so the final routing
		// can fit even when the previous routing used the entire budget.
		for grow in [false, true] {
			for event in 0.. {
				let Some((coalescing, payload)) = self.program.event_layout(component, event)
				else {
					break;
				};
				let event = event as u16;
				let count = connections
					.iter()
					.filter(|connection| connection.event == event)
					.count();
				if count == 0 {
					continue;
				}

				let handle = events.find(owner, |layout| layout.declaration == Some(event));
				let previous = handle.map_or(0, |handle| events.handler_count(owner, handle));
				if (count > previous) != grow {
					continue;
				}

				let mut handlers = Vec::new();
				handlers
					.try_reserve_exact(count)
					.map_err(|_| "out of memory")?;
				handlers.extend(
					connections
						.iter()
						.filter(|connection| connection.event == event)
						.map(|connection| connection.handler),
				);
				if let Some(handle) = handle {
					events
						.rebind(scheduler, owner, handle, handlers)
						.map_err(|error| error.message())?;
				} else {
					let mut words = Vec::new();
					words
						.try_reserve_exact(payload.len())
						.map_err(|_| "out of memory")?;
					for &ty in payload {
						words.push(ScalarType::try_from(ty)?);
					}

					events
						.register(
							owner,
							handlers,
							coalescing,
							InlineEventLayout {
								declaration: Some(event),
								words,
							},
						)
						.map_err(|error| error.message())?;
				}
			}
		}

		Ok(())
	}

	fn initialize(
		&mut self,
		owner: u64,
		description: &ComponentDescription<String, Vec<u8>, Vec<u8>>,
		runtime: &mut ApplicationRuntime<RuntimeEvent, NativeJob>,
	) -> Result<Vec<u8>, InitializationFailure> {
		let component = self.index(description)?;
		runtime
			.objects()
			.ok_or("application is stopped")?
			.reserve_external(
				owner,
				description.configuration.capacity()
					+ description.key.as_ref().map_or(0, Vec::capacity),
			)
			.map_err(crate::memory::ObjectStoreError::message)?;
		let mut state = if self
			.prepared_root
			.as_ref()
			.is_some_and(|(index, _)| *index == component)
		{
			self.prepared_root.take().expect("prepared state").1
		} else {
			self.program
				.component(component)
				.ok_or("invalid component type")?
				.allocate_state()?
		};
		if let Some((index, function)) =
			self.program.functions().enumerate().find(|(_, function)| {
				function.is_initializer() && function.component() == Some(component)
			}) {
			let (timers, scheduler, objects, rebuilds, events) =
				runtime.services().ok_or("application is stopped")?;
			let context = NativeContext::new(
				owner, self.now, timers, scheduler, objects, rebuilds, events,
			)
			.for_description(&description.configuration);
			let words = execute_component_words_with_context(
				self.program,
				component,
				index,
				&mut state,
				&[],
				self.limits,
				Some(context),
			)
			.map_err(|error| crate::named_invocation::format_fault(self.program, error))?;
			if let Some((tag, error)) = function.initialization_failure(&words)? {
				return Err(InitializationFailure::Application {
					tag,
					diagnostic: format!("{}: {error}", function.name()),
				});
			}
		}

		Ok(state)
	}

	fn describe_children(
		&mut self,
		owner: u64,
		state: &mut Vec<u8>,
		description: &ComponentDescription<String, Vec<u8>, Vec<u8>>,
		runtime: &mut ApplicationRuntime<RuntimeEvent, NativeJob>,
	) -> Result<Vec<ComponentDescription<String, Vec<u8>, Vec<u8>>>, String> {
		let component = self.index(description)?;
		let Some(index) = self.program.functions().position(|function| {
			function.is_child_description() && function.component() == Some(component)
		}) else {
			return Ok(Vec::new());
		};

		let (timers, scheduler, objects, rebuilds, events) =
			runtime.services().ok_or("application is stopped")?;
		let context = NativeContext::new(
			owner, self.now, timers, scheduler, objects, rebuilds, events,
		)
		.for_description(&description.configuration);
		let children = execute_component_descriptions(
			self.program,
			component,
			index,
			state,
			self.limits,
			context,
		)
		.map_err(|error| crate::named_invocation::format_fault(self.program, error))?;
		let mut descriptions = Vec::new();
		descriptions
			.try_reserve_exact(children.len())
			.map_err(|_| "out of memory")?;
		for child in children {
			descriptions.push(PreparedRoot::describe(self.program, child)?);
		}

		Ok(descriptions)
	}

	fn remove(&mut self, _: u64, _: Option<Vec<u8>>) {}

	fn child_failed(
		&mut self,
		parent: u64,
		parent_state: &mut Vec<u8>,
		parent_description: &ComponentDescription<String, Vec<u8>, Vec<u8>>,
		description: ComponentDescription<String, Vec<u8>, Vec<u8>>,
		error: InitializationFailure,
		runtime: &mut ApplicationRuntime<RuntimeEvent, NativeJob>,
	) -> Result<(), String> {
		self.diagnostics.push(format!(
			"Child {} initialization failed: {error}",
			description.component_type
		));
		if let (InitializationFailure::Application { tag, .. }, Some(handler)) =
			(error, description.failure_handler)
		{
			let child = self.index(&description)?;
			let component = self.index(parent_description)?;
			if handler.component != parent
				|| !self
					.program
					.valid_initialization_callback(child, handler.function)
				|| self
					.program
					.function(handler.function)
					.and_then(|target| target.component())
					!= Some(component)
			{
				return Err("invalid initialization failure callback owner".into());
			}
			let (timers, scheduler, objects, rebuilds, events) =
				runtime.services().ok_or("application is stopped")?;
			let context = NativeContext::new(
				parent, self.now, timers, scheduler, objects, rebuilds, events,
			)
			.for_description(&parent_description.configuration);
			execute_component_words_with_context(
				self.program,
				component,
				handler.function,
				parent_state,
				&[u64::from(tag)],
				self.limits,
				Some(context),
			)
			.map_err(|error| crate::named_invocation::format_fault(self.program, error))?;
		}

		Ok(())
	}
}
