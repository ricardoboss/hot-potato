use alloc::{format, string::String, vec::Vec};

use crate::application::{
	ApplicationLimits, NativeJob, VmApplication, prepared_root::PreparedRoot,
};
use crate::named_invocation::{NamedInvocation, format_fault};
use crate::scheduler::JobId;
use crate::{NativeBinding, Program, native_registry::NativeRegistry};

mod boot_diagnostics;
mod capabilities;
mod deployment_error;
mod frame_header;
mod frame_progress;
mod frame_read_error;
mod frame_receiver;
mod patch;
mod request_frame;
mod reset_cause;

pub use boot_diagnostics::BootDiagnostics;
pub use deployment_error::DeploymentError;
pub use reset_cause::ResetCause;

pub use frame_header::FrameHeader;
pub use frame_progress::FrameProgress;
pub use frame_read_error::FrameReadError;
pub use frame_receiver::FrameReceiver;
pub use request_frame::RequestFrame;

pub const MAX_PAYLOAD: usize = 32 * 1024;
pub const RECEIVE_WINDOW: usize = 2 * 1024;
pub const UPLOAD: u8 = 1;
pub const INVOKE: u8 = 2;
pub const PING: u8 = 3;
pub const PATCH: u8 = 4;
pub const RESTART: u8 = 5;
pub const WIFI_CONFIGURE: u8 = 6;
pub const WIFI_STATUS: u8 = 7;
pub const WIFI_FORGET: u8 = 8;
pub const TIME_CONFIGURE: u8 = 10;
pub const TIME_STATUS: u8 = 11;
pub const TIME_OFFSET: u8 = 12;
pub const INSTALL: u8 = 13;
pub const PERSISTENT_STATUS: u8 = 14;
pub const SUCCESS: u8 = 128;
pub const BASE_MISMATCH: u8 = 129;
pub const APPLICATION_CHANGED: u8 = 130;
pub const RUNTIME_FAULT: u8 = 131;
pub const APPLICATION_CRASHED: u8 = 132;
pub const APPLICATION_OUTPUT: u8 = 133;
pub const RUNTIME_STARTED: u8 = 134;
pub const RESTART_REQUIRED: u8 = 135;
pub const DEPLOYMENT_BUSY: u8 = 136;
pub const RECEIVE_CREDIT: u8 = 137;
pub const ERROR: u8 = 255;

#[derive(Default)]
pub struct Deployment {
	registry: NativeRegistry,
	target_commands: &'static [u8],
	program: Option<Program<'static>>,
	image_hash: [u8; 32],
	application: Option<VmApplication>,
	limits: ApplicationLimits,
	application_fault: Option<String>,
	boot: Option<BootDiagnostics>,
}

impl Deployment {
	pub fn with_target_bindings(
		target: &'static [NativeBinding],
		boot: Option<BootDiagnostics>,
	) -> Result<Self, &'static str> {
		Ok(Self {
			registry: NativeRegistry::with_target(target)?,
			boot,
			..Self::default()
		})
	}
	pub fn with_target_commands(mut self, commands: &'static [u8]) -> Self {
		self.target_commands = commands;
		self
	}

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
				let program = Program::load_owned_with_registry(payload, self.registry)?;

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
				let program = Program::load_owned_with_registry(image, self.registry)?;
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
			PING if payload.is_empty() => {
				capabilities::encode(self.boot, self.registry, self.target_commands)
					.map_err(Into::into)
			},
			_ => Err("invalid command".into()),
		}
	}

	/// Install a validated application at an event boundary. The commit record is published only after activation succeeds.
	pub fn install_at<F: crate::persistent::AppFlash>(
		&mut self,
		store: &mut crate::persistent::PersistentStore<F>,
		image: Vec<u8>,
		now: u64,
	) -> Result<Vec<u8>, DeploymentError> {
		let program = Program::load_owned_with_registry(image, self.registry)?;
		if program.entry_point().is_none() {
			return Err("persistent installation requires an application entry point".into());
		}

		if self
			.application
			.as_ref()
			.is_some_and(VmApplication::has_running_job)
		{
			return Err(DeploymentError::Busy);
		}

		store.stage(program.image())?;
		self.activate_application(&program, now, true)?;
		self.image_hash = patch::fingerprint(program.image());
		self.program = Some(program);
		store.commit().map_err(|error| {
			format!("application active in RAM; persistent commit failed: {error}")
		})?;
		Ok(self.image_hash.to_vec())
	}

	pub fn active_fingerprint(&self) -> Option<[u8; 32]> {
		self.application
			.as_ref()
			.filter(|application| application.root().is_some())?;
		Some(self.image_hash)
	}

	pub fn next_job_wake(&self, now: u64, utc: Option<u64>) -> Option<u64> {
		self.application
			.as_ref()?
			.next_job_delay(utc)
			.map(|delay| now.saturating_add(delay))
	}

	pub fn take_native_job_at(&mut self, utc: Option<u64>) -> Option<(JobId, NativeJob)> {
		self.application.as_mut()?.take_native_job_at(utc)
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
		let limits = program.resource_limits();
		let new_limits = self.application.is_some() && self.limits != limits;
		if new_limits
			&& !restart
			&& !program.is_release_application()
			&& self
				.application
				.as_ref()
				.is_some_and(|application| application.root().is_some())
		{
			return Err(DeploymentError::RestartRequired(
				"application resource limits changed; hot restart required".into(),
			));
		}
		if self.application.as_ref().is_some_and(|application| {
			application.has_running_owned_job() || (new_limits && application.has_running_job())
		}) {
			return Err(DeploymentError::Busy);
		}
		let result = if let Some(application) = self.application.as_mut()
			&& !new_limits
		{
			application.replace_at(program, self.program.as_ref(), now, restart)
		} else {
			let candidate = PreparedRoot::evaluate(program, limits.execution)?;
			self.allocate_application(limits, now)?;
			self.application
				.as_mut()
				.expect("application allocated")
				.activate_prepared(program, None, now, true, candidate)
				.map_err(DeploymentError::from)
		};
		let application = self.application.as_mut().expect("application allocated");
		if let Err(error) = result {
			if application.initialization_failed() {
				self.application_fault = Some(error.message().into());
			}
			return Err(error);
		}
		Ok(())
	}

	// Keep allocation/replacement temporaries off the native stack during VM execution.
	#[inline(never)]
	fn allocate_application(
		&mut self,
		limits: ApplicationLimits,
		now: u64,
	) -> Result<(), DeploymentError> {
		let replacement = VmApplication::new(limits)?;
		if let (Some(mut application), Some(previous)) = (self.application.take(), &self.program) {
			application.stop(previous, now);
		}
		self.application = Some(replacement);
		self.limits = limits;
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
			application.invoke_global(program, invocation.index, &invocation.arguments)
		}
		.map_err(|error| {
			let message = format_fault(program, error);
			if application.take_fault().is_some() {
				self.application_fault = Some(message.clone());
			}
			message
		})?;
		result.map_err(String::from)
	}
}

#[cfg(test)]
mod tests {
	use super::*;
	use crate::{NativeBinding, NativeInvoke};

	#[test]
	fn changed_resource_limits_wait_for_running_native_job() {
		static BINDING: NativeBinding = NativeBinding {
			name: "Test.Blocking",
			parameters: &[],
			return_layout: &[],
			contextual: false,
			effects: 8,
			invoke: NativeInvoke::Direct(|_, _, _| Ok(())),
		};
		let mut image = b"HPBC\x02\x00\x01\x00".to_vec();
		image.extend_from_slice(&[5, 0]);
		image.extend_from_slice(b"Start");
		image.extend_from_slice(&[10, 0, 0, 0, 0, 5, 0, 0, 0, 14, 13, 0, 0, 9]);
		image.extend_from_slice(&[1, 0, 4, 0]);
		image.extend_from_slice(b"Root");
		image.extend_from_slice(&[0; 32]);
		image.extend_from_slice(&[0, 0, 0, 0]);
		let mut deployment = Deployment::default();
		deployment.handle(UPLOAD, image.clone()).unwrap();
		let application = deployment.application.as_mut().unwrap();
		let owner = application.root().unwrap().id;
		let job = NativeJob::prepare(&BINDING, Vec::new(), 0).unwrap();
		let id = application
			.schedule_native_job(
				deployment.program.as_ref().unwrap(),
				owner,
				0,
				job,
				Vec::new(),
			)
			.unwrap();
		let (running, task) = deployment.take_native_job().unwrap();
		assert_eq!(running, id);
		image.extend_from_slice(b"LIMT\x01\x05\x00\x00\x00\x00");
		assert!(
			deployment
				.handle(RESTART, image.clone())
				.unwrap_err()
				.message()
				.contains("native work is running")
		);
		assert!(deployment.application.as_ref().unwrap().root().is_some());
		deployment.complete_native_job(id, task.execute(), 0);
		deployment.handle(RESTART, image).unwrap();
		assert_eq!(deployment.limits.timers, 0);
	}
}
