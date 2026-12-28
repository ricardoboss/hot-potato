use alloc::{format, string::String, vec::Vec};

use crate::application::{ApplicationLimits, VmApplication};
use crate::{ExecutionLimits, NativeBinding, Program, ScalarType, execute};

mod capabilities;
mod deployment_error;
mod frame_header;
mod patch;

pub use deployment_error::DeploymentError;

pub use frame_header::FrameHeader;

pub const MAX_PAYLOAD: usize = 32 * 1024;
pub const UPLOAD: u8 = 1;
pub const INVOKE: u8 = 2;
pub const PING: u8 = 3;
pub const PATCH: u8 = 4;
pub const SUCCESS: u8 = 128;
pub const BASE_MISMATCH: u8 = 129;
pub const APPLICATION_CHANGED: u8 = 130;
pub const RUNTIME_FAULT: u8 = 131;
pub const APPLICATION_CRASHED: u8 = 132;
pub const APPLICATION_OUTPUT: u8 = 133;
pub const RUNTIME_STARTED: u8 = 134;
pub const ERROR: u8 = 255;

#[derive(Default)]
pub struct Deployment {
	image: Vec<u8>,
	image_hash: [u8; 32],
	resolved: Vec<(usize, &'static NativeBinding)>,
	application: Option<VmApplication>,
	application_fault: Option<String>,
}

impl Deployment {
	pub fn handle(&mut self, command: u8, payload: Vec<u8>) -> Result<Vec<u8>, DeploymentError> {
		match command {
			UPLOAD => {
				let program = Program::load(&payload)?;
				let resolved = program.resolved_bindings()?;
				self.activate_application(&program)?;
				self.image_hash = patch::fingerprint(&payload);
				self.image = payload;
				self.resolved = resolved;

				Ok(self.image_hash.to_vec())
			},
			PATCH => {
				let (image, hash) = patch::reconstruct(&self.image, &self.image_hash, &payload)?;
				let program = Program::load(&image)?;
				if program.is_release_application()
					|| self
						.application
						.as_ref()
						.is_some_and(VmApplication::is_release)
				{
					return Err("release applications require a complete upload".into());
				}
				let resolved = program.resolved_bindings()?;
				self.activate_application(&program)?;
				self.image = image;
				self.resolved = resolved;
				self.image_hash = hash;

				Ok(self.image_hash.to_vec())
			},
			INVOKE => self
				.invoke(&payload)
				.map(String::into_bytes)
				.map_err(Into::into),
			PING if payload.is_empty() => capabilities::encode().map_err(Into::into),
			_ => Err("invalid command".into()),
		}
	}

	pub fn take_application_fault(&mut self) -> Option<String> {
		self.application_fault.take()
	}

	fn activate_application(&mut self, program: &Program<'_>) -> Result<(), DeploymentError> {
		if program.entry_point().is_none() {
			self.application = None;
			return Ok(());
		}
		if let Some(application) = self
			.application
			.as_mut()
			.filter(|application| !program.is_release_application() && !application.is_release())
		{
			application.activate(program)?;
		} else {
			let mut application = VmApplication::new(ApplicationLimits {
				event_handlers: 0,
				native_jobs: 0,
				timers: 0,
				execution: ExecutionLimits::default(),
			})?;
			application.activate(program)?;
			self.application = Some(application);
		}
		Ok(())
	}

	fn invoke(&mut self, payload: &[u8]) -> Result<String, String> {
		if self.image.is_empty() {
			return Err("no application uploaded".into());
		}

		let request = core::str::from_utf8(payload).map_err(|_| "invalid invocation")?;
		let mut fields = request.split('\0');
		let name = fields.next().ok_or("missing function")?;
		let program = Program::load_with_resolved(&self.image, &self.resolved)?;
		let (index, function) = program
			.functions()
			.iter()
			.enumerate()
			.find(|(_, function)| function.name() == name)
			.ok_or("function not found")?;
		if self.application.is_some()
			&& (program.is_release_application() || !function.is_debug_callable())
		{
			return Err("function is not available for debug invocation".into());
		}
		let mut arguments = Vec::new();
		arguments
			.try_reserve_exact(function.parameter_count())
			.map_err(|_| "out of memory")?;

		for (index, field) in fields.enumerate() {
			let ty = function
				.slot_type(index)
				.filter(|_| index < function.parameter_count())
				.ok_or("invalid argument count")?;
			if ty == ScalarType::ComponentDescription {
				return Err("component descriptions cannot be invocation arguments".into());
			}
			let value = if ty.is_signed() {
				field.parse::<i64>().map(|value| value as u64)
			} else {
				field.parse::<u64>()
			};
			arguments.push(value.map_err(|_| "invalid argument")?);
		}

		let result = if function.component().is_some() {
			let application = self.application.as_mut().ok_or("no active application")?;
			application.invoke_component(&program, index, &arguments)
		} else {
			execute(&program, index, &arguments, ExecutionLimits::default())
		}
		.map_err(|error| {
			let name = program.functions()[error.function_index].name();

			let message = format!("{name} +{}: {}", error.offset, error.message);
			if self
				.application
				.as_mut()
				.and_then(VmApplication::take_fault)
				.is_some()
			{
				self.application_fault = Some(message.clone());
			}
			message
		})?;

		Ok(match result {
			None => String::new(),
			Some(bits) => match function.return_type() {
				ScalarType::Bool => format!("{}", bits != 0),
				ScalarType::ComponentDescription => {
					let index = program
						.component_description_index(bits)
						.ok_or("invalid component description")?;
					program.components()[index].name().into()
				},
				ty if ty.is_signed() => format!("{}", bits as i64),
				_ => format!("{bits}"),
			},
		})
	}
}
