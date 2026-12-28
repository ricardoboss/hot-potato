use alloc::{format, string::String, vec::Vec};

use crate::application::{ApplicationLimits, NativeJob, VmApplication};
use crate::named_invocation::{NamedInvocation, format_fault};
use crate::scheduler::JobId;
use crate::{ExecutionLimits, Program, execute};

mod boot_diagnostics;
mod capabilities;
mod deployment_error;
mod frame_header;
mod frame_read_error;
mod frame_receiver;
mod patch;
mod request_frame;
mod reset_cause;

pub use boot_diagnostics::BootDiagnostics;
pub use deployment_error::DeploymentError;
pub use reset_cause::ResetCause;

pub use frame_header::FrameHeader;
pub use frame_read_error::FrameReadError;
pub use frame_receiver::FrameReceiver;
pub use request_frame::RequestFrame;

pub const MAX_PAYLOAD: usize = 32 * 1024;
pub const UPLOAD: u8 = 1;
pub const INVOKE: u8 = 2;
pub const PING: u8 = 3;
pub const PATCH: u8 = 4;
pub const RESTART: u8 = 5;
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
	program: Option<Program<'static>>,
	image_hash: [u8; 32],
	application: Option<VmApplication>,
	application_fault: Option<String>,
	boot: Option<BootDiagnostics>,
}

impl Deployment {
	pub fn with_boot_diagnostics(boot: BootDiagnostics) -> Self {
		Self {
			boot: Some(boot),
			..Self::default()
		}
	}

	pub fn handle(&mut self, command: u8, payload: Vec<u8>) -> Result<Vec<u8>, DeploymentError> {
		self.handle_at(command, payload, 0)
	}

	pub fn handle_at(
		&mut self,
		command: u8,
		payload: Vec<u8>,
		now: u64,
	) -> Result<Vec<u8>, DeploymentError> {
		match command {
			UPLOAD | RESTART => {
				let program = Program::load_owned(payload)?;

				self.activate_application(&program, now, command == RESTART)?;
				self.image_hash = patch::fingerprint(program.image());
				self.program = Some(program);

				Ok(self.image_hash.to_vec())
			},
			PATCH => {
				let (image, hash) = patch::reconstruct(
					self.program.as_ref().map_or(&[], Program::image),
					&self.image_hash,
					&payload,
				)?;
				let program = Program::load_owned(image)?;
				if program.is_release_application()
					|| self
						.program
						.as_ref()
						.is_some_and(Program::is_release_application)
				{
					return Err("release applications require a complete upload".into());
				}

				self.activate_application(&program, now, false)?;
				self.program = Some(program);

				self.image_hash = hash;

				Ok(self.image_hash.to_vec())
			},
			INVOKE => self
				.invoke(&payload, now)
				.map(String::into_bytes)
				.map_err(Into::into),
			PING if payload.is_empty() => capabilities::encode(self.boot).map_err(Into::into),
			_ => Err("invalid command".into()),
		}
	}

	pub fn take_native_job(&mut self) -> Option<(JobId, NativeJob)> {
		self.application.as_mut()?.take_native_job()
	}

	pub fn complete_native_job(
		&mut self,
		id: JobId,
		result: Result<crate::application::NativeJobResult, &'static str>,
		now: u64,
	) {
		if let (Some(program), Some(application)) = (&self.program, &mut self.application) {
			let _ = application.complete_native_job(program, id, result, now);
			if let Some(fault) = application.take_lifecycle_fault() {
				self.application_fault = Some(fault);
			}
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
		let program = self.program.as_ref().ok_or("no application uploaded")?;
		let application = self.application.as_mut().expect("scheduled application");
		let result = application.service(program, now, |expiration| {
			if expiration.missed != 0 {
				report(&format!(
					"Timer {:?}: {} missed ticks",
					expiration.tick.id, expiration.missed
				));
			}
		});
		if let Some(error) = application.take_lifecycle_fault() {
			self.application_fault = Some(error);
		}
		match result {
			Ok(dispatched) => Ok(dispatched),
			Err(error) => {
				self.application_fault = Some(format_fault(program, error));
				Ok(false)
			},
		}
	}

	pub fn take_application_diagnostic(&mut self) -> Option<String> {
		self.application.as_mut()?.take_diagnostic()
	}

	pub fn take_application_fault(&mut self) -> Option<String> {
		self.application_fault.take()
	}

	fn activate_application(
		&mut self,
		program: &Program<'_>,
		now: u64,
		restart: bool,
	) -> Result<(), DeploymentError> {
		if program.entry_point().is_none() {
			return Err("device deployment requires an application entry point".into());
		}
		if self.application.is_none() {
			self.application = Some(VmApplication::new(ApplicationLimits::default())?);
		}
		let application = self.application.as_mut().expect("application allocated");
		if let Err(error) = application.replace_at(program, self.program.as_ref(), now, restart) {
			if application.initialization_failed() {
				self.application_fault = Some(error.clone());
			}
			return Err(error.into());
		}
		Ok(())
	}

	fn invoke(&mut self, payload: &[u8], now: u64) -> Result<String, String> {
		let request = core::str::from_utf8(payload).map_err(|_| "invalid invocation")?;
		let program = self.program.as_ref().ok_or("no application uploaded")?;
		let invocation = NamedInvocation::parse(program, request)?;
		let function = &program
			.function(invocation.index)
			.expect("verified function index");
		let application = self
			.application
			.as_mut()
			.filter(|application| application.root().is_some())
			.ok_or("no active application")?;
		if application.is_release() || !function.is_debug_callable() {
			return Err("function is not available for debug invocation".into());
		}
		let result = if function.component().is_some() {
			application.invoke_component_at(program, invocation.index, &invocation.arguments, now)
		} else {
			execute(
				program,
				invocation.index,
				&invocation.arguments,
				ExecutionLimits::default(),
			)
		}
		.map_err(|error| {
			let message = format_fault(program, error);
			if application.take_fault().is_some() {
				self.application_fault = Some(message.clone());
			}
			message
		})?;
		invocation.format_result(program, result)
	}
}
