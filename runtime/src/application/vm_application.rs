use crate::{ExecutionError, ExecutionLimits, Program, execute_component};
use alloc::{string::String, vec::Vec};

use super::{
	ApplicationLimits, ApplicationRuntime, ComponentInstance, ComponentTree,
	prepared_root::PreparedRoot, root_lifecycle::RootLifecycle,
};

pub struct VmApplication {
	tree: ComponentTree<String, (), (), Vec<u64>>,
	runtime: ApplicationRuntime<u64>,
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
		let candidate = PreparedRoot::evaluate(program, self.limits)?;
		let mut lifecycle = RootLifecycle(Some(candidate.state));
		self.tree
			.reconcile(candidate.description, &mut lifecycle, &mut self.runtime)
			.map_err(|_| String::from("root component activation failed"))?;
		self.release = program.is_release_application();
		self.fault = None;
		Ok(())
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
