use crate::scheduler::{AdmissionError, Delivery, TimerExpiration, TimerId, TimerSpec, TimerTick};
use crate::{
	ExecutionError, ExecutionLimits, NativeContext, Program, ScalarType,
	vm::execute_component_words_with_context,
};
use alloc::{string::String, vec::Vec};

use super::{
	ApplicationLimits, ApplicationRuntime, ComponentError, ComponentInstance, ComponentTree,
	prepared_root::PreparedRoot, vm_lifecycle::VmLifecycle,
};

pub struct VmApplication {
	tree: ComponentTree<String, (), (), Vec<u8>>,
	runtime: ApplicationRuntime<TimerTick>,
	limits: ExecutionLimits,
	release: bool,
	fault: Option<ExecutionError>,
	lifecycle_fault: Option<String>,
	initialization_failed: bool,
	diagnostics: Vec<String>,
}

impl VmApplication {
	pub fn new(limits: ApplicationLimits) -> Result<Self, &'static str> {
		Ok(Self {
			tree: ComponentTree::new(limits.components, limits.component_depth),
			runtime: ApplicationRuntime::new(limits).map_err(|_| "out of memory")?,
			limits: limits.execution,
			release: false,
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
	}

	pub(crate) fn replace_at(
		&mut self,
		program: &Program<'_>,
		previous: Option<&Program<'_>>,
		now: u64,
		restart: bool,
	) -> Result<(), String> {
		self.initialization_failed = false;
		let candidate = PreparedRoot::evaluate(program, self.limits)?;
		if restart || program.is_release_application() || self.release {
			self.tree.stop(
				&mut VmLifecycle::new(program, self.limits, now),
				&mut self.runtime,
			);
		} else if let Some(previous) = previous {
			self.runtime.remap_handlers(|handler| {
				program.remap_component_method(previous, handler.function)
			});
		}
		let mut lifecycle = VmLifecycle::new(program, self.limits, now);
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

	pub fn service(
		&mut self,
		program: &Program<'_>,
		now: u64,
		report: impl FnMut(TimerExpiration<TimerTick>),
	) -> Result<bool, ExecutionError> {
		if let Some(owner) = self.runtime.next_rebuild() {
			let mut lifecycle = VmLifecycle::new(program, self.limits, now);
			let result = self.tree.rebuild(owner, &mut lifecycle, &mut self.runtime);
			self.diagnostics.extend(lifecycle.diagnostics);
			match result {
				Ok(rebuilt) => return Ok(rebuilt),
				Err(error) => {
					self.lifecycle_fault = Some(match error {
						ComponentError::Initialization(_, error) => error,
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
		self.runtime.service_timers(now, |tick| tick, report);
		let result = self.tree.dispatch_next(
			&mut self.runtime,
			&mut VmLifecycle::new(program, self.limits, now),
			|state, scheduler, timers, objects, rebuilds, handler, delivery, limits| {
				let tick = match delivery {
					Delivery::Read(tick) => *tick,
					Delivery::Mutable(tick) => *tick,
					Delivery::Move(tick) => tick,
				};
				let component = program
					.function(handler.function)
					.and_then(|function| function.component())
					.ok_or(ExecutionError {
						function_index: handler.function,
						offset: 0,
						message: "invalid timer handler",
					})?;
				let context = NativeContext::new(
					handler.component,
					now,
					timers,
					scheduler,
					objects,
					rebuilds,
				)
				.for_tick(tick);
				execute_component_words_with_context(
					program,
					component,
					handler.function,
					state,
					&[tick.deadline],
					limits,
					Some(context),
				)?;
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

	pub fn root(&self) -> Option<&ComponentInstance<String, (), (), Vec<u8>>> {
		self.tree.root()
	}

	pub fn invoke_component(
		&mut self,
		program: &Program<'_>,
		function: usize,
		arguments: &[u64],
	) -> Result<Option<u64>, ExecutionError> {
		self.invoke_component_at(program, function, arguments, 0)
	}

	pub(crate) fn invoke_component_at(
		&mut self,
		program: &Program<'_>,
		function: usize,
		arguments: &[u64],
		now: u64,
	) -> Result<Option<u64>, ExecutionError> {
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
		let state = self
			.tree
			.state_mut(id)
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
		if signature.return_layout().len() > 1 {
			return Err(error("multi-word result requires word execution"));
		}
		let (timers, scheduler, objects, rebuilds) = self
			.runtime
			.services()
			.ok_or_else(|| error("application is stopped"))?;
		let context = NativeContext::new(id, now, timers, scheduler, objects, rebuilds);
		let result = execute_component_words_with_context(
			program,
			component,
			function,
			state,
			arguments,
			self.limits,
			Some(context),
		)
		.map(|mut words| words.pop());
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
