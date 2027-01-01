use crate::scheduler::{
	Admission, AdmissionError, EventResourceError, Handler, JobId, PayloadAccess, Rejected,
	TimerExpiration, TimerId, TimerSpec,
};
use crate::{
	ExecutionError, ExecutionLimits, NativeContext, Program, ScalarType,
	deployment::DeploymentError,
	memory::{BORROW_OWNER, TEMP_OWNER},
	vm::{execute_component_debug, execute_component_words_with_context, execute_debug},
};
use alloc::{string::String, vec::Vec};

use super::{
	ApplicationLimits, ApplicationRuntime, ComponentError, ComponentInstance, ComponentTree,
	InlineEventLayout, NativeJob, RuntimeEvent, prepared_root::PreparedRoot,
	vm_lifecycle::VmLifecycle,
};

pub type VmComponentInstance = ComponentInstance<String, Vec<u8>, Vec<u8>, Vec<u8>>;

pub struct VmApplication {
	tree: ComponentTree<String, Vec<u8>, Vec<u8>, Vec<u8>>,
	runtime: ApplicationRuntime<RuntimeEvent, NativeJob>,
	limits: ExecutionLimits,
	release: bool,
	running_owned_job: Option<JobId>,
	fault: Option<ExecutionError>,
	lifecycle_fault: Option<String>,
	initialization_failed: bool,
	diagnostics: Vec<String>,
}

impl VmApplication {
	pub fn new(limits: ApplicationLimits) -> Result<Self, &'static str> {
		Ok(Self {
			tree: ComponentTree::new(limits.components, limits.component_depth),
			runtime: ApplicationRuntime::with_job_payloads(limits).map_err(|_| "out of memory")?,
			limits: limits.execution,
			release: false,
			running_owned_job: None,
			fault: None,
			lifecycle_fault: None,
			initialization_failed: false,
			diagnostics: Vec::new(),
		})
	}

	pub fn activate(&mut self, program: &Program<'_>) -> Result<(), String> {
		self.replace(program, None)
	}

	pub fn replace(
		&mut self,
		program: &Program<'_>,
		previous: Option<&Program<'_>>,
	) -> Result<(), String> {
		self.replace_at(program, previous, 0, false)
			.map_err(|error| error.message().into())
	}

	pub(crate) fn replace_at(
		&mut self,
		program: &Program<'_>,
		previous: Option<&Program<'_>>,
		now: u64,
		restart: bool,
	) -> Result<(), DeploymentError> {
		self.initialization_failed = false;
		let candidate = PreparedRoot::evaluate(program, self.limits)?;
		if !restart
			&& !self.release
			&& !program.is_release_application()
			&& let Some(previous) = previous
			&& let Some(node) = self.tree.root()
			&& let Some(name) = Self::incompatible_layout(node, previous, program)
		{
			return Err(DeploymentError::RestartRequired(alloc::format!(
				"component '{name}' layout changed; hot restart required"
			)));
		}
		self.activate_prepared(program, previous, now, restart, candidate)
			.map_err(DeploymentError::from)
	}

	fn incompatible_layout<'a>(
		node: &'a VmComponentInstance,
		previous: &Program<'_>,
		program: &Program<'_>,
	) -> Option<&'a str> {
		let name = &node.description.component_type;
		let old = previous
			.component_index(name)
			.and_then(|index| previous.component(index));
		let new = program
			.component_index(name)
			.and_then(|index| program.component(index));
		if old.zip(new).is_some_and(|(old, new)| {
			old.layout_identity().is_some()
				&& new.layout_identity().is_some()
				&& !new.compatible_layout(&old)
		}) {
			return Some(name);
		}
		node.children()
			.iter()
			.find_map(|child| Self::incompatible_layout(child, previous, program))
	}

	pub(crate) fn activate_prepared(
		&mut self,
		program: &Program<'_>,
		previous: Option<&Program<'_>>,
		now: u64,
		restart: bool,
		candidate: PreparedRoot,
	) -> Result<(), String> {
		self.initialization_failed = false;
		if restart || program.is_release_application() || self.release {
			self.tree.stop(
				&mut VmLifecycle::new(program, self.limits, now),
				&mut self.runtime,
			);
		} else if let Some(previous) = previous {
			let tree = &self.tree;
			self.runtime.remap_reload_handlers(
				|handler| program.remap_component_method(previous, handler.function),
				|handler| {
					if handler.access == PayloadAccess::Read {
						program.rebind_subscription(previous, handler.function)
					} else {
						program.remap_component_method(previous, handler.function)
					}
				},
				|owner| {
					tree.unique_instance(|node| {
						node.id == owner
							&& program
								.component_index(&node.description.component_type)
								.and_then(|index| program.component(index))
								.is_some_and(|layout| {
									layout.code_identity() == &node.description.code_identity
								})
					})
					.ok()
					.flatten()
					.is_some()
				},
			);
		}
		let mut lifecycle = VmLifecycle::new(program, self.limits, now);
		lifecycle.previous = previous;
		lifecycle.prepared_root = Some((candidate.index, candidate.state));
		if let Err(error) =
			self.tree
				.reconcile(candidate.description, &mut lifecycle, &mut self.runtime)
		{
			self.initialization_failed = true;
			return Err(match error {
				ComponentError::Initialization(_, error) => {
					alloc::format!("root component initialization failed: {error}")
				},
				ComponentError::Fault(error) => error,
				ComponentError::LimitExceeded => String::from("component tree limit exceeded"),
				ComponentError::DuplicateKey => String::from("duplicate component key"),
				ComponentError::OutOfMemory => String::from("out of memory"),
			});
		}
		self.diagnostics = lifecycle.diagnostics;
		self.release = program.is_release_application();
		self.fault = None;
		self.lifecycle_fault = None;
		Ok(())
	}

	pub(crate) fn has_running_job(&self) -> bool {
		self.runtime.has_running_job()
	}

	pub(crate) fn has_running_owned_job(&self) -> bool {
		self.running_owned_job.is_some()
	}

	pub(crate) fn stop(&mut self, program: &Program<'_>, now: u64) {
		self.tree.stop(
			&mut VmLifecycle::new(program, self.limits, now),
			&mut self.runtime,
		);
	}

	pub(crate) fn initialization_failed(&self) -> bool {
		self.initialization_failed
	}

	pub fn has_pending(&self) -> bool {
		self.runtime.has_pending()
	}

	pub fn next_deadline(&self) -> Option<u64> {
		self.runtime.next_deadline()
	}

	pub fn schedule_timer(
		&mut self,
		program: &Program<'_>,
		spec: TimerSpec,
	) -> Result<TimerId, AdmissionError> {
		let root = self.tree.root().ok_or(AdmissionError::InvalidReservation)?;
		if spec.source.component != root.id
			|| spec.handlers.iter().any(|handler| {
				handler.component != root.id
					|| !program.function(handler.function).is_some_and(|function| {
						function.is_nonblocking()
							&& function.return_layout().is_empty()
							&& function.parameter_count() == 1
							&& function.slot_type(0) == Some(ScalarType::TimerTick)
							&& function
								.component()
								.and_then(|index| program.component(index))
								.is_some_and(|component| {
									component.name() == root.description.component_type
										&& component.code_identity()
											== &root.description.code_identity
								})
					})
			}) {
			return Err(AdmissionError::InvalidReservation);
		}
		let (timers, scheduler) = self
			.runtime
			.timers()
			.ok_or(AdmissionError::InvalidReservation)?;
		timers.schedule(scheduler, spec)
	}

	fn component_live(&self, id: u64) -> bool {
		self.tree
			.unique_instance(|node| node.id == id)
			.ok()
			.flatten()
			.is_some()
	}

	fn valid_inline_handler(
		&self,
		program: &Program<'_>,
		handler: Handler,
		layout: &[ScalarType],
	) -> bool {
		handler.access != PayloadAccess::Mutable
			&& program.function(handler.function).is_some_and(|function| {
				function.is_nonblocking()
					&& function.return_layout().is_empty()
					&& function.parameter_count() == layout.len()
					&& layout
						.iter()
						.enumerate()
						.all(|(index, &ty)| function.slot_type(index) == Some(ty))
					&& function
						.component()
						.and_then(|index| program.component(index))
						.is_some_and(|component| {
							self.tree
								.unique_instance(|node| {
									node.id == handler.component
										&& node.description.component_type == component.name()
										&& &node.description.code_identity
											== component.code_identity()
								})
								.ok()
								.flatten()
								.is_some()
						})
			})
	}

	/// Bind an inline event to verified nonblocking callbacks on live components.
	pub fn register_inline_event(
		&mut self,
		program: &Program<'_>,
		owner: u64,
		layout: Vec<ScalarType>,
		handlers: Vec<Handler>,
		coalescing: bool,
	) -> Result<u64, EventResourceError> {
		if !self.component_live(owner)
			|| layout.len() > self.limits.stack_values
			|| layout
				.iter()
				.any(|ty| !ty.is_integer() && *ty != ScalarType::Bool)
			|| !handlers
				.iter()
				.all(|handler| self.valid_inline_handler(program, *handler, &layout))
		{
			return Err(EventResourceError::InvalidBinding);
		}

		let (events, _) = self
			.runtime
			.events()
			.ok_or(EventResourceError::InvalidBinding)?;
		events.register(
			owner,
			handlers,
			coalescing,
			InlineEventLayout {
				declaration: None,
				words: layout,
			},
		)
	}

	pub fn emit_inline_event(
		&mut self,
		owner: u64,
		handle: u64,
		words: Vec<u64>,
	) -> Result<Admission, Rejected<RuntimeEvent>> {
		if let Some((events, scheduler)) = self.runtime.events()
			&& events.data(owner, handle).is_some_and(|layout| {
				layout.words.len() == words.len()
					&& layout
						.words
						.iter()
						.zip(&words)
						.all(|(&ty, &bits)| ty.valid_bits(bits))
			}) {
			return events.emit(scheduler, owner, handle, RuntimeEvent::Inline(words));
		}

		Err(Rejected {
			reason: AdmissionError::InvalidReservation,
			payload: RuntimeEvent::Inline(words),
		})
	}

	/// Admit a verified blocking native call with typed completion handlers.
	pub fn schedule_native_job(
		&mut self,
		program: &Program<'_>,
		owner: u64,
		rank: i32,
		task: NativeJob,
		handlers: Vec<Handler>,
	) -> Result<JobId, Rejected<NativeJob>> {
		let owner_live = self.component_live(owner);
		let handlers_valid = handlers
			.iter()
			.all(|handler| self.valid_inline_handler(program, *handler, task.return_layout()));
		if !owner_live || !handlers_valid || !task.fits(self.limits.stack_values) {
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload: task,
			});
		}
		let Some(scheduler) = self.runtime.scheduler() else {
			return Err(Rejected {
				reason: AdmissionError::InvalidReservation,
				payload: task,
			});
		};
		scheduler.submit_job(owner, rank, task, handlers)
	}

	pub fn next_job_delay(&self, utc: Option<u64>) -> Option<u64> {
		self.runtime.next_job_delay(utc)
	}

	pub fn take_native_job_at(&mut self, utc: Option<u64>) -> Option<(JobId, NativeJob)> {
		let (id, task) = self.runtime.take_next_job_at(utc)?;
		if task.uses_object_budget() {
			self.running_owned_job = Some(id);
		}

		Some((id, task))
	}

	pub fn take_native_job(&mut self) -> Option<(JobId, NativeJob)> {
		self.take_native_job_at(None)
	}

	pub fn complete_native_job(
		&mut self,
		program: &Program<'_>,
		id: JobId,
		result: Result<super::NativeJobResult, &'static str>,
		now: u64,
	) -> Result<Admission, Rejected<RuntimeEvent>> {
		let fault = result.as_ref().err().copied();
		let event = match result {
			Ok(super::NativeJobResult::Inline(words)) => RuntimeEvent::Inline(words),
			Ok(super::NativeJobResult::Owned(payload)) => RuntimeEvent::Owned(payload),
			Err(message) => RuntimeEvent::NativeJobFault(message),
		};
		let outcome = self.runtime.complete_job(id, event);
		if self.running_owned_job == Some(id) {
			self.running_owned_job = None;
		}

		if let (Ok(_), Some(message)) = (&outcome, fault) {
			self.tree.stop(
				&mut VmLifecycle::new(program, self.limits, now),
				&mut self.runtime,
			);
			self.lifecycle_fault = Some(alloc::format!("native job failed: {message}"));
		}
		outcome
	}

	pub fn service(
		&mut self,
		program: &Program<'_>,
		now: u64,
		report: impl FnMut(TimerExpiration<RuntimeEvent>),
	) -> Result<bool, ExecutionError> {
		if let Some(owner) = self.runtime.next_rebuild() {
			let mut lifecycle = VmLifecycle::new(program, self.limits, now);
			let result = self.tree.rebuild(owner, &mut lifecycle, &mut self.runtime);
			self.diagnostics.extend(lifecycle.diagnostics);
			match result {
				Ok(rebuilt) => return Ok(rebuilt),
				Err(error) => {
					self.lifecycle_fault = Some(match error {
						ComponentError::Initialization(_, error) => alloc::format!("{error}"),
						ComponentError::Fault(error) => error,
						ComponentError::LimitExceeded => {
							String::from("component tree limit exceeded")
						},
						ComponentError::DuplicateKey => String::from("duplicate component key"),
						ComponentError::OutOfMemory => String::from("out of memory"),
					});
					return Ok(false);
				},
			}
		}
		self.runtime
			.service_timers(now, RuntimeEvent::Timer, report);
		let result = self.tree.dispatch_next_payload(
			&mut self.runtime,
			&mut VmLifecycle::new(program, self.limits, now),
			|state,
			 configuration,
			 scheduler,
			 timers,
			 objects,
			 rebuilds,
			 events,
			 handler,
			 delivery,
			 limits| {
				let borrowed = handler.access != PayloadAccess::Move;
				let mut consumed;
				let payload = if borrowed {
					delivery.as_mut().expect("pending payload")
				} else {
					consumed = delivery.take();
					consumed.as_mut().expect("pending payload")
				};
				let error = |message| ExecutionError {
					function_index: handler.function,
					offset: 0,
					message,
				};
				if let RuntimeEvent::Owned(owned) = payload {
					let owner = if borrowed { BORROW_OWNER } else { TEMP_OWNER };
					owned
						.attach(objects, owner)
						.map_err(|failure| error(failure.message()))?;
				}

				let component = program
					.function(handler.function)
					.and_then(|function| function.component())
					.ok_or(ExecutionError {
						function_index: handler.function,
						offset: 0,
						message: "invalid event handler",
					})?;
				let context = NativeContext::new(
					handler.component,
					now,
					timers,
					scheduler,
					objects,
					rebuilds,
					events,
				)
				.for_description(configuration);
				let timer_arguments;
				let (context, arguments): (_, &[u64]) = match payload {
					RuntimeEvent::Timer(tick) => {
						timer_arguments = [tick.deadline];
						(context.for_tick(*tick), &timer_arguments)
					},
					RuntimeEvent::Inline(words) => (context, words),
					RuntimeEvent::Owned(owned) => {
						let context = if borrowed {
							context.for_borrowed_payload(owned, handler.access)
						} else {
							context
						};
						(context, owned.words())
					},
					RuntimeEvent::NativeJobFault(message) => {
						return Err(ExecutionError {
							function_index: handler.function,
							offset: 0,
							message,
						});
					},
				};
				let result = execute_component_words_with_context(
					program,
					component,
					handler.function,
					state,
					arguments,
					limits,
					Some(context),
				);
				result?;
				if borrowed && let RuntimeEvent::Owned(owned) = payload {
					owned
						.detach(objects, BORROW_OWNER)
						.map_err(|failure| error(failure.message()))?;
				}

				Ok(())
			},
		);
		match result {
			Ok(dispatched) => Ok(dispatched.is_some()),
			Err(error) => {
				self.fault = Some(error);
				Err(error)
			},
		}
	}

	pub(crate) fn take_lifecycle_fault(&mut self) -> Option<String> {
		self.lifecycle_fault.take()
	}

	pub(crate) fn take_diagnostic(&mut self) -> Option<String> {
		(!self.diagnostics.is_empty()).then(|| self.diagnostics.remove(0))
	}

	pub fn is_release(&self) -> bool {
		self.release
	}

	pub fn take_fault(&mut self) -> Option<ExecutionError> {
		self.fault.take()
	}

	pub fn root(&self) -> Option<&VmComponentInstance> {
		self.tree.root()
	}

	pub fn invoke_component(
		&mut self,
		program: &Program<'_>,
		function: usize,
		arguments: &[u64],
	) -> Result<Option<u64>, ExecutionError> {
		if program
			.function(function)
			.is_some_and(|signature| signature.return_layout().len() > 1)
		{
			return Err(ExecutionError {
				function_index: function,
				offset: 0,
				message: "multi-word result requires word execution",
			});
		}

		self.invoke_component_with(
			program,
			function,
			arguments,
			0,
			|program, component, function, state, arguments, limits, context| {
				execute_component_words_with_context(
					program, component, function, state, arguments, limits, context,
				)
				.map(|mut words| words.pop())
			},
		)
	}

	pub(crate) fn invoke_global(
		&mut self,
		program: &Program<'_>,
		function: usize,
		arguments: &[u64],
	) -> Result<Result<String, &'static str>, ExecutionError> {
		let store = self
			.runtime
			.objects()
			.ok_or(ExecutionError {
				function_index: function,
				offset: 0,
				message: "application is stopped",
			})?
			.temporary_store();
		execute_debug(program, function, arguments, self.limits, Some(store))
	}

	pub(crate) fn invoke_component_at(
		&mut self,
		program: &Program<'_>,
		function: usize,
		arguments: &[u64],
		now: u64,
	) -> Result<Result<String, &'static str>, ExecutionError> {
		self.invoke_component_with(program, function, arguments, now, execute_component_debug)
	}

	fn invoke_component_with<R>(
		&mut self,
		program: &Program<'_>,
		function: usize,
		arguments: &[u64],
		now: u64,
		execute: impl FnOnce(
			&Program<'_>,
			usize,
			usize,
			&mut [u8],
			&[u64],
			ExecutionLimits,
			Option<NativeContext<'_>>,
		) -> Result<R, ExecutionError>,
	) -> Result<R, ExecutionError> {
		let error = |message| ExecutionError {
			function_index: function,
			offset: 0,
			message,
		};
		let component = program
			.function(function)
			.and_then(|function| function.component())
			.ok_or_else(|| error("not a component method"))?;
		let layout = program
			.component(component)
			.ok_or_else(|| error("invalid component type"))?;
		let id = self
			.tree
			.unique_instance(|node| {
				node.description.component_type == layout.name()
					&& &node.description.code_identity == layout.code_identity()
			})
			.map_err(error)?
			.ok_or_else(|| error("component is not active"))?;
		let (state, configuration) = self
			.tree
			.state_and_configuration_mut(id)
			.ok_or_else(|| error("component is not active"))?;
		let signature = &program.function(function).expect("verified function index");
		if arguments.len() != signature.parameter_count()
			|| arguments.iter().enumerate().any(|(index, &bits)| {
				!signature
					.slot_type(index)
					.is_some_and(|ty| ty.valid_bits(bits))
			}) {
			return Err(error("invalid invocation arguments"));
		}
		let (timers, scheduler, objects, rebuilds, events) = self
			.runtime
			.services()
			.ok_or_else(|| error("application is stopped"))?;
		let context = NativeContext::new(id, now, timers, scheduler, objects, rebuilds, events)
			.for_description(configuration);
		let result = execute(
			program,
			component,
			function,
			state,
			arguments,
			self.limits,
			Some(context),
		);
		if let Err(error) = result {
			self.tree.stop(
				&mut VmLifecycle::new(program, self.limits, now),
				&mut self.runtime,
			);
			self.runtime.fault(error);
			self.fault = Some(error);
		}
		result
	}
}
