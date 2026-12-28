use crate::scheduler::{AdmissionError, Delivery, TimerExpiration, TimerId, TimerSpec, TimerTick};
use crate::{ExecutionError, ExecutionLimits, Program, ScalarType, execute_component};
use alloc::{string::String, vec::Vec};

use super::{
	ApplicationLimits, ApplicationRuntime, ComponentInstance, ComponentTree,
	prepared_root::PreparedRoot, root_lifecycle::RootLifecycle,
};

pub struct VmApplication {
	tree: ComponentTree<String, (), (), Vec<u64>>,
	runtime: ApplicationRuntime<TimerTick>,
	limits: ExecutionLimits,
	release: bool,
	fault: Option<ExecutionError>,
}

impl VmApplication {
	pub fn new(limits: ApplicationLimits) -> Result<Self, &'static str> {
		Ok(Self {
			tree: ComponentTree::new(1, 1),
			runtime: ApplicationRuntime::new(limits).map_err(|_| "out of memory")?,
			limits: limits.execution,
			release: false,
			fault: None,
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
		let candidate = PreparedRoot::evaluate(program, self.limits)?;
		if let Some(previous) = previous {
			self.runtime.remap_handlers(|handler| {
				program.remap_component_method(previous, handler.function)
			});
		}
		let mut lifecycle = RootLifecycle(Some(candidate.state));
		self.tree
			.reconcile(candidate.description, &mut lifecycle, &mut self.runtime)
			.map_err(|_| String::from("root component activation failed"))?;
		self.release = program.is_release_application();
		self.fault = None;
		Ok(())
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
					|| !program
						.functions()
						.get(handler.function)
						.is_some_and(|function| {
							function.is_nonblocking()
								&& function.return_type() == ScalarType::Void
								&& function.parameter_count() == 1
								&& function.slot_type(0) == Some(ScalarType::TimerTick)
								&& function
									.component()
									.and_then(|index| program.components().get(index))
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
		self.runtime.service_timers(now, |tick| tick, report);
		let result = self.tree.dispatch_next(
			&mut self.runtime,
			&mut RootLifecycle(None),
			|state, _, _, handler, delivery, limits| {
				let tick = match delivery {
					Delivery::Read(tick) => *tick,
					Delivery::Mutable(tick) => *tick,
					Delivery::Move(tick) => tick,
				};
				let component = program
					.functions()
					.get(handler.function)
					.and_then(|function| function.component())
					.ok_or(ExecutionError {
						function_index: handler.function,
						offset: 0,
						message: "invalid timer handler",
					})?;
				execute_component(
					program,
					component,
					handler.function,
					state,
					&[tick.deadline],
					limits,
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

	pub fn is_release(&self) -> bool {
		self.release
	}

	pub fn take_fault(&mut self) -> Option<ExecutionError> {
		self.fault.take()
	}

	pub fn root(&self) -> Option<&ComponentInstance<String, (), (), Vec<u64>>> {
		self.tree.root()
	}

	pub fn invoke_component(
		&mut self,
		program: &Program<'_>,
		function: usize,
		arguments: &[u64],
	) -> Result<Option<u64>, ExecutionError> {
		let error = |message| ExecutionError {
			function_index: function,
			offset: 0,
			message,
		};
		let component = program
			.functions()
			.get(function)
			.and_then(|function| function.component())
			.ok_or_else(|| error("not a component method"))?;
		let layout = program
			.components()
			.get(component)
			.ok_or_else(|| error("invalid component type"))?;
		let root = self
			.tree
			.root()
			.filter(|root| {
				root.description.component_type == layout.name()
					&& &root.description.code_identity == layout.code_identity()
			})
			.ok_or_else(|| error("component is not active"))?;
		let id = root.id;
		let state = self
			.tree
			.state_mut(id)
			.ok_or_else(|| error("component is not active"))?;
		let signature = &program.functions()[function];
		if arguments.len() != signature.parameter_count()
			|| arguments.iter().enumerate().any(|(index, &bits)| {
				!signature
					.slot_type(index)
					.is_some_and(|ty| ty.valid_bits(bits))
			}) {
			return Err(error("invalid invocation arguments"));
		}
		let result = execute_component(program, component, function, state, arguments, self.limits);
		if let Err(error) = result {
			self.tree.stop(&mut RootLifecycle(None), &mut self.runtime);
			self.runtime.fault(error);
			self.fault = Some(error);
		}
		result
	}
}
