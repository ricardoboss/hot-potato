use alloc::{borrow::Cow, vec::Vec};

use crate::{
	NativeBinding, ScalarType, application::ApplicationLimits, native_registry::NativeRegistry,
};

use super::{
	ComponentType, Function, Reader, component_metadata::ComponentMetadata,
	event_layout::EventLayout, function_metadata::FunctionMetadata, key_layout::KeyLayout,
	packed_layout_metadata::PackedLayoutMetadata,
};

#[derive(Debug)]
pub struct Program<'a> {
	image: Cow<'a, [u8]>,
	functions: Vec<FunctionMetadata>,
	components: Vec<ComponentMetadata>,
	storage_offsets: Vec<u32>,
	list_layouts: Vec<Vec<ScalarType>>,
	key_layouts: Vec<KeyLayout>,
	event_layouts: Vec<EventLayout>,
	debug_results: Vec<(usize, core::ops::Range<usize>)>,
	pub(super) native_jobs: bool,
	pub(super) owned_native_jobs: bool,
	pub(super) scheduled_native_jobs: bool,
	initialization_callbacks: bool,
	pub(super) configuration_updates: bool,
	limits: ApplicationLimits,
}

impl Program<'static> {
	pub fn load_owned(image: Vec<u8>) -> Result<Self, &'static str> {
		Self::load_owned_with_registry(image, NativeRegistry::default())
	}

	pub(crate) fn load_owned_with_registry(
		image: Vec<u8>,
		registry: NativeRegistry,
	) -> Result<Self, &'static str> {
		Self::load_image(Cow::Owned(image), registry)
	}
}

impl<'a> Program<'a> {
	pub fn load(image: &'a [u8]) -> Result<Self, &'static str> {
		Self::load_with_bindings(image, crate::generated_bindings::BINDINGS)
	}

	pub fn load_with_bindings(
		image: &'a [u8],
		bindings: &'static [NativeBinding],
	) -> Result<Self, &'static str> {
		Self::load_image(
			Cow::Borrowed(image),
			NativeRegistry::from_bindings(bindings),
		)
	}

	fn load_image(image: Cow<'a, [u8]>, bindings: NativeRegistry) -> Result<Self, &'static str> {
		let mut reader = Reader::at(&image, 0);

		if reader.take(4)? != b"HPBC" || reader.u16()? != crate::BYTECODE_VERSION {
			return Err("invalid bytecode signature or version");
		}

		let count = usize::from(reader.u16()?);

		if count > (image.len() - reader.offset()) / 12 {
			return Err("invalid function table");
		}

		let mut functions: Vec<FunctionMetadata> = Vec::new();
		let mut storage_offsets = Vec::new();
		functions
			.try_reserve_exact(count)
			.map_err(|_| "out of memory")?;

		for _ in 0..count {
			let name_length = usize::from(reader.u16()?);
			let name = reader.range(name_length)?;
			let text =
				core::str::from_utf8(&image[name.clone()]).map_err(|_| "invalid function name")?;
			let return_start = reader.offset();
			let returns = match reader.u8()? {
				0 => 0..0,
				255 => {
					let words = usize::from(reader.u16()?);
					if words < 2 {
						return Err("invalid return layout");
					}

					reader.range(words)?
				},
				_ => return_start..reader.offset(),
			};
			if image[returns.clone()].iter().any(
				|&value| !matches!(ScalarType::try_from(value), Ok(ty) if ty != ScalarType::Void),
			) {
				return Err("invalid return layout");
			}
			let parameter_count = usize::from(reader.u16()?);
			let slot_count = usize::from(reader.u16()?);
			let slots = reader.range(slot_count)?;
			let code_length = reader.u32()? as usize;
			let code = reader.range(code_length)?;

			if text.is_empty()
				|| functions
					.iter()
					.any(|function| function.view(&image, &storage_offsets).name() == text)
				|| parameter_count > slot_count
				|| image[slots.clone()].iter().any(
					|&value| !matches!(ScalarType::try_from(value), Ok(ty) if ty != ScalarType::Void),
				) {
				return Err("invalid function table");
			}

			let slot_layout =
				PackedLayoutMetadata::build(&image[slots.clone()], &mut storage_offsets)?;
			functions.push(FunctionMetadata {
				name,
				returns,
				parameter_count,
				slots,
				slot_layout,
				code,
				native: None,
				component: None,
				fields: 0..0,
			});
		}

		let component_count = usize::from(reader.u16()?);
		if component_count > (image.len() - reader.offset()) / 39 {
			return Err("invalid component table");
		}
		let mut components: Vec<ComponentMetadata> = Vec::new();
		components
			.try_reserve_exact(component_count)
			.map_err(|_| "out of memory")?;
		for index in 0..component_count {
			let name_length = usize::from(reader.u16()?);
			let name = reader.range(name_length)?;
			let text =
				core::str::from_utf8(&image[name.clone()]).map_err(|_| "invalid component name")?;
			let code_identity = reader.range(32)?;
			let field_count = usize::from(reader.u16()?);
			let fields = reader.range(field_count)?;

			if text.is_empty()
				|| components
					.iter()
					.any(|component| component.view(&image, &storage_offsets).name() == text)
				|| image[fields.clone()].iter().any(
					|&value| !matches!(ScalarType::try_from(value), Ok(ty) if !matches!(ty, ScalarType::Void | ScalarType::ComponentDescription | ScalarType::TimerTick | ScalarType::TimerHandle | ScalarType::EventHandle | ScalarType::TimerCallback | ScalarType::ListHandle | ScalarType::OptionalListHandle | ScalarType::StringHandle | ScalarType::OptionalStringHandle)),
				) {
				return Err("invalid component table");
			}
			let field_layout =
				PackedLayoutMetadata::build(&image[fields.clone()], &mut storage_offsets)?;
			let initializers = reader.range(field_layout.byte_count)?;
			let layout = field_layout.view(&image[fields.clone()], &storage_offsets);
			for index in 0..field_count {
				layout
					.read(&image[initializers.clone()], index)
					.map_err(|_| "invalid component field initializer")?;
			}
			let method_count = usize::from(reader.u16()?);
			for _ in 0..method_count {
				let method = usize::from(reader.u16()?);
				let function = functions
					.get_mut(method)
					.ok_or("invalid component method")?;
				if function.component.is_some() {
					return Err("duplicate component method");
				}
				function.component = Some(index);
				function.fields = fields.clone();
			}
			components.push(ComponentMetadata {
				name,
				code_identity,
				layout_identity: None,
				fields,
				field_layout,
				initializers,
				configuration: None,
				events: 0..0,
			});
		}

		let owned_native_jobs = image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"JOB2"));
		let native_jobs = owned_native_jobs
			|| image
				.get(reader.offset()..)
				.is_some_and(|tail| tail.starts_with(b"JOBS"));
		if native_jobs {
			reader.take(4)?;
		}

		let scheduled_native_jobs = native_jobs
			&& image
				.get(reader.offset()..)
				.is_some_and(|tail| tail.starts_with(b"JUTC"));
		if scheduled_native_jobs {
			reader.take(4)?;
		}

		let mut list_layouts = Vec::new();
		if image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"LIST"))
		{
			reader.take(4)?;
			let count = usize::from(reader.u16()?);
			if count == 0 || count > (image.len() - reader.offset()) / 3 {
				return Err("invalid list layout table");
			}
			list_layouts
				.try_reserve_exact(count)
				.map_err(|_| "out of memory")?;
			for _ in 0..count {
				let words = usize::from(reader.u16()?);
				if words == 0 {
					return Err("invalid list element layout");
				}
				let raw = reader.take(words)?;
				let mut layout = Vec::new();
				layout
					.try_reserve_exact(words)
					.map_err(|_| "out of memory")?;
				for &word in raw {
					let kind = ScalarType::try_from(word)?;
					if !kind.is_integer()
						&& !matches!(kind, ScalarType::Bool | ScalarType::ComponentDescription)
					{
						return Err("invalid list element layout");
					}
					layout.push(kind);
				}
				list_layouts.push(layout);
			}
		}
		if image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"CONF"))
		{
			reader.take(4)?;
			for component in &mut components {
				let count = usize::from(reader.u16()?);
				let fields = reader.range(count)?;
				if image[fields.clone()].iter().any(|&value| !matches!(ScalarType::try_from(value), Ok(ty) if ty.is_integer() || ty == ScalarType::Bool)) {
					return Err("invalid configuration layout");
				}
				let layout =
					PackedLayoutMetadata::build(&image[fields.clone()], &mut storage_offsets)?;
				if count != 0 {
					component.configuration = Some((fields, layout));
				}
			}
		}

		let mut key_layouts: Vec<KeyLayout> = Vec::new();
		if image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"KEYS"))
		{
			reader.take(4)?;
			let count = usize::from(reader.u16()?);
			if count == 0 || count > (image.len() - reader.offset()) / 6 {
				return Err("invalid key layout table");
			}
			key_layouts
				.try_reserve_exact(count)
				.map_err(|_| "out of memory")?;
			for _ in 0..count {
				let length = usize::from(reader.u16()?);
				let name = reader.range(length)?;
				core::str::from_utf8(&image[name.clone()]).map_err(|_| "invalid key type name")?;
				if name.is_empty()
					|| key_layouts
						.iter()
						.any(|key| image[key.name.clone()] == image[name.clone()])
				{
					return Err("invalid or duplicate key type name");
				}
				let words = usize::from(reader.u16()?);
				if words == 0 {
					return Err("invalid key value layout");
				}
				let raw = reader.take(words)?;
				let mut layout = Vec::new();
				layout
					.try_reserve_exact(words)
					.map_err(|_| "out of memory")?;
				for &word in raw {
					let kind = ScalarType::try_from(word)?;
					if !kind.is_integer() && kind != ScalarType::Bool {
						return Err("invalid key value layout");
					}
					layout.push(kind);
				}
				key_layouts.push(KeyLayout {
					name,
					words: layout,
				});
			}
		}
		let mut event_layouts = Vec::new();
		let owned_events = image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"EVN3"));
		if owned_events
			|| image
				.get(reader.offset()..)
				.is_some_and(|tail| tail.starts_with(b"EVNT") || tail.starts_with(b"EVN2"))
		{
			reader.take(4)?;
			for component in &mut components {
				let count = usize::from(reader.u16()?);
				if count > (image.len() - reader.offset()) / 3 {
					return Err("invalid event layout table");
				}

				event_layouts
					.try_reserve(count)
					.map_err(|_| "out of memory")?;
				let start = event_layouts.len();
				for _ in 0..count {
					let coalescing = match reader.u8()? {
						0 => false,
						1 => true,
						_ => return Err("invalid event coalescing flag"),
					};
					let words = usize::from(reader.u16()?);
					let types = reader.range(words)?;
					for &raw in &image[types.clone()] {
						let ty = ScalarType::try_from(raw)?;
						if !ty.is_integer()
							&& ty != ScalarType::Bool
							&& !(owned_events && ty.is_owned_handle_slot())
						{
							return Err("invalid event payload layout");
						}
					}

					event_layouts.push(EventLayout {
						words: types,
						coalescing,
					});
				}
				component.events = start..event_layouts.len();
			}
		}
		let mut limits = ApplicationLimits::default();
		if image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"LIMT"))
		{
			reader.take(4)?;
			let count = usize::from(reader.u8()?);
			if count == 0 || count > ApplicationLimits::COUNT {
				return Err("invalid resource limit table");
			}
			let mut seen = [false; ApplicationLimits::COUNT];
			for _ in 0..count {
				let id = reader.u8()?;
				let value = reader.u32()?;
				if id == 0 || usize::from(id) > seen.len() || seen[usize::from(id) - 1] {
					return Err("invalid or duplicate application resource limit");
				}
				seen[usize::from(id) - 1] = true;
				limits.set(id, value)?;
			}
		}
		let initialization_callbacks = image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"FAIL"));
		if initialization_callbacks {
			reader.take(4)?;
		}

		let configuration_updates = image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"CDUP"));
		if configuration_updates {
			reader.take(4)?;
		}

		if image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"BITS"))
		{
			reader.take(4)?;
		}

		if image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"INDX"))
		{
			reader.take(4)?;
		}

		let mut debug_results = Vec::new();
		if image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"DBGR"))
		{
			reader.take(4)?;
			let count = usize::from(reader.u16()?);
			if count == 0 || count > functions.len() {
				return Err("invalid debug result table");
			}

			for _ in 0..count {
				let index = usize::from(reader.u16()?);
				let function = functions
					.get(index)
					.ok_or("invalid debug result function")?;
				let length = reader.u32()? as usize;
				let range = reader.range(length)?;
				let descriptor =
					crate::debug_result_type::DebugResultType::parse(&image[range.clone()])?;
				let returns = function.view(&image, &storage_offsets).return_layout();
				if !returns.words().eq(descriptor.layout().iter().copied())
					|| debug_results.iter().any(|(previous, _)| *previous == index)
				{
					return Err("invalid debug result layout");
				}

				debug_results.try_reserve(1).map_err(|_| "out of memory")?;
				debug_results.push((index, range));
			}
		}

		let reload_layouts = image
			.get(reader.offset()..)
			.is_some_and(|tail| tail.starts_with(b"LAYO"));
		if reload_layouts {
			reader.take(4)?;
			if components.is_empty() {
				return Err("invalid component layout table");
			}
			for component in &mut components {
				component.layout_identity = Some(reader.range(32)?);
			}
		}

		if reader.offset() != image.len() {
			return Err("trailing bytecode data");
		}

		for function in &mut functions {
			let mut view = function.view(&image, &storage_offsets);
			view.bind_native(bindings)?;
			function.native = view.native();
		}
		let program = Self {
			image,
			functions,
			components,
			storage_offsets,
			list_layouts,
			key_layouts,
			event_layouts,
			debug_results,
			native_jobs,
			owned_native_jobs,
			scheduled_native_jobs,
			initialization_callbacks,
			configuration_updates,
			limits,
		};
		for function in program.functions() {
			function.validate(&program, component_count)?;
		}

		let mut entry_points = program
			.functions()
			.filter(|function| function.is_entry_point());
		if let Some(entry) = entry_points.next()
			&& (entry_points.next().is_some()
				|| entry.component().is_some()
				|| entry.parameter_count() != 0
				|| entry.return_layout().scalar_type() != Some(ScalarType::ComponentDescription)
				|| (entry.is_release_entry_point()
					&& program
						.functions()
						.any(|function| function.is_debug_callable())))
		{
			return Err("invalid application entry point");
		}

		drop(entry_points);
		if program.is_release_application() && reload_layouts {
			return Err("reload layout metadata in release application");
		}

		if program.is_release_application() && !program.debug_results.is_empty() {
			return Err("debug result metadata in release application");
		}

		for component in 0..component_count {
			if program
				.functions()
				.filter(|function| {
					function.is_child_description() && function.component() == Some(component)
				})
				.count() > 1
			{
				return Err("duplicate child-description method");
			}
			if program
				.functions()
				.filter(|function| {
					function.is_initializer() && function.component() == Some(component)
				})
				.count() > 1
			{
				return Err("duplicate component initializer");
			}
			if program
				.functions()
				.filter(|function| {
					function.is_configuration_changed() && function.component() == Some(component)
				})
				.count() > 1
			{
				return Err("duplicate configuration-change method");
			}
		}

		Ok(program)
	}

	pub(crate) fn debug_result_type(&self, index: usize) -> Option<&[u8]> {
		self.debug_results
			.iter()
			.find(|(function, _)| *function == index)
			.map(|(_, range)| &self.image[range.clone()])
	}

	pub fn resource_limits(&self) -> ApplicationLimits {
		self.limits
	}

	/// Resolve an unchanged component method into the new image's function table.
	/// A different code identity must never retain old queued callbacks.
	pub fn remap_component_method(
		&self,
		previous: &Program<'_>,
		old_index: usize,
	) -> Option<usize> {
		let old_function = previous.function(old_index)?;
		let old_type = previous.component(old_function.component()?)?;
		let (index, function) = self
			.functions()
			.enumerate()
			.find(|(_, function)| function.name() == old_function.name())?;
		let component = self.component(function.component()?)?;
		(component.name() == old_type.name()
			&& component.code_identity() == old_type.code_identity())
		.then_some(index)
	}

	/// Persistent subscriptions carry no result from old native work. They may
	/// bind to changed code only if the component layout and inline signature agree.
	pub(crate) fn rebind_subscription(
		&self,
		previous: &Program<'_>,
		old_index: usize,
	) -> Option<usize> {
		if let Some(index) = self.remap_component_method(previous, old_index) {
			return Some(index);
		}
		let old = previous.function(old_index)?;
		let old_type = previous.component(old.component()?)?;
		let (index, function) = self
			.functions()
			.enumerate()
			.find(|(_, function)| function.name() == old.name())?;
		let component = self.component(function.component()?)?;
		(component.compatible_layout(&old_type)
			&& !function.may_block()
			&& !function.is_initializer()
			&& function.return_layout().is_empty()
			&& old.return_layout().is_empty()
			&& function.parameter_count() == old.parameter_count()
			&& (0..function.parameter_count()).all(|slot| {
				let ty = function.slot_type(slot);
				ty == old.slot_type(slot)
					&& ty.is_some_and(|ty| {
						ty.is_integer() || matches!(ty, ScalarType::Bool | ScalarType::TimerTick)
					})
			}))
		.then_some(index)
	}

	pub(crate) fn supports_configuration_updates(&self) -> bool {
		self.configuration_updates
	}

	pub fn is_release_application(&self) -> bool {
		self.functions()
			.any(|function| function.is_release_entry_point())
	}

	pub fn entry_point(&self) -> Option<usize> {
		self.functions()
			.position(|function| function.is_entry_point())
	}

	pub(crate) fn key_layout(&self, index: usize) -> Option<(&str, &[ScalarType])> {
		let layout = self.key_layouts.get(index)?;
		Some((
			core::str::from_utf8(&self.image[layout.name.clone()]).expect("verified key type"),
			&layout.words,
		))
	}

	pub(crate) fn valid_initialization_callback(&self, child: usize, handler: usize) -> bool {
		if !self.initialization_callbacks {
			return false;
		}

		let Some(initializer) = self
			.functions()
			.find(|f| f.is_initializer() && f.component() == Some(child))
		else {
			return false;
		};
		let Some(tag) = initializer.initialization_error_tag() else {
			return false;
		};
		self.function(handler).is_some_and(|target| {
			target.component().is_some()
				&& !target.may_block()
				&& target.return_layout().is_empty()
				&& target.parameter_count() == 1
				&& target.slot_type(0) == Some(tag)
		})
	}

	pub fn event_layout(&self, component: usize, event: usize) -> Option<(bool, &[u8])> {
		let metadata = self.components.get(component)?;
		if event >= metadata.events.len() {
			return None;
		}

		let layout = self.event_layouts.get(metadata.events.start + event)?;
		Some((layout.coalescing, &self.image[layout.words.clone()]))
	}

	pub fn component_description_index(&self, value: u64) -> Option<usize> {
		let index = usize::try_from(value.checked_sub(1)?).ok()?;
		(index < self.components.len()).then_some(index)
	}

	pub fn component_index(&self, name: &str) -> Option<usize> {
		self.components
			.iter()
			.position(|metadata| metadata.view(&self.image, &self.storage_offsets).name() == name)
	}

	pub fn component(&self, index: usize) -> Option<ComponentType<'_>> {
		self.components
			.get(index)
			.map(|metadata| metadata.view(&self.image, &self.storage_offsets))
	}

	pub fn function(&self, index: usize) -> Option<Function<'_>> {
		self.functions
			.get(index)
			.map(|metadata| metadata.view(&self.image, &self.storage_offsets))
	}

	pub fn functions(&self) -> impl ExactSizeIterator<Item = Function<'_>> + '_ {
		self.functions
			.iter()
			.map(|metadata| metadata.view(&self.image, &self.storage_offsets))
	}

	pub(crate) fn list_layout(&self, index: usize) -> Option<&[ScalarType]> {
		self.list_layouts.get(index).map(Vec::as_slice)
	}

	pub fn image(&self) -> &[u8] {
		&self.image
	}
}
