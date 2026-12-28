use alloc::{format, string::String, vec::Vec};

use crate::application::{ApplicationLimits, VmApplication};
use crate::named_invocation::{NamedInvocation, format_fault};
use crate::{ExecutionLimits, NativeBinding, Program, execute};

mod capabilities;
mod deployment_error;
mod frame_header;
mod frame_read_error;
mod frame_receiver;
mod patch;
mod request_frame;

pub use deployment_error::DeploymentError;

pub use frame_header::FrameHeader;
pub use frame_read_error::FrameReadError;
pub use frame_receiver::FrameReceiver;
pub use request_frame::RequestFrame;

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

	pub fn next_wake(&self, now: u64) -> Option<u64> {
		let application = self.application.as_ref()?;
		if application.has_pending() {
			Some(now)
		} else {
			application.next_deadline()
		}
	}

	pub fn service(
		&mut self,
		now: u64,
		mut report: impl FnMut(&str),
	) -> Result<bool, DeploymentError> {
		if !self.next_wake(now).is_some_and(|deadline| deadline <= now) {
			return Ok(false);
		}
		let program = Program::load_with_resolved(&self.image, &self.resolved)?;
		let application = self.application.as_mut().expect("scheduled application");
		let result = application.service(&program, now, |expiration| {
			if expiration.missed != 0 {
				report(&format!(
					"Timer {:?}: {} missed ticks",
					expiration.tick.id, expiration.missed
				));
			}
		});
		match result {
			Ok(dispatched) => Ok(dispatched),
			Err(error) => {
				self.application_fault = Some(format_fault(&program, error));
				Ok(false)
			},
		}
	}

	pub fn take_application_fault(&mut self) -> Option<String> {
		self.application_fault.take()
	}

	fn activate_application(&mut self, program: &Program<'_>) -> Result<(), DeploymentError> {
		if program.entry_point().is_none() {
			return Err("device deployment requires an application entry point".into());
		}
		if let Some(application) = self
			.application
			.as_mut()
			.filter(|application| !program.is_release_application() && !application.is_release())
		{
			let previous = Program::load_with_resolved(&self.image, &self.resolved)?;
			application.replace(program, Some(&previous))?;
		} else {
			let mut application = VmApplication::new(ApplicationLimits {
				event_handlers: 32,
				native_jobs: 4,
				timers: 16,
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
		let program = Program::load_with_resolved(&self.image, &self.resolved)?;
		let invocation = NamedInvocation::parse(&program, request)?;
		let function = &program.functions()[invocation.index];
		let application = self
			.application
			.as_mut()
			.filter(|application| application.root().is_some())
			.ok_or("no active application")?;
		if application.is_release() || !function.is_debug_callable() {
			return Err("function is not available for debug invocation".into());
		}
		let result = if function.component().is_some() {
			application.invoke_component(&program, invocation.index, &invocation.arguments)
		} else {
			execute(
				&program,
				invocation.index,
				&invocation.arguments,
				ExecutionLimits::default(),
			)
		}
		.map_err(|error| {
			let message = format_fault(&program, error);
			if application.take_fault().is_some() {
				self.application_fault = Some(message.clone());
			}
			message
		})?;
		invocation.format_result(&program, result)
	}
}
