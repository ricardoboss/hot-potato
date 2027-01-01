use std::{
	env, fs,
	path::{Path, PathBuf},
	process::{Command, Output},
	sync::{
		OnceLock,
		atomic::{AtomicU64, Ordering},
	},
	time::{SystemTime, UNIX_EPOCH},
};

struct FixtureDirectory(PathBuf);

impl FixtureDirectory {
	fn new() -> Self {
		static NEXT_FIXTURE: AtomicU64 = AtomicU64::new(0);
		let fixture = NEXT_FIXTURE.fetch_add(1, Ordering::Relaxed);
		let stamp = SystemTime::now()
			.duration_since(UNIX_EPOCH)
			.unwrap()
			.as_nanos();
		let path = env::temp_dir().join(format!(
			"hotpotato-vm-tests-{}-{stamp}-{fixture}",
			std::process::id()
		));
		fs::create_dir(&path).unwrap();

		Self(path)
	}
}

impl Drop for FixtureDirectory {
	fn drop(&mut self) {
		let _ = fs::remove_dir_all(&self.0);
	}
}

fn compiler(repository: &Path) -> Command {
	static BUILT: OnceLock<()> = OnceLock::new();
	BUILT.get_or_init(|| {
		let output = Command::new("dotnet")
			.arg("build")
			.arg(repository.join("src/HotPotato.Cli"))
			.args([
				"-c",
				"Release",
				"--disable-build-servers",
				"--artifacts-path",
			])
			.arg(repository.join("runtime/target/test-cli"))
			.arg(format!(
				"-p:HotPotatoTestSdk={}",
				repository
					.join("runtime/tests/fixtures/Test.Native.hp")
					.display()
			))
			.arg("-p:HotPotatoTestTarget=true")
			.current_dir(repository)
			.output()
			.expect("Could not build Hot Potato compiler");
		assert!(
			output.status.success(),
			"{}\n{}",
			String::from_utf8_lossy(&output.stdout),
			String::from_utf8_lossy(&output.stderr)
		);
	});

	let mut command = Command::new("dotnet");
	command
		.arg(repository.join("runtime/target/test-cli/bin/HotPotato.Cli/release/hotpotato.dll"))
		.current_dir(repository);
	command
}

fn compile(repository: &Path, source: &Path, destination: &Path) {
	let output = compiler(repository)
		.arg("compile")
		.arg(source)
		.arg("--output")
		.arg(destination)
		.current_dir(repository)
		.output()
		.expect("Could not run Hot Potato compiler");

	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);
}

fn run(image: &Path, arguments: &[&str]) -> Output {
	Command::new(env!("CARGO_BIN_EXE_hotpotato-vm"))
		.arg(image)
		.args(arguments)
		.output()
		.expect("Could not run Hot Potato VM")
}

fn expect(image: &Path, arguments: &[&str], expected: &str) {
	let output = run(image, arguments);
	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);
	assert_eq!(String::from_utf8_lossy(&output.stdout).trim(), expected);
}

fn expect_fault(image: &Path, arguments: &[&str], expected: &str) {
	let output = run(image, arguments);
	assert_eq!(output.status.code(), Some(1));
	let error = String::from_utf8_lossy(&output.stderr);
	assert!(error.contains(expected), "Expected {expected}, got {error}");
}

#[test]
fn state_auto_properties_use_existing_state_and_debug_only_getters() {
	use hotpotato_vm::{
		Program,
		deployment::{Deployment, INVOKE, UPLOAD},
	};
	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = runtime.join("tests/fixtures/StateProperties.hp");
	let image = directory.0.join("StateProperties.hpbc");
	compile(repository, &source, &image);
	let bytes = fs::read(image).unwrap();
	let mut deployment = Deployment::default();
	deployment.handle(UPLOAD, bytes.clone()).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Count".to_vec())
			.unwrap(),
		b"5"
	);
	assert!(
		deployment
			.handle(INVOKE, b"Counter.Count".to_vec())
			.is_err()
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.ConfigurationCount".to_vec())
			.unwrap(),
		b"42"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Ready".to_vec())
			.unwrap(),
		b"true"
	);
	assert!(
		deployment
			.handle(INVOKE, b"CounterState.Secret".to_vec())
			.is_err()
	);
	assert!(
		deployment
			.handle(INVOKE, b"CounterState.Hidden".to_vec())
			.is_err()
	);
	assert!(
		deployment
			.handle(INVOKE, b"CounterState.Count\x006".to_vec())
			.is_err()
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Increment".to_vec())
			.unwrap(),
		b""
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Count".to_vec())
			.unwrap(),
		b"6"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.InternalValue".to_vec())
			.unwrap(),
		b"6"
	);
	deployment.handle(UPLOAD, bytes).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Count".to_vec())
			.unwrap(),
		b"6"
	);

	let project = directory.0.join("release-project");
	fs::create_dir_all(project.join("src")).unwrap();
	fs::write(
		project.join("hotpotato.toml"),
		format!(
			r#"
[project]
name = "properties"
version = "0.1.0"
sdk = "{}"
type = "application"
namespace = "Properties"
"#,
			include_str!("../../sdk/VERSION").trim()
		),
	)
	.unwrap();
	fs::copy(source, project.join("src/main.hp")).unwrap();

	let output = compiler(repository)
		.arg("build")
		.arg(&project)
		.args(["--configuration", "Debug"])
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);
	let debug = fs::read(project.join("build/debug/properties.hpbc")).unwrap();
	deployment.handle(UPLOAD, debug).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"Properties.CounterState.Count".to_vec())
			.unwrap(),
		b"5"
	);
	assert!(
		deployment
			.handle(INVOKE, b"Properties.Counter.Count".to_vec())
			.is_err()
	);

	let output = compiler(repository)
		.arg("build")
		.arg(&project)
		.args(["--configuration", "Release"])
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);
	let release = fs::read(project.join("build/release/properties.hpbc")).unwrap();
	let program = Program::load(&release).unwrap();
	assert!(program.is_release_application());
	assert!(
		!program
			.functions()
			.any(|function| function.name().ends_with(".Count")
				|| function.name().ends_with(".Ready"))
	);
}

#[test]
fn ambiguous_private_state_names_are_not_invocable_by_an_unqualified_identity() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let project = &directory.0;
	fs::create_dir(project.join("src")).unwrap();
	fs::write(
		project.join("hotpotato.toml"),
		format!(
			r#"
[project]
name = "ambiguous"
version = "0.1.0"
sdk = "{}"
type = "application"
namespace = "Shared"
"#,
			include_str!("../../sdk/VERSION").trim()
		),
	)
	.unwrap();
	fs::write(
		project.join("src/Main.hp"),
		r#"
import Core.Components;
class Root : StatelessComponent {
    protected override List<ComponentDescription> DescribeChildren() {
        return [new First(), new Second()];
    }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	for (description, count) in [("First", 1), ("Second", 2)] {
		fs::write(
			project.join(format!("src/{description}.hp")),
			format!(
				r#"
import Core.Components;
public class {description} : StatefulComponent<State> {{}}
class State : ComponentState<{description}, void> {{
    public u32 Count {{ get; }} = {count};
}}
"#
			),
		)
		.unwrap();
	}
	let output = compiler(repository)
		.arg("build")
		.arg(project)
		.args(["--configuration", "Debug"])
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);
	let mut deployment = Deployment::default();
	deployment
		.handle(
			UPLOAD,
			fs::read(project.join("build/debug/ambiguous.hpbc")).unwrap(),
		)
		.unwrap();
	let error = deployment
		.handle(INVOKE, b"Shared.State.Count".to_vec())
		.unwrap_err();
	assert!(format!("{error:?}").contains("ambiguous function 'Shared.State.Count'"));
}

#[test]
fn structured_named_invocation_formats_live_owned_results() {
	use hotpotato_vm::{
		Program,
		deployment::{Deployment, INVOKE, UPLOAD},
		invoke_local,
	};

	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = runtime.join("tests/fixtures/DebugResults.hp");
	let image = directory.0.join("DebugResults.hpbc");
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let cases = [
		("ReadSample", "Sample { Number: -7, Active: true }"),
		("ReadText", "\"Hello\\n\\\"world\\\" \u{e4}\""),
		(
			"ReadList",
			"[Sample { Number: -7, Active: true }, Sample { Number: 42, Active: false }]",
		),
		(
			"ReadPacket\x001",
			"Ok(Packet { Name: \"hello\", Data: [7, 9], Value: Sample { Number: -7, Active: true } })",
		),
		("ReadPacket\x000", "Error(Unavailable)"),
		("ReadChoice\x001", "Both([12], \"text\", -3)"),
		("ReadChoice\x000", "Empty"),
		("ReadEmpty", "Wrapper { Nested: Empty {}, Value: 7 }"),
		("ReadVoid\x001", "Ok"),
		("ReadVoid\x000", "Error(Unavailable)"),
		("ReadArray", "[1, 42, 3]"),
		("ReadOwnedArray", r#"["one", "two"]"#),
		("ReadNestedArray", "[[1, 2], [3, 4]]"),
		("ReadEmptyArray", "[]"),
	];

	let mut deployment = Deployment::default();
	deployment.handle(UPLOAD, bytes.clone()).unwrap();
	for (request, expected) in cases {
		assert_eq!(invoke_local(&bytes, request).unwrap(), expected);
		let args = request.split('\0').collect::<Vec<_>>();
		expect(&image, &args, expected);
		for _ in 0..100 {
			assert_eq!(
				deployment
					.handle(INVOKE, request.as_bytes().to_vec())
					.unwrap(),
				expected.as_bytes()
			);
		}
	}

	for _ in 0..100 {
		assert_eq!(
			deployment
				.handle(INVOKE, b"RootState.Read\x001".to_vec())
				.unwrap(),
			cases[3].1.as_bytes()
		);
		assert_eq!(
			deployment
				.handle(INVOKE, b"RootState.Read\x000".to_vec())
				.unwrap(),
			cases[4].1.as_bytes()
		);
	}

	let mut malformed = bytes.clone();
	malformed.pop();
	assert!(Program::load(&malformed).is_err());

	let project = directory.0.join("release-project");
	fs::create_dir_all(project.join("src")).unwrap();
	fs::write(
		project.join("hotpotato.toml"),
		format!(
			r#"
[project]
name = "debugresults"
version = "0.1.0"
sdk = "{}"
type = "application"
namespace = "DebugResults"
"#,
			include_str!("../../sdk/VERSION").trim()
		),
	)
	.unwrap();
	fs::copy(&source, project.join("src/main.hp")).unwrap();
	let release = project.join("build/release/debugresults.hpbc");
	let output = compiler(repository)
		.arg("build")
		.arg(&project)
		.args(["--configuration", "Release"])
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);
	let release = fs::read(release).unwrap();
	assert!(!release.windows(4).any(|window| window == b"DBGR"));
	assert!(Program::load(&release).unwrap().is_release_application());
	deployment.handle(UPLOAD, release).unwrap();
	assert!(
		deployment
			.handle(INVOKE, b"DebugResults.ReadSample".to_vec())
			.is_err()
	);
}

#[test]
fn compiler_to_vm() {
	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let fibonacci = directory.0.join("Fibonacci.hpbc");
	compile(
		repository,
		&repository.join("examples/basics/Fibonacci.hp"),
		&fibonacci,
	);

	for (argument, expected) in [
		("0", "0"),
		("1", "1"),
		("10", "55"),
		("20", "6765"),
		("50", "12586269025"),
		("93", "12200160415121876738"),
	] {
		expect(&fibonacci, &["Fibonacci", argument], expected);
	}

	expect_fault(&fibonacci, &["Fibonacci", "94"], "integer overflow");

	let scalars = directory.0.join("Scalars.hpbc");
	compile(repository, &runtime.join("tests/Scalars.hp"), &scalars);
	expect(&scalars, &["Add", "2", "3"], "5");
	expect(&scalars, &["Difference", "3", "5"], "-2");
	expect(&scalars, &["Widen", "-128"], "-128");
	expect(&scalars, &["Narrow", "255"], "255");
	expect(&scalars, &["TwiceIncrement", "40"], "42");
	expect(&scalars, &["Countdown", "10"], "0");
	expect_fault(&scalars, &["Countdown", "65"], "call depth limit exceeded");
	expect(&scalars, &["Empty"], "");
	expect(&scalars, &["AfterEmpty"], "42");
	expect_fault(&scalars, &["Add", "255", "1"], "integer overflow");
	expect_fault(&scalars, &["Narrow", "256"], "checked conversion failed");
	expect_fault(&scalars, &["Divide", "10", "0"], "division by zero");

	// Compile a real stateful class, then invoke its methods against separate instances.
	let source = directory.0.join("Counter.hp");
	fs::write(
		&source,
		r#"
import Core.Components;
class Counter : StatefulComponent<CounterState> {}
class CounterState : ComponentState<Counter, void> {
	protected override List<ComponentDescription> DescribeChildren() { return []; }
	i32 count = 10;
	i32 step = 2;

	public i32 Tick() {
		AddStep();
		return count;
	}

	void AddStep() {
		count = count + step;
	}

	[Pure, ReadOnly]
	public i32 Read() {
		return count;
	}
}
"#,
	)
	.unwrap();
	let image = directory.0.join("Counter.hpbc");
	compile(repository, &source, &image);
	let bytes = fs::read(image).unwrap();
	let program = hotpotato_vm::Program::load(&bytes).unwrap();
	let layout = &program.component(0).expect("verified component index");
	assert_eq!(layout.name(), "Counter");
	let mut a = layout.allocate_state().unwrap();
	let mut b = layout.allocate_state().unwrap();
	assert_eq!(a, [10i32.to_le_bytes(), 2i32.to_le_bytes()].concat());
	let tick = program
		.functions()
		.position(|function| function.name() == "CounterState.Tick")
		.unwrap();
	let read = program
		.functions()
		.position(|function| function.name() == "CounterState.Read")
		.unwrap();
	let limits = hotpotato_vm::ExecutionLimits::default();
	assert_eq!(
		hotpotato_vm::execute_component(&program, 0, tick, &mut a, &[], limits),
		Ok(Some(12))
	);
	assert_eq!(
		hotpotato_vm::execute_component(&program, 0, tick, &mut a, &[], limits),
		Ok(Some(14))
	);
	assert_eq!(
		hotpotato_vm::execute_component(&program, 0, read, &mut b, &[], limits),
		Ok(Some(10))
	);
	assert_eq!(
		hotpotato_vm::execute_component(&program, 0, tick, &mut b, &[], limits),
		Ok(Some(12))
	);

	// Inserting an unrelated function changes image indices, not component identity.
	let reordered_source = directory.0.join("Reordered.hp");
	let original = fs::read_to_string(&source).unwrap();
	fs::write(
		&reordered_source,
		original.replace(
			"class Counter : StatefulComponent",
			"i32 Unrelated() { return 42; }\nclass Counter : StatefulComponent",
		),
	)
	.unwrap();
	let reordered_image = directory.0.join("Reordered.hpbc");
	compile(repository, &reordered_source, &reordered_image);
	let reordered_bytes = fs::read(reordered_image).unwrap();
	let reordered = hotpotato_vm::Program::load(&reordered_bytes).unwrap();
	assert_eq!(
		program
			.component(0)
			.expect("verified component index")
			.code_identity(),
		reordered
			.component(0)
			.expect("verified component index")
			.code_identity()
	);
	let new_tick = reordered.remap_component_method(&program, tick).unwrap();
	assert_ne!(new_tick, tick);
	assert_eq!(
		hotpotato_vm::execute_component(&reordered, 0, new_tick, &mut a, &[], limits),
		Ok(Some(16))
	);

	let changed_source = directory.0.join("Changed.hp");
	fs::write(
		&changed_source,
		original.replace("count = count + step;", "count = count - step;"),
	)
	.unwrap();
	let changed_image = directory.0.join("Changed.hpbc");
	compile(repository, &changed_source, &changed_image);
	let changed_bytes = fs::read(changed_image).unwrap();
	let changed = hotpotato_vm::Program::load(&changed_bytes).unwrap();
	assert_ne!(
		program
			.component(0)
			.expect("verified component index")
			.code_identity(),
		changed
			.component(0)
			.expect("verified component index")
			.code_identity()
	);
	assert_eq!(changed.remap_component_method(&program, tick), None);
}

#[test]
fn generated_sdk_native_call() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	use hotpotato_vm::{ExecutionLimits, NativeBinding, Program, ScalarType, execute};

	fn leading_zero_count(
		_: Option<&mut hotpotato_vm::NativeContext<'_>>,
		arguments: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = u64::from((arguments[0] as u32).leading_zeros());
		Ok(())
	}
	fn wrong_result(
		_: Option<&mut hotpotato_vm::NativeContext<'_>>,
		_: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = u64::MAX;
		Ok(())
	}

	const BINDING: NativeBinding = NativeBinding {
		name: "Test.Native.ScalarCount",
		parameters: &[ScalarType::U32],
		return_layout: &[ScalarType::U32],
		contextual: false,
		effects: 5,
		invoke: hotpotato_vm::NativeInvoke::Direct(leading_zero_count),
	};
	const OTHER: NativeBinding = NativeBinding {
		name: "Other",
		..BINDING
	};
	static REORDERED: &[NativeBinding] = &[OTHER, BINDING];
	static WRONG_SIGNATURE: &[NativeBinding] = &[NativeBinding {
		return_layout: &[ScalarType::U64],
		..BINDING
	}];
	static WRONG_EFFECTS: &[NativeBinding] = &[NativeBinding {
		effects: 8,
		..BINDING
	}];
	static WRONG_RESULT: &[NativeBinding] = &[NativeBinding {
		invoke: hotpotato_vm::NativeInvoke::Direct(wrong_result),
		..BINDING
	}];
	static DUPLICATE: &[NativeBinding] = &[BINDING, BINDING];

	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Native.hp");
	fs::write(
		&source,
		"import Test.Native; import Core.Components; class Root : StatelessComponent { protected override List<ComponentDescription> DescribeChildren() { return []; } } [EntryPoint] public ComponentDescription Start() { return new Root(); } public u32 Count(u32 value) { return ScalarCount(value); }",
	)
	.unwrap();
	let image = directory.0.join("Native.hpbc");
	compile(repository, &source, &image);

	let bytes = fs::read(image).unwrap();
	for registry in [&[][..], WRONG_SIGNATURE, WRONG_EFFECTS, DUPLICATE] {
		assert!(Program::load_with_bindings(&bytes, registry).is_err());
	}
	let program = Program::load_with_bindings(&bytes, REORDERED).unwrap();
	let index = program
		.functions()
		.position(|function| function.name() == "Count")
		.unwrap();
	for (input, expected) in [(0, 32), (1, 31), (2147483648, 0)] {
		assert_eq!(
			execute(&program, index, &[input], ExecutionLimits::default()),
			Ok(Some(expected))
		);
	}
	let wrong = Program::load_with_bindings(&bytes, WRONG_RESULT).unwrap();
	assert_eq!(
		execute(&wrong, index, &[1], ExecutionLimits::default())
			.unwrap_err()
			.message,
		"invalid native return value"
	);

	let mut deployment = Deployment::with_target_bindings(&[BINDING], None).unwrap();
	assert!(deployment.handle(UPLOAD, bytes.clone()).is_ok());
	assert_eq!(
		deployment
			.handle(
				INVOKE,
				b"Count\0"
					.iter()
					.copied()
					.chain(b"1".iter().copied())
					.collect()
			)
			.unwrap(),
		b"31"
	);
	let mut invalid = bytes.clone();
	let offset = invalid
		.windows(b"Test.Native.ScalarCount".len())
		.position(|name| name == b"Test.Native.ScalarCount")
		.unwrap();
	invalid[offset] = b'X';
	assert!(deployment.handle(UPLOAD, invalid.clone()).is_err());

	static TARGET: &[NativeBinding] = &[
		BINDING,
		NativeBinding {
			name: "Xest.Native.ScalarCount",
			..BINDING
		},
	];
	static CORE_DUPLICATE: &[NativeBinding] = &[NativeBinding {
		name: "Core.Timers.Timer.Tick",
		..BINDING
	}];
	assert!(Deployment::with_target_bindings(CORE_DUPLICATE, None).is_err());

	let mut targeted = Deployment::with_target_bindings(TARGET, None).unwrap();
	use hotpotato_vm::deployment::{PATCH, PING, RESTART};
	use sha2::{Digest, Sha256};

	let core_capabilities = deployment.handle(PING, vec![]).unwrap();
	let target_capabilities = targeted.handle(PING, vec![]).unwrap();
	for (capabilities, expected) in [(&core_capabilities, false), (&target_capabilities, true)] {
		assert_eq!(
			capabilities
				.windows(TARGET[1].name.len())
				.any(|name| name == TARGET[1].name.as_bytes()),
			expected
		);
		assert!(
			capabilities
				.windows(BINDING.name.len())
				.any(|name| name == BINDING.name.as_bytes())
		);
	}

	targeted.handle(UPLOAD, invalid.clone()).unwrap();
	assert_eq!(
		targeted
			.handle(
				INVOKE,
				b"Count\0"
					.iter()
					.copied()
					.chain(b"1".iter().copied())
					.collect()
			)
			.unwrap(),
		b"31"
	);
	targeted.handle(RESTART, bytes.clone()).unwrap();
	let mut delta = vec![1];
	delta.extend_from_slice(&Sha256::digest(&bytes));
	delta.extend_from_slice(&Sha256::digest(&invalid));
	delta.extend_from_slice(&(invalid.len() as u16).to_le_bytes());
	delta.push(1);
	delta.extend_from_slice(&(invalid.len() as u16).to_le_bytes());
	delta.extend_from_slice(&invalid);
	assert!(deployment.handle(PATCH, delta.clone()).is_err());
	targeted.handle(PATCH, delta).unwrap();
	assert_eq!(
		targeted
			.handle(
				INVOKE,
				b"Count\0"
					.iter()
					.copied()
					.chain(b"1".iter().copied())
					.collect()
			)
			.unwrap(),
		b"31"
	);
	assert_eq!(
		deployment
			.handle(
				INVOKE,
				b"Count\0"
					.iter()
					.copied()
					.chain(b"1".iter().copied())
					.collect()
			)
			.unwrap(),
		b"31"
	);
}

#[test]
fn sdk_generic_leading_zero_count_and_fixed_width_bit_operations() {
	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Bits.hp");
	let image = directory.0.join("Bits.hpbc");
	let mut program = String::from("import Core.Bits; import Core.Math;\n");
	for ty in ["i8", "i16", "i32", "i64", "u8", "u16", "u32", "u64"] {
		program.push_str(&format!(
			"public u32 Count{ty}({ty} value) {{ return LeadingZeroCount(value); }}\n"
		));
	}
	program.push_str("public u8 Shift(u8 value, u32 count) { return value << count; }\n");
	program.push_str("public i8 Signed(i8 value, u32 count) { return value >> count; }\n");
	program.push_str("public u8 Mask(u8 value) { return ~value & <u8>0x0f; }\n");
	program.push_str(
		r#"
struct OwnedNumber : IAddition<OwnedNumber> {
	public u32 Number;
	public string Tag;
	public static OwnedNumber operator +(borrow OwnedNumber left, borrow OwnedNumber right) {
		return new OwnedNumber { Number = left.Number + right.Number, Tag = left.Tag.Clone() };
	}
}

T Add<T>(borrow T a, borrow T b) where T: IAddition<T> { return a + b; }

public u32 OwnedAddition() {
	var a = new OwnedNumber { Number = 20, Tag = "A" };
	var b = new OwnedNumber { Number = 22, Tag = "B" };
	var sum = Add(a, b);
	if (a.Tag.ByteLength != 1 || b.Tag.ByteLength != 1 || sum.Tag.ByteLength != 1) return 0;
	return sum.Number;
}
"#,
	);

	fs::write(&source, program).unwrap();
	compile(repository, &source, &image);

	for (ty, width) in [
		("i8", 8),
		("u8", 8),
		("i16", 16),
		("u16", 16),
		("i32", 32),
		("u32", 32),
		("i64", 64),
		("u64", 64),
	] {
		let name = format!("Count{ty}");
		expect(&image, &[&name, "0"], &width.to_string());
		expect(&image, &[&name, "1"], &(width - 1).to_string());
		if ty.starts_with('i') {
			expect(&image, &[&name, "-1"], "0");
			expect(
				&image,
				&[&name, &((1u64 << (width - 1)) - 1).to_string()],
				"1",
			);
		} else {
			expect(&image, &[&name, &(1u64 << (width - 1)).to_string()], "0");
		}
	}
	expect(&image, &["Shift", "255", "1"], "254");
	expect(&image, &["Signed", "-128", "1"], "-64");
	expect(&image, &["Mask", "240"], "15");
	expect(&image, &["OwnedAddition"], "42");
	expect_fault(&image, &["Shift", "1", "8"], "shift count out of range");
}

#[test]
fn fixed_arrays_specialize_const_lengths_and_index_inline_storage() {
	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Arrays.hp");
	let image = directory.0.join("Arrays.hpbc");
	fs::write(
		&source,
		r#"
struct Pair { public u16 Value; public u8 Tag; }

T At<T, N>(borrow T[N] values, u32 index) where T: copyable where N: const u32 {
	return values[index];
}

public u32 Answer(u32 index) {
	Pair[3] values;
	values[index].Value = 42;
	values[index].Tag = 7;
	var selected = At(values, index);
	if (selected.Tag != 7) return 0;
	return selected.Value;
}

public u32 Nested(u32 index) {
	u32[2][2] matrix = [[1, 2], [3, 4]];
	matrix[index][1] = 42;
	return matrix[index][1];
}

u32 Edit(u32 index) {
	u32[3] values = [1, 2, 3];
	values[index] = 42;
	return values[index];
}

const u32 Constant = Edit(1);
public u32 ConstantAnswer() { return Constant; }

T Take<T, N>(move T[N] values) where N: const u32 { return move values[0]; }

public u32 GenericTake() {
	string[2] data = ["one", "two"];
	var first = Take(move data);
	return first.ByteLength;
}

public u32 MoveReplace() {
	string[2] values = ["one", "two"];
	var first = move values[0];
	values[0] = "new";
	var both = move values;
	return first.ByteLength + both[0].ByteLength + both[1].ByteLength;
}

public u32 BorrowText(u32 index) {
	string[2] values = ["one", "longer"];
	return values[index].ByteLength;
}

public u32 BorrowList(u32 index) {
	List<u8>[2] lists = [new List<u8>(), new List<u8>()];
	lists[index].Add(42);
	return lists[index].Length;
}
"#,
	)
	.unwrap();
	compile(repository, &source, &image);

	for index in ["0", "1", "2"] {
		expect(&image, &["Answer", index], "42");
	}
	expect(&image, &["Nested", "1"], "42");
	expect(&image, &["ConstantAnswer"], "42");
	expect(&image, &["MoveReplace"], "9");
	expect(&image, &["GenericTake"], "3");
	expect(&image, &["BorrowText", "1"], "6");
	expect(&image, &["BorrowList", "1"], "1");
	expect_fault(
		&image,
		&["BorrowText", "2"],
		"fixed array index out of bounds",
	);
	expect_fault(&image, &["Answer", "3"], "fixed array index out of bounds");
}

#[test]
fn application_entry_point_activates_and_retains_root_state() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, RESTART, UPLOAD};
	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Root.hp");
	let image = directory.0.join("Root.hpbc");
	let original = r#"
import Core.Components;

class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, void> {
	protected override List<ComponentDescription> DescribeChildren() { return []; }
	i32 count = 10;

	public i32 Tick() {
		count++;
		return count;
	}

	i32 Internal() {
		return count;
	}
}

[EntryPoint]
public ComponentDescription Start() {
	return Create(true);
}

[Pure]
ComponentDescription Create(bool choose) {
	if (choose) {
		return new Root();
	}
	return new Root();
}
"#;
	let mut deployment = Deployment::default();
	let upload = |deployment: &mut Deployment, text: &str| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		deployment.handle(UPLOAD, fs::read(&image).unwrap())
	};
	upload(&mut deployment, original).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"11"
	);
	assert!(
		deployment
			.handle(INVOKE, b"RootState.Internal".to_vec())
			.is_err()
	);
	assert!(deployment.handle(INVOKE, b"Start".to_vec()).is_err());

	let reordered = original.replace(
		"class Root : StatefulComponent",
		"i32 Unrelated() { return 42; }\nclass Root : StatefulComponent",
	);
	upload(&mut deployment, &reordered).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"12"
	);

	// The exact same image must reset state when explicitly restarted.
	deployment
		.handle(RESTART, fs::read(&image).unwrap())
		.unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"11"
	);

	let changed = original.replace("count++;", "count = count + 2;");
	upload(&mut deployment, &changed).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"13"
	);

	let fault = changed.replace("return Create(true);", "return Create(Divide(0) == 1);")
		+ "\ni32 Divide(i32 value) { return 1 / value; }";
	assert!(upload(&mut deployment, &fault).is_err());
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"15"
	);

	assert!(
		deployment
			.handle(RESTART, fs::read(&image).unwrap())
			.is_err()
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"17"
	);

	let crashing = original.replace("return count;", "return count / Divide(count);")
		+ "\ni32 Divide(i32 value) { return value - value; }";
	upload(&mut deployment, &crashing).unwrap();
	assert!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.is_err()
	);
	assert!(
		deployment
			.take_application_fault()
			.unwrap()
			.contains("division by zero")
	);
	assert!(deployment.take_application_fault().is_none());
	assert!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.is_err()
	);

	let project = directory.0.join("release-project");
	fs::create_dir_all(project.join("src")).unwrap();
	fs::write(
		project.join("hotpotato.toml"),
		format!(
			r#"
[project]
name = "rootapp"
version = "0.1.0"
sdk = "{}"
type = "application"
namespace = "RootApp"
"#,
			include_str!("../../sdk/VERSION").trim()
		),
	)
	.unwrap();
	fs::write(
		project.join("src/main.hp"),
		original.replace("class Root", "public class Root"),
	)
	.unwrap();
	let build = compiler(repository)
		.arg("build")
		.arg(&project)
		.args(["--configuration", "Release"])
		.output()
		.unwrap();
	assert!(
		build.status.success(),
		"{}",
		String::from_utf8_lossy(&build.stderr)
	);
	let release = fs::read(project.join("build/release/rootapp.hpbc")).unwrap();
	let program = hotpotato_vm::Program::load(&release).unwrap();
	assert!(program.is_release_application());
	assert!(
		!program
			.functions()
			.any(|function| function.is_debug_callable())
	);
	deployment.handle(UPLOAD, release).unwrap();
	assert!(
		deployment
			.handle(INVOKE, b"RootApp.RootState.Tick".to_vec())
			.is_err()
	);
}

#[test]
fn typed_timer_callbacks_dispatch_and_rebind() {
	use core::num::NonZeroU64;
	use hotpotato_vm::scheduler::{EventKey, Handler, PayloadAccess, TimerSpec};
	use hotpotato_vm::{
		ExecutionLimits, Program,
		application::{ApplicationLimits, VmApplication},
	};

	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("TimerRoot.hp");
	let image = directory.0.join("TimerRoot.hpbc");
	let original = r#"
import Core.Components;
import Core.Timers;

class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, void> {
	protected override List<ComponentDescription> DescribeChildren() { return []; }
	u64 ticks = 0;
	u64 last = 0;

	void OnTick(TimerTick tick) {
		ticks++;
		last = tick.Deadline;
	}

	public u64 Read() {
		return ticks * 1000 + last;
	}
}

[EntryPoint]
public ComponentDescription Start() {
	return new Root();
}
"#;
	fs::write(&source, original).unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let callback = program
		.functions()
		.position(|f| f.name() == "RootState.OnTick")
		.unwrap();
	let read = program
		.functions()
		.position(|f| f.name() == "RootState.Read")
		.unwrap();
	let mut application = VmApplication::new(ApplicationLimits {
		event_handlers: 4,
		event_sources: 0,
		event_subscriptions: 0,
		native_jobs: 0,
		timers: 2,
		components: 16,
		component_depth: 8,
		objects: 8,
		object_bytes: 64,
		execution: ExecutionLimits::default(),
	})
	.unwrap();
	application.activate(&program).unwrap();
	let owner = application.root().unwrap().id;
	application
		.schedule_timer(
			&program,
			TimerSpec {
				source: EventKey {
					component: owner,
					event: 0,
				},
				deadline: 10,
				period: NonZeroU64::new(10),
				handlers: vec![Handler {
					component: owner,
					function: callback,
					rank: 0,
					access: PayloadAccess::Read,
				}],
				coalescing: false,
			},
		)
		.unwrap();

	assert_eq!(application.next_deadline(), Some(10));
	assert!(!application.service(&program, 9, |_| {}).unwrap());
	assert!(application.service(&program, 10, |_| {}).unwrap());
	assert_eq!(
		application.invoke_component(&program, read, &[]),
		Ok(Some(1010))
	);

	let reordered = original.replace(
		"class Root : StatefulComponent",
		"i32 Unrelated() { return 42; }\nclass Root : StatefulComponent",
	);
	fs::write(&source, reordered).unwrap();
	compile(repository, &source, &image);
	let replacement_bytes = fs::read(&image).unwrap();
	let replacement = Program::load(&replacement_bytes).unwrap();
	let new_read = replacement
		.functions()
		.position(|f| f.name() == "RootState.Read")
		.unwrap();
	let new_callback = replacement
		.functions()
		.position(|f| f.name() == "RootState.OnTick")
		.unwrap();
	assert_ne!(callback, new_callback);
	application.replace(&replacement, Some(&program)).unwrap();
	assert_eq!(application.root().unwrap().id, owner);
	assert_eq!(application.next_deadline(), Some(20));
	assert!(application.service(&replacement, 20, |_| {}).unwrap());
	assert_eq!(
		application.invoke_component(&replacement, new_read, &[]),
		Ok(Some(2020))
	);
}

#[test]
fn nested_inline_structs_execute() {
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let image = directory.0.join("InlineStructs.hpbc");
	compile(
		repository,
		&repository.join("examples/generics/InlineStructs.hp"),
		&image,
	);
	expect(&image, &["Answer"], "42");
}

#[test]
fn typed_result_success_and_failure_execute() {
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Division.hp");
	let original =
		fs::read_to_string(repository.join("examples/errors/CheckedDivision.hp")).unwrap();
	fs::write(&source, format!("{original}\npublic u32 Answer() {{ return OrZero(DivideTwice(100, 2, 5)); }}\npublic u32 Failure() {{ return OrZero(DivideTwice(100, 0, 5)); }}")).unwrap();
	let image = directory.0.join("Division.hpbc");
	compile(repository, &source, &image);
	expect(&image, &["Answer"], "10");
	expect(&image, &["Failure"], "0");
}

#[test]
fn source_initializer_runs_once_and_reports_typed_failure() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, PING, RESTART, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Root.hp");
	let image = directory.0.join("Root.hpbc");
	let original = r#"
import Core.Components;

enum InitError { Unavailable, InvalidConfiguration }

class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, InitError> {
	protected override List<ComponentDescription> DescribeChildren() { return []; }
	u32 count = 0;

	public override Result<void, InitError> Initialize() {
		count = 10;
		return Ok();
	}

	public u32 Tick() {
		count++;
		return count;
	}
}

[EntryPoint]
public ComponentDescription Start() {
	return new Root();
}
"#;
	let mut deployment = Deployment::default();
	let upload = |deployment: &mut Deployment, text: &str| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		deployment.handle(UPLOAD, fs::read(&image).unwrap())
	};
	upload(&mut deployment, original).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"11"
	);
	let unrelated = original.replace(
		"class Root : StatefulComponent",
		"i32 Unrelated() { return 42; }\nclass Root : StatefulComponent",
	);
	upload(&mut deployment, &unrelated).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"12"
	);

	let replacement = original.replace("count = 10;", "count = 20;");
	upload(&mut deployment, &replacement).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"13"
	);

	deployment
		.handle(RESTART, fs::read(&image).unwrap())
		.unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"21"
	);

	let failed = original.replace(
		"return Ok();",
		"return Error(InitError.InvalidConfiguration);",
	);
	upload(&mut deployment, &failed).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"22"
	);
	assert!(
		deployment
			.handle(RESTART, fs::read(&image).unwrap())
			.is_err()
	);
	assert!(
		deployment
			.take_application_fault()
			.unwrap()
			.contains("InitError.InvalidConfiguration")
	);
	assert!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.is_err()
	);
	assert!(deployment.handle(PING, vec![]).is_ok());

	let infallible = original
		.replace("Result<void, InitError>", "Result<void, void>")
		.replace(
			"ComponentState<Root, InitError>",
			"ComponentState<Root, void>",
		);
	upload(&mut deployment, &infallible).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"11"
	);

	let inherited = r#"
import Core.Components;
abstract class Base<E> : ComponentState<Root, E> {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    public virtual u32 Value() { return 1; }
    public u32 Double() { return Value() * 2; }
}
class Root : StatefulComponent<RootState> {}
class RootState : Base<void> {
    public override u32 Value() { return 21; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#;
	assert!(upload(&mut deployment, inherited).is_err());
	deployment
		.handle(RESTART, fs::read(&image).unwrap())
		.unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Double".to_vec())
			.unwrap(),
		b"42"
	);
}

#[test]
fn compatible_reload_updates_configuration_without_reinitializing_state() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, RESTART, RESTART_REQUIRED, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Config.hp");
	let image = directory.0.join("Config.hpbc");
	let original = r#"
import Core.Components;
class Root : StatefulComponent<State> { public u32 Step { get; init; } = 2; }
class State : ComponentState<Root, void> {
    u32 count = 10;
    u32 oldStep = 0;
    u32 changes = 0;
    protected override void OnConfigurationChanged(borrow Root previous) {
        oldStep = previous.Step;
        changes++;
        count = count + Description.Step;
    }
    public u32 Count() { return count; }
    public u32 OldStep() { return oldStep; }
    public u32 Changes() { return changes; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root { Step = 2 }; }
"#;
	let build = |text: &str| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		fs::read(&image).unwrap()
	};
	let mut deployment = Deployment::default();
	deployment.handle(UPLOAD, build(original)).unwrap();
	assert_eq!(
		deployment.handle(INVOKE, b"State.Count".to_vec()).unwrap(),
		b"10"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"State.Changes".to_vec())
			.unwrap(),
		b"0"
	);
	let changed = original.replace("Step = 2 };", "Step = 5 };");
	deployment.handle(UPLOAD, build(&changed)).unwrap();
	assert_eq!(
		deployment.handle(INVOKE, b"State.Count".to_vec()).unwrap(),
		b"15"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"State.OldStep".to_vec())
			.unwrap(),
		b"2"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"State.Changes".to_vec())
			.unwrap(),
		b"1"
	);
	deployment.handle(UPLOAD, build(&changed)).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"State.Changes".to_vec())
			.unwrap(),
		b"1"
	);
	let incompatible = changed.replace("u32 count = 10;", "u32 spare = 0; u32 count = 10;");
	assert_eq!(
		deployment
			.handle(UPLOAD, build(&incompatible))
			.unwrap_err()
			.status(),
		RESTART_REQUIRED
	);
	assert_eq!(
		deployment.handle(INVOKE, b"State.Count".to_vec()).unwrap(),
		b"15"
	);
	deployment.handle(RESTART, build(&incompatible)).unwrap();
	assert_eq!(
		deployment.handle(INVOKE, b"State.Count".to_vec()).unwrap(),
		b"10"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"State.Changes".to_vec())
			.unwrap(),
		b"0"
	);
}

#[test]
fn source_timer_runs_without_host_invocation_and_reloads() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, RESTART, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Timer.hp");
	let image = directory.0.join("Timer.hpbc");
	let original = fs::read_to_string(repository.join("examples/device/Timer.hp")).unwrap();
	let upload = |deployment: &mut Deployment, text: &str, now| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		deployment
			.handle_at(UPLOAD, fs::read(&image).unwrap(), now)
			.unwrap();
	};
	let mut deployment = Deployment::default();
	upload(&mut deployment, &original, 1000);
	assert_eq!(deployment.next_wake(1000), Some(1100));
	assert!(!deployment.service(1099, |_| {}).unwrap());
	assert!(deployment.service(1100, |_| {}).unwrap());
	assert!(deployment.service(1200, |_| {}).unwrap());
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Ticks".to_vec())
			.unwrap(),
		b"2"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Deadline".to_vec())
			.unwrap(),
		b"1200"
	);

	let unrelated = original.replace(
		"class Counter : StatefulComponent",
		"i32 Unrelated() { return 42; }\nclass Counter : StatefulComponent",
	);
	assert_ne!(original, unrelated);
	upload(&mut deployment, &unrelated, 1250);
	assert_eq!(deployment.next_wake(1250), Some(1300));
	assert!(deployment.service(1300, |_| {}).unwrap());
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Ticks".to_vec())
			.unwrap(),
		b"3"
	);

	let replacement = original
		.replace("StartPeriodic(100)", "StartPeriodic(200)")
		.replace("Ticks++;", "Ticks = Ticks + 2;");
	upload(&mut deployment, &replacement, 1350);
	assert_eq!(deployment.next_wake(1350), Some(1400));
	assert!(deployment.service(1400, |_| {}).unwrap());
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Ticks".to_vec())
			.unwrap(),
		b"5"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Deadline".to_vec())
			.unwrap(),
		b"1400"
	);
	deployment
		.handle_at(RESTART, fs::read(&image).unwrap(), 1450)
		.unwrap();
	assert_eq!(deployment.next_wake(1450), Some(1650));
	assert!(deployment.service(1650, |_| {}).unwrap());
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Ticks".to_vec())
			.unwrap(),
		b"2"
	);
	assert!(deployment.service(2250, |_| {}).unwrap());
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Ticks".to_vec())
			.unwrap(),
		b"4"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"CounterState.Deadline".to_vec())
			.unwrap(),
		b"2250"
	);

	let invalid = original.replace("StartPeriodic(100)", "StartPeriodic(0)");
	fs::write(&source, invalid).unwrap();
	compile(repository, &source, &image);
	assert!(
		deployment
			.handle_at(RESTART, fs::read(&image).unwrap(), 2300)
			.is_err()
	);
	assert!(
		deployment
			.take_application_fault()
			.unwrap()
			.contains("TimerError.InvalidDuration")
	);
	assert_eq!(deployment.next_wake(2300), None);
}

#[test]
fn one_shot_tick_rearms_the_same_component_resource() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let image = directory.0.join("DelayTimer.hpbc");
	compile(
		repository,
		&repository.join("examples/device/DelayTimer.hp"),
		&image,
	);
	let mut deployment = Deployment::default();
	deployment
		.handle_at(UPLOAD, fs::read(image).unwrap(), 1000)
		.unwrap();
	for i in 0..40 {
		let now = 1110 + i * 110;
		assert_eq!(deployment.next_wake(now), Some(now - 10));
		assert!(deployment.service(now, |_| {}).unwrap());
	}
	assert_eq!(
		deployment
			.handle(INVOKE, b"DelayCounterState.Ticks".to_vec())
			.unwrap(),
		b"40"
	);
}

#[test]
fn source_lists_execute_moves_borrows_and_scope_cleanup() {
	use hotpotato_vm::{ExecutionLimits, Program, ScalarType, execute_list};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Lists.hp");
	let image = directory.0.join("Lists.hpbc");
	let fibonacci =
		fs::read_to_string(repository.join("examples/collections/FibonacciList.hp")).unwrap();
	let program_source = format!(
		r#"{fibonacci}
List<u32> Create() {{
    var values = new List<u32>();
    values.Add(10);
    return move values;
}}
u32 Read(borrow List<u32> values) {{ return values[0]; }}
void Push(borrow mutable List<u32> values) {{ values.Add(32); }}
public u32 Answer() {{
    var values = Create();
    Push(borrow mutable values);
    return Read(borrow values) + values[1];
}}
public u32 Loop() {{
    u32 total = 0;
    for (u32 i = 0; i < 100; i++) {{
        var values = new List<u32>();
        values.Add(i);
        total = total + values[0];
    }}
    return total;
}}
"#
	);
	fs::write(&source, program_source).unwrap();
	compile(repository, &source, &image);
	expect(&image, &["Answer"], "42");
	expect(&image, &["Loop"], "4950");
	let bytes = fs::read(image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let function = program
		.functions()
		.position(|function| function.name() == "FirstTwenty")
		.unwrap();
	let values = execute_list(
		&program,
		function,
		&[],
		ExecutionLimits::default(),
		&[ScalarType::U64],
	)
	.unwrap();
	assert_eq!(
		values,
		[
			0, 1, 1, 2, 3, 5, 8, 13, 21, 34, 55, 89, 144, 233, 377, 610, 987, 1597, 2584, 4181
		]
	);
}

#[test]
fn source_component_descriptions_build_and_reconcile_live_children() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Tree.hp");
	let image = directory.0.join("Tree.hpbc");
	let original = r#"
import Core.Components;
import Core.Timers;

class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, void> {
    protected override List<ComponentDescription> DescribeChildren() {
        return [new Child(), new Leaf()];
    }

    public u32 Value() { return 7; }
}

class Child : StatefulComponent<ChildState> {}
class ChildState : ComponentState<Child, TimerError> {
    u32 ticks = 0;

    public override Result<void, TimerError> Initialize() {
        var timer = try Timer.Create();
        try timer.Tick.Subscribe(OnTick);
        try timer.StartPeriodic(100);
        return Ok();
    }

    protected override List<ComponentDescription> DescribeChildren() { return []; }

    void OnTick(TimerTick tick) { ticks++; }

    public u32 Ticks() { return ticks; }
}

class Leaf : StatelessComponent {
    protected override List<ComponentDescription> DescribeChildren() { return []; }

    public u32 Read() { return 42; }
}

[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#;
	let mut deployment = Deployment::default();
	let upload = |deployment: &mut Deployment, text: &str, now| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		deployment
			.handle_at(UPLOAD, fs::read(&image).unwrap(), now)
			.unwrap();
	};
	upload(&mut deployment, original, 0);
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Ticks".to_vec())
			.unwrap(),
		b"0"
	);
	assert_eq!(
		deployment.handle(INVOKE, b"Leaf.Read".to_vec()).unwrap(),
		b"42"
	);
	deployment.service(100, |_| {}).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Ticks".to_vec())
			.unwrap(),
		b"1"
	);

	let parent_changed = original.replace("return 7;", "return 8;");
	upload(&mut deployment, &parent_changed, 110);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Value".to_vec())
			.unwrap(),
		b"8"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Ticks".to_vec())
			.unwrap(),
		b"1"
	);
	deployment.service(200, |_| {}).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Ticks".to_vec())
			.unwrap(),
		b"2"
	);

	let child_changed = parent_changed.replace("ticks++;", "ticks = ticks + 2;");
	upload(&mut deployment, &child_changed, 210);
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Ticks".to_vec())
			.unwrap(),
		b"2"
	);
	deployment.service(300, |_| {}).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Ticks".to_vec())
			.unwrap(),
		b"4"
	);

	let child_failed = child_changed
		.replace("StartPeriodic(100)", "StartPeriodic(0)")
		.replace("new Child()", "new Child { Key = new ValueKey<u32>(1) }");
	upload(&mut deployment, &child_failed, 320);
	assert!(
		deployment
			.take_application_diagnostic()
			.unwrap()
			.contains("TimerError.InvalidDuration")
	);
	assert!(deployment.take_application_fault().is_none());
	assert!(
		deployment
			.handle(INVOKE, b"ChildState.Ticks".to_vec())
			.is_err()
	);
	assert_eq!(
		deployment.handle(INVOKE, b"Leaf.Read".to_vec()).unwrap(),
		b"42"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Value".to_vec())
			.unwrap(),
		b"8"
	);
}

#[test]
fn source_rebuild_requests_coalesce_and_update_the_tree_at_a_boundary() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Rebuild.hp");
	let image = directory.0.join("Rebuild.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;

class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, void> {
    bool showing = true;

    protected override List<ComponentDescription> DescribeChildren() {
        if (showing) { return [new Child()]; }
        return [];
    }

    public void Hide() { showing = false; }

    public void Rebuild() {
        RequestRebuild();
        RequestRebuild();
    }
}

class Child : StatelessComponent {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    public u32 Read() { return 42; }
    public void Rebuild() { RequestRebuild(); }
}

[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let mut deployment = Deployment::default();
	deployment
		.handle_at(UPLOAD, fs::read(&image).unwrap(), 0)
		.unwrap();
	assert_eq!(
		deployment.handle(INVOKE, b"Child.Read".to_vec()).unwrap(),
		b"42"
	);
	assert!(
		deployment
			.handle(INVOKE, b"Child.RequestRebuild".to_vec())
			.is_err()
	);
	deployment
		.handle(INVOKE, b"Child.Rebuild".to_vec())
		.unwrap();
	assert_eq!(deployment.next_wake(0), Some(0));
	assert!(deployment.service(0, |_| {}).unwrap());
	assert_eq!(
		deployment.handle(INVOKE, b"Child.Read".to_vec()).unwrap(),
		b"42"
	);
	deployment
		.handle(INVOKE, b"RootState.Hide".to_vec())
		.unwrap();
	assert_eq!(
		deployment.handle(INVOKE, b"Child.Read".to_vec()).unwrap(),
		b"42"
	);
	assert_eq!(deployment.next_wake(0), None);
	deployment
		.handle(INVOKE, b"RootState.Rebuild".to_vec())
		.unwrap();
	assert_eq!(deployment.next_wake(0), Some(0));
	assert_eq!(
		deployment.handle(INVOKE, b"Child.Read".to_vec()).unwrap(),
		b"42"
	);
	assert!(deployment.service(0, |_| {}).unwrap());
	assert!(deployment.handle(INVOKE, b"Child.Read".to_vec()).is_err());
	assert_eq!(deployment.next_wake(0), None);
}

#[test]
fn native_job_result_uses_typed_component_dispatch_and_obsolete_results_are_discarded() {
	use hotpotato_vm::{
		NativeBinding, NativeContext, Program, ScalarType,
		application::{ApplicationLimits, NativeJob, VmApplication},
		scheduler::{Admission, Handler, PayloadAccess},
	};
	fn add(
		_: Option<&mut NativeContext<'_>>,
		arguments: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = arguments[0] + 1;
		Ok(())
	}
	static BINDING: NativeBinding = NativeBinding {
		name: "Test.Increment",
		parameters: &[ScalarType::U32],
		return_layout: &[ScalarType::U32],
		contextual: false,
		effects: 8,
		invoke: hotpotato_vm::NativeInvoke::Direct(add),
	};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Job.hp");
	let image = directory.0.join("Job.hpbc");
	let original = r#"
import Core.Components;
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 value = 0;
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    void Complete(u32 result) { value = result; }
    public u32 Read() { return value; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#;
	fs::write(&source, original).unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits::default()).unwrap();
	application.activate(&program).unwrap();
	let root = application.root().unwrap().id;
	let complete = program
		.functions()
		.position(|f| f.name() == "State.Complete")
		.unwrap();
	let read = program
		.functions()
		.position(|f| f.name() == "State.Read")
		.unwrap();
	let handler = Handler {
		component: root,
		function: complete,
		rank: 0,
		access: PayloadAccess::Read,
	};
	let invalid_input = NativeJob::prepare(&BINDING, vec![u64::MAX], 10).unwrap_err();
	assert_eq!(invalid_input.payload, vec![u64::MAX]);
	let rejected = application
		.schedule_native_job(
			&program,
			root,
			0,
			NativeJob::prepare(&BINDING, vec![4], 10).unwrap(),
			vec![Handler {
				function: read,
				..handler
			}],
		)
		.unwrap_err();
	assert!(
		matches!(rejected.payload.execute(), Ok(hotpotato_vm::application::NativeJobResult::Inline(words)) if words == [5])
	);
	let job = application
		.schedule_native_job(
			&program,
			root,
			0,
			NativeJob::prepare(&BINDING, vec![41], 10).unwrap(),
			vec![handler],
		)
		.unwrap();
	let (active, task) = application.take_native_job().unwrap();
	assert_eq!(job, active);
	assert_eq!(
		application.invoke_component(&program, read, &[]).unwrap(),
		Some(0)
	);
	#[cfg(not(feature = "native-worker"))]
	let result = task.execute();
	#[cfg(feature = "native-worker")]
	let result = {
		use hotpotato_vm::worker::NativeWorker;
		use std::{
			thread,
			time::{Duration, Instant},
		};
		let mut worker = NativeWorker::spawn(NativeJob::execute).unwrap();
		worker.submit(active, task).unwrap();
		let deadline = Instant::now() + Duration::from_secs(2);
		loop {
			if let Some((id, outcome)) = worker.poll() {
				assert_eq!(id, active);
				break outcome.unwrap();
			}
			assert!(Instant::now() < deadline);
			thread::yield_now();
		}
	};
	assert_eq!(
		application
			.complete_native_job(&program, active, result, 0)
			.unwrap(),
		Admission::Queued
	);
	assert!(application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(
		application.invoke_component(&program, read, &[]).unwrap(),
		Some(42)
	);
	let obsolete = application
		.schedule_native_job(
			&program,
			root,
			0,
			NativeJob::prepare(&BINDING, vec![99], 10).unwrap(),
			vec![handler],
		)
		.unwrap();
	let (_, task) = application.take_native_job().unwrap();
	fs::write(
		&source,
		original.replace("value = result;", "value = result + 1;"),
	)
	.unwrap();
	compile(repository, &source, &image);
	let replacement_bytes = fs::read(&image).unwrap();
	let replacement = Program::load(&replacement_bytes).unwrap();
	application.replace(&replacement, Some(&program)).unwrap();
	assert!(
		application
			.complete_native_job(&replacement, obsolete, task.execute(), 0)
			.is_err()
	);
	assert!(!application.has_pending());
	let new_read = replacement
		.functions()
		.position(|f| f.name() == "State.Read")
		.unwrap();
	assert_eq!(
		application
			.invoke_component(&replacement, new_read, &[])
			.unwrap(),
		Some(42)
	);
	let new_owner = application.root().unwrap().id;
	assert_eq!(new_owner, root);
	let failed = application
		.schedule_native_job(
			&replacement,
			new_owner,
			0,
			NativeJob::prepare(&BINDING, vec![1], 10).unwrap(),
			vec![],
		)
		.unwrap();
	assert_eq!(application.take_native_job().unwrap().0, failed);
	assert_eq!(
		application
			.complete_native_job(&replacement, failed, Err("native job fault"), 0)
			.unwrap(),
		Admission::NoSubscribers
	);
	assert!(application.root().is_none());
}

#[test]
fn configuration_object_initializers_and_defaults_control_retained_component_state() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Configured.hp");
	let image = directory.0.join("Configured.hpbc");
	let original = r#"
import Core.Components;

class Root : StatefulComponent<RootState> {
    public u32 StartValue { get; init; } = 5;
}
class RootState : ComponentState<Root, void> {
    u32 count = 0;
    public override Result<void, void> Initialize() {
        count = Description.StartValue;
        return Ok();
    }
    protected override List<ComponentDescription> DescribeChildren() {
        return [new Child { Value = Description.StartValue }];
    }
    public u32 Tick() { count++; return count; }
}
class Child : StatefulComponent<ChildState> {
    public u32 Value { get; init; } = 3;
}
class ChildState : ComponentState<Child, void> {
    u32 count = 0;
    public override Result<void, void> Initialize() {
        count = Description.Value;
        return Ok();
    }
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    public u32 Tick() { count++; return count; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root { StartValue = 7 }; }
"#;
	let mut deployment = Deployment::default();
	let upload = |deployment: &mut Deployment, text: &str| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		deployment
			.handle(UPLOAD, fs::read(&image).unwrap())
			.unwrap();
	};
	upload(&mut deployment, original);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"8"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Tick".to_vec())
			.unwrap(),
		b"8"
	);
	let unrelated = original.replace(
		"class Root : StatefulComponent",
		"u32 Unrelated() { return 42; }\nclass Root : StatefulComponent",
	);
	upload(&mut deployment, &unrelated);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"9"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Tick".to_vec())
			.unwrap(),
		b"9"
	);
	let changed = unrelated.replace("StartValue = 7", "StartValue = 11");
	upload(&mut deployment, &changed);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"10"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Tick".to_vec())
			.unwrap(),
		b"10"
	);
	let defaults = changed.replace("new Root { StartValue = 11 }", "new Root()");
	upload(&mut deployment, &defaults);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Tick".to_vec())
			.unwrap(),
		b"11"
	);
	assert_eq!(
		deployment
			.handle(INVOKE, b"ChildState.Tick".to_vec())
			.unwrap(),
		b"11"
	);
}

#[test]
fn configuration_constructor_arguments_and_object_initializers_share_one_packed_description() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Constructor.hp");
	let image = directory.0.join("Constructor.hpbc");
	let original = r#"
import Core.Components;

class Root : StatefulComponent<RootState> {
    public u32 StartValue { get; init; }
    public u32 Extra { get; init; } = 4;
    public Root(u32 value, {u32 offset = 1}) {
        if (value > 0) { this.StartValue = value + offset; }
        else { this.StartValue = 1; }
    }
}
class RootState : ComponentState<Root, void> {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    public u32 Total() { return Description.StartValue + Description.Extra; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(5, offset: 2) { Extra = 9 }; }
"#;
	let mut deployment = Deployment::default();
	let upload = |deployment: &mut Deployment, text: &str| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		deployment
			.handle(UPLOAD, fs::read(&image).unwrap())
			.unwrap();
	};
	upload(&mut deployment, original);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Total".to_vec())
			.unwrap(),
		b"16"
	);
	let defaults = original.replace("new Root(5, offset: 2) { Extra = 9 }", "new Root(3)");
	upload(&mut deployment, &defaults);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Total".to_vec())
			.unwrap(),
		b"8"
	);
	let alternate = defaults.replace("new Root(3)", "new Root(0)");
	upload(&mut deployment, &alternate);
	assert_eq!(
		deployment
			.handle(INVOKE, b"RootState.Total".to_vec())
			.unwrap(),
		b"5"
	);
}

#[test]
fn discarded_configured_descriptions_release_owned_storage_before_scope_exit() {
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("DescriptionCleanup.hp");
	let image = directory.0.join("DescriptionCleanup.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
class Label : StatelessComponent {
    public u32 Value { get; init; } = 1;
    protected override List<ComponentDescription> DescribeChildren() { return []; }
}
public u32 Run() {
    for (var index = 0; index < 100; index++) {
        var description = new Label { Value = 2 };
        _ = move description;
        List<ComponentDescription> items = [new Label(), new Label()];
        _ = move items;
    }
    return 100;
}
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(image).unwrap();
	let program = hotpotato_vm::Program::load(&bytes).unwrap();
	let run = program.functions().position(|f| f.name() == "Run").unwrap();
	assert_eq!(
		hotpotato_vm::execute(&program, run, &[], hotpotato_vm::ExecutionLimits::default()),
		Ok(Some(100))
	);
}

#[test]
fn composite_configuration_defaults_and_constructor_arguments_preserve_structural_identity() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("CompositeConfig.hp");
	let image = directory.0.join("CompositeConfig.hpbc");
	let original = r#"
import Core.Components;

struct Rate { public u16 Interval; public u8 Step; }
enum Mode { Idle, Active(u8 offset) }
class Root : StatelessComponent {
    public Rate Settings { get; init; } = new Rate { Interval = 10, Step = 2 };
    public Mode Policy { get; init; } = Mode.Active(3);
    protected override List<ComponentDescription> DescribeChildren() {
        return [new Child(Settings, Policy)];
    }
}
class Child : StatefulComponent<State> {
    public Rate Settings { get; init; }
    public Mode Policy { get; init; }
    public Child(Rate settings, Mode policy) {
        Settings = settings;
        Policy = policy;
    }
}
class State : ComponentState<Child, void> {
    u32 count = 0;
    public override Result<void, void> Initialize() {
        var additional = match Description.Policy { Idle => <u8>0, Active(offset) => offset };
        count = (u32)Description.Settings.Interval + Description.Settings.Step + additional;
        return Ok();
    }
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    public u32 Tick() { count++; return count; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#;
	let mut deployment = Deployment::default();
	let upload = |deployment: &mut Deployment, text: &str| {
		fs::write(&source, text).unwrap();
		compile(repository, &source, &image);
		deployment
			.handle(UPLOAD, fs::read(&image).unwrap())
			.unwrap();
	};
	upload(&mut deployment, original);
	assert_eq!(
		deployment.handle(INVOKE, b"State.Tick".to_vec()).unwrap(),
		b"16"
	);
	let same = original.replace(
		"new Root()",
		"new Root { Settings = new Rate { Step = 2, Interval = 10 } }",
	);
	upload(&mut deployment, &same);
	assert_eq!(
		deployment.handle(INVOKE, b"State.Tick".to_vec()).unwrap(),
		b"17"
	);
	let changed = same.replace("Step = 2, Interval = 10", "Step = 9, Interval = 10");
	upload(&mut deployment, &changed);
	assert_eq!(
		deployment.handle(INVOKE, b"State.Tick".to_vec()).unwrap(),
		b"18"
	);
}

#[test]
fn typed_value_keys_reorder_children_without_losing_live_state() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Keyed.hp");
	let image = directory.0.join("Keyed.hpbc");
	let original = r#"
import Core.Components;
import Core.Timers;

class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, void> {
    bool reversed = false;
    protected override List<ComponentDescription> DescribeChildren() {
        var first = new ValueKey<u32>(1);
        var second = new ValueKey<i32>(1);
        if (reversed) {
            return [new Counter { Key = second, Initial = 20 }, new Counter { Key = first, Initial = 10 }];
        }
        return [new Counter { Key = first, Initial = 10 }, new Counter { Key = second, Initial = 20 }];
    }
    public void Reverse() { reversed = true; RequestRebuild(); }
}
class Counter : StatefulComponent<CounterState> {
    public u32 Initial { get; init; }
}
class CounterState : ComponentState<Counter, TimerError> {
    u32 count = 0;
    public override Result<void, TimerError> Initialize() {
        count = Description.Initial;
        var timer = try Timer.Create();
        try timer.Tick.Subscribe(Tick);
        try timer.StartPeriodic(10);
        return Ok();
    }
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    void Tick(TimerTick tick) { count++; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#;
	fs::write(&source, original).unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits::default()).unwrap();
	application.activate(&program).unwrap();
	let root = application.root().unwrap();
	let first = root.children()[0].id;
	let second = root.children()[1].id;
	assert_ne!(
		root.children()[0].description.key,
		root.children()[1].description.key
	);
	assert!(application.service(&program, 10, |_| {}).unwrap());
	assert!(application.service(&program, 10, |_| {}).unwrap());
	let reverse = program
		.functions()
		.position(|f| f.name() == "RootState.Reverse")
		.unwrap();
	application
		.invoke_component(&program, reverse, &[])
		.unwrap();
	assert!(application.service(&program, 10, |_| {}).unwrap());
	let root = application.root().unwrap();
	assert_eq!(root.children()[0].id, second);
	assert_eq!(root.children()[1].id, first);
	let component = program
		.component(program.component_index("Counter").unwrap())
		.unwrap();
	assert_eq!(component.read_field(&root.children()[0].state, 0), Ok(21));
	assert_eq!(component.read_field(&root.children()[1].state, 0), Ok(11));
	assert!(application.service(&program, 20, |_| {}).unwrap());
	assert!(application.service(&program, 20, |_| {}).unwrap());
	let root = application.root().unwrap();
	assert_eq!(component.read_field(&root.children()[0].state, 0), Ok(22));
	assert_eq!(component.read_field(&root.children()[1].state, 0), Ok(12));
	let duplicate = original.replace("new ValueKey<i32>(1)", "new ValueKey<u32>(1)");
	fs::write(&source, &duplicate).unwrap();
	compile(repository, &source, &image);
	let replacement_bytes = fs::read(&image).unwrap();
	let replacement = Program::load(&replacement_bytes).unwrap();
	assert!(
		application
			.replace(&replacement, Some(&program))
			.unwrap_err()
			.contains("duplicate component key")
	);
	assert!(application.root().is_none());
}

#[test]
fn inline_event_payload_dispatches_to_a_live_parent() {
	use hotpotato_vm::{
		Program, ScalarType,
		application::{ApplicationLimits, RuntimeEvent, VmApplication},
		scheduler::{Admission, AdmissionError, EventResourceError, Handler, PayloadAccess},
	};

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Events.hp");
	let image = directory.0.join("Events.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;

struct Sample { public u16 Value; public bool Alert; }
class Sensor : StatelessComponent {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
}
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u16 last = 0;
    bool alert = false;
    protected override List<ComponentDescription> DescribeChildren() { return [new Sensor()]; }
    void OnSample(Sample sample) { last = sample.Value; alert = sample.Alert; }
    public u16 Read() { return last; }
    public bool Alert() { return alert; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits::default()).unwrap();
	application.activate(&program).unwrap();
	let root = application.root().unwrap();
	let owner = root.children()[0].id;
	let root_id = root.id;
	let handler = Handler {
		component: root_id,
		function: program
			.functions()
			.position(|f| f.name() == "State.OnSample")
			.unwrap(),
		rank: 0,
		access: PayloadAccess::Read,
	};
	let layout = vec![ScalarType::U16, ScalarType::Bool];
	assert_eq!(
		application.register_inline_event(
			&program,
			owner,
			vec![ScalarType::U32],
			vec![handler],
			false
		),
		Err(EventResourceError::InvalidBinding)
	);
	assert_eq!(
		application.register_inline_event(
			&program,
			owner,
			layout.clone(),
			vec![Handler {
				access: PayloadAccess::Mutable,
				..handler
			}],
			false
		),
		Err(EventResourceError::InvalidBinding)
	);
	let event = application
		.register_inline_event(&program, owner, layout, vec![handler], true)
		.unwrap();
	let rejected = application
		.emit_inline_event(owner, event, vec![1, 2])
		.unwrap_err();
	assert_eq!(rejected.reason, AdmissionError::InvalidReservation);
	assert!(matches!(rejected.payload, RuntimeEvent::Inline(words) if words == [1, 2]));
	assert_eq!(
		application
			.emit_inline_event(root_id, event, vec![42, 0])
			.unwrap_err()
			.reason,
		AdmissionError::InvalidReservation
	);
	assert_eq!(
		application
			.emit_inline_event(owner, event, vec![42, 0])
			.unwrap(),
		Admission::Queued
	);
	assert_eq!(
		application
			.emit_inline_event(owner, event, vec![43, 1])
			.unwrap(),
		Admission::Coalesced
	);
	assert!(application.service(&program, 0, |_| {}).unwrap());
	let read = program
		.functions()
		.position(|f| f.name() == "State.Read")
		.unwrap();
	let alert = program
		.functions()
		.position(|f| f.name() == "State.Alert")
		.unwrap();
	assert_eq!(
		application.invoke_component(&program, read, &[]).unwrap(),
		Some(43)
	);
	assert_eq!(
		application.invoke_component(&program, alert, &[]).unwrap(),
		Some(1)
	);
}

#[test]
fn first_class_event_metadata_is_verified_without_configuration_storage() {
	use hotpotato_vm::{Program, ScalarType};

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("EventMetadata.hp");
	let image = directory.0.join("EventMetadata.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
struct Sample { public u16 Value; public bool Alert; }
class Sensor : StatelessComponent {
    [Coalescing]
    public event Sample Changed;
    public event u32 Fault;
    protected override List<ComponentDescription> DescribeChildren() { return []; }
}
[EntryPoint]
public ComponentDescription Start() { return new Sensor(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let component = program.component_index("Sensor").unwrap();
	assert_eq!(
		program.component(component).unwrap().configuration_size(),
		0
	);
	assert_eq!(
		program.event_layout(component, 0),
		Some((
			true,
			[ScalarType::U16 as u8, ScalarType::Bool as u8].as_slice()
		))
	);
	assert_eq!(
		program.event_layout(component, 1),
		Some((false, [ScalarType::U32 as u8].as_slice()))
	);
	assert_eq!(program.event_layout(component, 2), None);
	let marker = bytes
		.windows(4)
		.rposition(|window| window == b"EVNT")
		.unwrap();
	let mut malformed = bytes.clone();
	malformed[marker + 6] = 2;
	assert!(Program::load(&malformed).is_err());
	malformed = bytes.clone();
	malformed[marker + 9] = ScalarType::ListHandle as u8;
	assert!(Program::load(&malformed).is_err());
}

#[test]
fn source_declared_events_rebind_without_resetting_child_state() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("DeclarativeEvents.hp");
	let image = directory.0.join("DeclarativeEvents.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Events;

struct Sample { public u32 Value; public bool Alert; }
class Sensor : StatefulComponent<SensorState> {
    public event Sample Changed;
    [Coalescing]
    public event u32 Latest;
}
class SensorState : ComponentState<Sensor, void> {
    u32 count = 0;
    protected override List<ComponentDescription> DescribeChildren() { return []; }
    public u32 Send(u32 value) {
        count++;
        return match Description.Changed.Emit(new Sample { Value = value, Alert = true }) {
            Ok => 0,
            Error(rejected) => rejected.Payload.Value,
        };
    }
    public u32 Count() { return count; }
    public u32 SendUnconnected(u32 value) {
        return match Description.Latest.Emit(value) {
            Ok => 0,
            Error(rejected) => rejected.Payload,
        };
    }
}
class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, void> {
    bool alarmMode = false;
    u32 observed = 0;
    protected override List<ComponentDescription> DescribeChildren() {
        if (alarmMode) {
            return [new Sensor { Changed = Event<Sample>.Connect(OnAlarm, rank: -1) }];
        }
        return [new Sensor { Changed = Event<Sample>.Connect(OnSample) }];
    }
    void OnSample(Sample sample) { observed = sample.Value; }
    void OnAlarm(Sample sample) { if (sample.Alert) { observed = sample.Value + 1000; } }
    public void EnableAlarm() { alarmMode = true; RequestRebuild(); }
    public u32 Read() { return observed; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits {
		event_handlers: 1,
		event_sources: 1,
		event_subscriptions: 1,
		..ApplicationLimits::default()
	})
	.unwrap();
	application.activate(&program).unwrap();
	let child = application.root().unwrap().children()[0].id;
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let send = find("SensorState.Send");
	let count = find("SensorState.Count");
	let read = find("RootState.Read");
	let enable = find("RootState.EnableAlarm");
	let unconnected = find("SensorState.SendUnconnected");
	assert_eq!(
		application
			.invoke_component(&program, unconnected, &[99])
			.unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, send, &[11]).unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, send, &[22]).unwrap(),
		Some(22)
	);
	assert_eq!(
		application.invoke_component(&program, count, &[]).unwrap(),
		Some(2)
	);
	assert_eq!(
		application.invoke_component(&program, read, &[]).unwrap(),
		Some(0)
	);
	application.invoke_component(&program, enable, &[]).unwrap();
	assert!(application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(application.root().unwrap().children()[0].id, child);
	assert_eq!(
		application.invoke_component(&program, count, &[]).unwrap(),
		Some(2)
	);
	assert!(!application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(
		application.invoke_component(&program, read, &[]).unwrap(),
		Some(0)
	);

	assert_eq!(
		application.invoke_component(&program, send, &[33]).unwrap(),
		Some(0)
	);
	assert!(application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(
		application.invoke_component(&program, count, &[]).unwrap(),
		Some(3)
	);
	assert_eq!(
		application.invoke_component(&program, read, &[]).unwrap(),
		Some(1033)
	);
	assert_eq!(
		application.invoke_component(&program, send, &[44]).unwrap(),
		Some(0)
	);
	let changed_parent = fs::read_to_string(&source)
		.unwrap()
		.replace("sample.Value + 1000", "sample.Value + 2000");
	fs::write(&source, changed_parent).unwrap();
	compile(repository, &source, &image);
	let replacement_bytes = fs::read(&image).unwrap();
	let replacement = Program::load(&replacement_bytes).unwrap();
	let old_root = application.root().unwrap().id;
	application.replace(&replacement, Some(&program)).unwrap();
	assert_eq!(application.root().unwrap().id, old_root);
	assert_eq!(application.root().unwrap().children()[0].id, child);
	assert!(!application.service(&replacement, 0, |_| {}).unwrap());
	let find_new = |name| {
		replacement
			.functions()
			.position(|f| f.name() == name)
			.unwrap()
	};
	assert_eq!(
		application
			.invoke_component(&replacement, find_new("SensorState.Count"), &[])
			.unwrap(),
		Some(4)
	);
	assert_eq!(
		application
			.invoke_component(&replacement, find_new("SensorState.Send"), &[55])
			.unwrap(),
		Some(0)
	);
	assert!(application.service(&replacement, 0, |_| {}).unwrap());
	assert_eq!(
		application
			.invoke_component(&replacement, find_new("RootState.Read"), &[])
			.unwrap(),
		Some(2055)
	);
}

#[test]
fn timer_driven_source_events_are_autonomous_and_failed_wiring_cleans_up_only_the_child() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("TimerEvents.hp");
	let image = directory.0.join("TimerEvents.hpbc");
	let original = include_str!("../../examples/device/Events.hp");
	let crowded = original.replace(
		"return [new Sensor { Changed = Event<u32>.Connect(OnReading).Connect(OnReceived, rank: 10) }];",
		"return [new Sensor { Changed = Event<u32>.Connect(OnReading).Connect(OnReceived, rank: 10) }, new Sensor { Changed = Event<u32>.Connect(OnReading).Connect(OnReceived, rank: 10) }];"
	);
	assert_ne!(original, crowded);
	fs::write(&source, crowded).unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits {
		event_sources: 1,
		event_subscriptions: 2,
		..ApplicationLimits::default()
	})
	.unwrap();
	application.activate(&program).unwrap();
	assert_eq!(application.root().unwrap().children().len(), 1);
	let child = application.root().unwrap().children()[0].id;
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();

	for now in [100, 200, 300] {
		while application.service(&program, now, |_| {}).unwrap() {}
	}

	assert_eq!(
		application
			.invoke_component(&program, find("SensorState.Count"), &[])
			.unwrap(),
		Some(3)
	);
	assert_eq!(
		application
			.invoke_component(&program, find("ApplicationState.Latest"), &[])
			.unwrap(),
		Some(3)
	);
	application
		.invoke_component(&program, find("ApplicationState.EnableAlarm"), &[])
		.unwrap();
	while application.service(&program, 300, |_| {}).unwrap() {}
	assert_eq!(application.root().unwrap().children()[0].id, child);
	while application.service(&program, 400, |_| {}).unwrap() {}
	assert_eq!(
		application
			.invoke_component(&program, find("SensorState.Count"), &[])
			.unwrap(),
		Some(4)
	);
	assert_eq!(
		application
			.invoke_component(&program, find("ApplicationState.Latest"), &[])
			.unwrap(),
		Some(1004)
	);
	assert_eq!(
		application
			.invoke_component(&program, find("ApplicationState.Received"), &[])
			.unwrap(),
		Some(4)
	);
	while application.service(&program, 1000, |_| {}).unwrap() {}
	assert_eq!(
		application
			.invoke_component(&program, find("SensorState.Count"), &[])
			.unwrap(),
		Some(10)
	);
	assert_eq!(
		application
			.invoke_component(&program, find("ApplicationState.Latest"), &[])
			.unwrap(),
		Some(1010)
	);
	assert_eq!(
		application
			.invoke_component(&program, find("ApplicationState.Received"), &[])
			.unwrap(),
		Some(5)
	);
}

#[test]
fn signal_only_events_and_leaf_defaults_execute_with_uniform_rejection() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Signal.hp");
	let image = directory.0.join("Signal.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Events;

class Leaf : StatelessComponent {}
class Signal : StatefulComponent<SignalState> {
    public event void Completed;
}
class SignalState : ComponentState<Signal, void> {
    public u32 Send() {
        return match Description.Completed.Emit() {
            Ok => 0,
            Error(rejected) => match rejected.Error {
                QueueFull => 1,
                OutOfMemory => 2,
            },
        };
    }
}
class Root : StatefulComponent<RootState> {}
class RootState : ComponentState<Root, void> {
    u32 count = 0;
    protected override List<ComponentDescription> DescribeChildren() {
        return [new Signal { Completed = Event<void>.Connect(OnSignal) }, new Leaf()];
    }
    void OnSignal() { count++; }
    public u32 Count() { return count; }
}
[EntryPoint]
public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	assert!(
		program
			.functions()
			.all(|function| function.name() != "SignalState.DescribeChildren"
				&& function.name() != "Leaf.DescribeChildren")
	);
	let mut application = VmApplication::new(ApplicationLimits {
		event_handlers: 1,
		..ApplicationLimits::default()
	})
	.unwrap();
	application.activate(&program).unwrap();
	assert_eq!(application.root().unwrap().children().len(), 2);
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	assert_eq!(
		application
			.invoke_component(&program, find("SignalState.Send"), &[])
			.unwrap(),
		Some(0)
	);
	assert_eq!(
		application
			.invoke_component(&program, find("SignalState.Send"), &[])
			.unwrap(),
		Some(1)
	);
	assert!(application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(
		application
			.invoke_component(&program, find("RootState.Count"), &[])
			.unwrap(),
		Some(1)
	);
}

#[test]
fn chained_source_connections_rank_coalesce_and_rewire_atomically() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Multicast.hp");
	let image = directory.0.join("Multicast.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Events;

class Sensor : StatefulComponent<SensorState> {
    [Coalescing] public event u32 Changed;
    public event u32 Other;
}
class SensorState : ComponentState<Sensor, void> {
    public u32 Send(u32 value) {
        return match Description.Changed.Emit(value) {
            Ok => 0,
            Error(rejected) => rejected.Payload,
        };
    }
    public u32 SendOther(u32 value) {
        return match Description.Other.Emit(value) {
            Ok => 0,
            Error(rejected) => rejected.Payload,
        };
    }
}
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    bool alternate = false;
    u32 observed = 0;
    protected override List<ComponentDescription> DescribeChildren() {
        if (alternate) {
            return [new Sensor {
                Changed = Event<u32>.Connect(OnA, rank: 10),
                Other = Event<u32>.Connect(OnC, rank: 5).Connect(OnB),
            }];
        }
        return [new Sensor {
            Changed = Event<u32>.Connect(OnA, rank: 10).Connect(OnB),
            Other = Event<u32>.Connect(OnC, rank: 5),
        }];
    }
    void OnA(u32 value) { observed = value * 10 + 1; }
    void OnB(u32 value) { observed = value * 10 + 2; }
    void OnC(u32 value) { observed = value * 10 + 3; }
    public void Toggle() { alternate = !alternate; RequestRebuild(); }
    public u32 Read() { return observed; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	assert!(bytes.windows(4).any(|window| window == b"EVN2"));
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits {
		event_handlers: 3,
		event_sources: 2,
		event_subscriptions: 3,
		..ApplicationLimits::default()
	})
	.unwrap();
	application.activate(&program).unwrap();
	let child = application.root().unwrap().children()[0].id;
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let send = find("SensorState.Send");
	let other = find("SensorState.SendOther");
	let toggle = find("State.Toggle");
	let read = find("State.Read");
	let dispatch = |application: &mut VmApplication, expected| {
		assert!(application.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			application.invoke_component(&program, read, &[]).unwrap(),
			Some(expected)
		);
	};

	assert_eq!(
		application.invoke_component(&program, send, &[1]).unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, other, &[9]).unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, send, &[2]).unwrap(),
		Some(0)
	);
	dispatch(&mut application, 22);
	assert_eq!(
		application.invoke_component(&program, send, &[3]).unwrap(),
		Some(3)
	);
	dispatch(&mut application, 93);
	dispatch(&mut application, 21);
	assert!(!application.service(&program, 0, |_| {}).unwrap());

	assert_eq!(
		application.invoke_component(&program, send, &[4]).unwrap(),
		Some(0)
	);
	dispatch(&mut application, 42);
	assert_eq!(
		application.invoke_component(&program, send, &[5]).unwrap(),
		Some(0)
	);
	dispatch(&mut application, 52);
	dispatch(&mut application, 41);
	dispatch(&mut application, 51);

	assert_eq!(
		application.invoke_component(&program, send, &[6]).unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, other, &[8]).unwrap(),
		Some(0)
	);
	application.invoke_component(&program, toggle, &[]).unwrap();
	assert!(application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(application.root().unwrap().children()[0].id, child);
	dispatch(&mut application, 83);
	dispatch(&mut application, 61);
	assert!(!application.service(&program, 0, |_| {}).unwrap());

	application.invoke_component(&program, toggle, &[]).unwrap();
	assert!(application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(application.root().unwrap().children()[0].id, child);
	assert_eq!(
		application.invoke_component(&program, send, &[7]).unwrap(),
		Some(0)
	);
	dispatch(&mut application, 72);
	dispatch(&mut application, 71);
	assert!(!application.service(&program, 0, |_| {}).unwrap());
}

#[test]
fn owned_enum_handles_and_nested_payloads_move_and_drop_at_active_cases() {
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("OwnedAggregates.hp");
	let image = directory.0.join("OwnedAggregates.hpbc");
	fs::write(
		&source,
		r#"
import Core.Events;

enum Choice { Bytes(List<u8> data), Number(u64 number), Empty }
enum Failure { Unavailable }
struct Packet { public List<u8> Data; public u32 Code; }

Choice Make(bool bytes) {
    if (bytes) {
        var data = new List<u8>();
        data.Add(7);
        return Choice.Bytes(move data);
    }
    return Choice.Number(42);
}
u32 Read(bool bytes) {
    var choice = Make(bytes);
    return match move choice {
        Bytes(data) => data.Length,
        Number(_) => 42,
        Empty => 0,
    };
}
Result<void, Rejected<List<u8>, EventError>> RejectedValue() {
    var data = new List<u8>();
    data.Add(8);
    return Error(new Rejected<List<u8>, EventError> {
        Error = EventError.QueueFull,
        Payload = move data,
    });
}
Packet MakePacket() {
    return new Packet { Data = new List<u8>(), Code = 42 };
}
Result<List<u8>, Failure> TryList(bool ok) {
    if (!ok) { return Error(Failure.Unavailable); }
    var data = new List<u8>();
    data.Add(42);
    return Ok(move data);
}
Result<u32, Failure> TryRead(bool ok) {
    var data = try TryList(ok);
    return Ok(data[0]);
}
public u32 TryAnswer(bool ok) {
    return match TryRead(ok) { Ok(value) => value, Error(_) => 0 };
}
struct Pair { public List<u8> First; public List<u8> Second; public u32 Code; }
void Fill(borrow mutable List<u8> first, borrow mutable List<u8> second) {
    first.Add(1);
    second.Add(2);
}
u32 PartialMove() {
    var pair = new Pair {
        First = new List<u8>(), Second = new List<u8>(), Code = 40,
    };
    Fill(borrow mutable pair.First, borrow mutable pair.Second);
    var first = move pair.First;
    return first.Length + pair.Second.Length + pair.Code;
}
u32 UnwrapRejected(move Rejected<List<u8>, EventError> rejected) {
    var data = move rejected.Payload;
    return match rejected.Error {
        QueueFull => data.Length,
        OutOfMemory => 0,
    };
}
public u32 Recovered() {
    return match RejectedValue() {
        Ok => 0,
        Error(rejected) => UnwrapRejected(move rejected),
    };
}
u32 Append(borrow mutable List<u8> data) { data.Add(1); return data.Length; }
public u32 BorrowedMatch() {
    var choice = Make(true);
    var first = match choice { Bytes(data) => data.Length, Number(_) => 0, Empty => 0 };
    var second = match choice {
        Bytes(data) => Append(borrow mutable data),
        Number(_) => 0, Empty => 0,
    };
    var third = match move choice { Bytes(data) => data.Length, Number(_) => 0, Empty => 0 };
    return first + second + third;
}
public u32 Run() {
    u32 count = 0;
    for (u32 i = 0; i < 100; i++) {
        count = count + Read(true) + Read(false) + PartialMove();
        _ = Make(true);
        _ = Make(false);
        _ = RejectedValue();
        _ = MakePacket();
    }
    return count;
}
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	expect(&image, &["Run"], "8500");
	expect(&image, &["Recovered"], "1");
	expect(&image, &["BorrowedMatch"], "5");
	expect(&image, &["TryAnswer", "1"], "42");
	expect(&image, &["TryAnswer", "0"], "0");
}

#[test]
fn owned_event_payloads_preserve_ranked_borrowing_rejection_and_coalescing() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("OwnedEvents.hp");
	let image = directory.0.join("OwnedEvents.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Events;

class Sensor : StatefulComponent<SensorState> {
    [Coalescing] public event List<u8> Changed;
    public event u32 Other;
}
class SensorState : ComponentState<Sensor, void> {
    Result<void, Rejected<List<u8>, EventError>> Emit(u8 value) {
        var data = new List<u8>();
        data.Add(value);
        try Description.Changed.Emit(move data);
        return Ok();
    }
    public u32 Send(u8 value) {
        return match Emit(value) {
            Ok => 0,
            Error(rejected) => Recover(move rejected),
        };
    }
    u32 Recover(move Rejected<List<u8>, EventError> rejected) {
        var data = move rejected.Payload;
        return data[0];
    }
    public u32 SendOther(u32 value) {
        return match Description.Other.Emit(value) {
            Ok => 0,
            Error(rejected) => rejected.Payload,
        };
    }
}
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 observed = 0;
    bool connected = true;
    protected override List<ComponentDescription> DescribeChildren() {
        if (!connected) { return [new Sensor { Other = Event<u32>.Connect(OnOther, rank: 5) }]; }
        return [new Sensor {
            Changed = Event<List<u8>>.Connect(Consume).Connect(Mutate, rank: 10).Connect(Observe, rank: 11),
            Other = Event<u32>.Connect(OnOther, rank: 5),
        }];
    }
    void Mutate(borrow mutable List<u8> data) {
        data.Add(99);
        observed = data[0] * <u32>100 + 10;
    }
    void Observe(borrow List<u8> data) {
        observed = data[0] * <u32>100 + data.Length + 9;
    }
    void Consume(move List<u8> data) {
        observed = data[0] * <u32>100 + data[1];
        _ = move data;
    }
    void OnOther(u32 value) { observed = 900 + value; }
    public void Disconnect() { connected = false; RequestRebuild(); }
    public u32 Read() { return observed; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	assert!(bytes.windows(4).any(|window| window == b"EVN3"));
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits {
		event_handlers: 4,
		event_sources: 2,
		event_subscriptions: 4,
		objects: 8,
		object_bytes: 256,
		..ApplicationLimits::default()
	})
	.unwrap();
	application.activate(&program).unwrap();
	let child = application.root().unwrap().children()[0].id;
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let send = find("SensorState.Send");
	let other = find("SensorState.SendOther");
	let disconnect = find("State.Disconnect");
	let read = find("State.Read");
	let dispatch = |application: &mut VmApplication, expected| {
		assert!(application.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			application.invoke_component(&program, read, &[]).unwrap(),
			Some(expected)
		);
	};

	assert_eq!(
		application.invoke_component(&program, send, &[7]).unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, other, &[9]).unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, send, &[8]).unwrap(),
		Some(0)
	);
	dispatch(&mut application, 909);
	dispatch(&mut application, 810);
	assert_eq!(
		application.invoke_component(&program, send, &[11]).unwrap(),
		Some(11)
	);
	dispatch(&mut application, 811);
	dispatch(&mut application, 899);
	assert!(!application.service(&program, 0, |_| {}).unwrap());

	assert_eq!(
		application.invoke_component(&program, send, &[4]).unwrap(),
		Some(0)
	);
	dispatch(&mut application, 410);
	dispatch(&mut application, 411);
	assert_eq!(
		application.invoke_component(&program, send, &[5]).unwrap(),
		Some(0)
	);
	dispatch(&mut application, 499);
	dispatch(&mut application, 510);
	dispatch(&mut application, 511);
	dispatch(&mut application, 599);

	assert_eq!(
		application.invoke_component(&program, send, &[6]).unwrap(),
		Some(0)
	);
	application
		.invoke_component(&program, disconnect, &[])
		.unwrap();
	assert!(application.service(&program, 0, |_| {}).unwrap());
	assert_eq!(application.root().unwrap().children()[0].id, child);
	assert!(!application.service(&program, 0, |_| {}).unwrap());
	for _ in 0..100 {
		assert_eq!(
			application.invoke_component(&program, send, &[12]).unwrap(),
			Some(0)
		);
	}
	assert!(!application.service(&program, 0, |_| {}).unwrap());
}

#[test]
fn nested_owned_event_variants_preserve_active_and_empty_handle_slots() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("OwnedVariants.hp");
	let image = directory.0.join("OwnedVariants.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Events;

struct Packet { public List<u8> Data; public u32 Code; }
enum Sample { Batch(Packet packet), Number(u32 value) }
class Sensor : StatelessComponent {
    public event Sample Changed;
    Sample Make(bool batch) {
        if (batch) {
            var data = new List<u8>();
            data.Add(1);
            return Sample.Batch(new Packet { Data = move data, Code = 42 });
        }
        return Sample.Number(99);
    }
    public u32 Send(bool batch) {
        var sample = Make(batch);
        return match Changed.Emit(move sample) {
            Ok => 0,
            Error(rejected) => Recover(move rejected),
        };
    }
    u32 Recover(move Rejected<Sample, EventError> rejected) {
        var sample = move rejected.Payload;
        return match move sample { Batch(packet) => packet.Code, Number(value) => value };
    }
}
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 observed = 0;
    protected override List<ComponentDescription> DescribeChildren() {
        return [new Sensor {
            Changed = Event<Sample>.Connect(Consume).Connect(Read, rank: 10),
        }];
    }
    void Read(borrow Sample sample) {
        observed = match sample {
            Batch(packet) => packet.Data.Length + packet.Code, Number(value) => value,
        };
    }
    void Consume(move Sample sample) {
        observed = match move sample {
            Batch(packet) => packet.Code, Number(value) => value + 1,
        };
    }
    public u32 Observed() { return observed; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let mut application = VmApplication::new(ApplicationLimits {
		event_handlers: 2,
		..ApplicationLimits::default()
	})
	.unwrap();
	application.activate(&program).unwrap();
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let send = find("Sensor.Send");
	let read = find("State.Observed");

	assert_eq!(
		application.invoke_component(&program, send, &[1]).unwrap(),
		Some(0)
	);
	assert_eq!(
		application.invoke_component(&program, send, &[0]).unwrap(),
		Some(99)
	);
	for expected in [43, 42] {
		assert!(application.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			application.invoke_component(&program, read, &[]).unwrap(),
			Some(expected)
		);
	}
	assert_eq!(
		application.invoke_component(&program, send, &[0]).unwrap(),
		Some(0)
	);
	for expected in [99, 100] {
		assert!(application.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			application.invoke_component(&program, read, &[]).unwrap(),
			Some(expected)
		);
	}
	assert!(!application.service(&program, 0, |_| {}).unwrap());
}
#[test]
fn source_jobs_reserve_completions_and_return_the_typed_request() {
	use hotpotato_vm::{
		NativeBinding, NativeContext, Program, ScalarType,
		application::{ApplicationLimits, NativeJob, VmApplication},
		scheduler::Admission,
	};
	fn add(
		_: Option<&mut NativeContext<'_>>,
		arguments: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = arguments[0] + arguments[1];
		Ok(())
	}
	fn notify(
		_: Option<&mut NativeContext<'_>>,
		_: &[u64],
		_: &mut [u64],
	) -> Result<(), &'static str> {
		Ok(())
	}
	static BINDINGS: &[NativeBinding] = &[
		NativeBinding {
			name: "Test.Native.Add",
			parameters: &[ScalarType::U32, ScalarType::U32],
			return_layout: &[ScalarType::U32],
			contextual: false,
			effects: 8,
			invoke: hotpotato_vm::NativeInvoke::Direct(add),
		},
		NativeBinding {
			name: "Test.Native.Notify",
			parameters: &[],
			return_layout: &[],
			contextual: false,
			effects: 8,
			invoke: hotpotato_vm::NativeInvoke::Direct(notify),
		},
	];
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Job.hp");
	let image = directory.0.join("Job.hpbc");
	let original = r#"
import Core.Components;
import Core.Jobs;
import Core.Events;
import Test.Native;
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 value = 0;
    public u32 Submit(u32 value) {
        var request = new Request { Value = value, Increment = 2 };
        return match Job.Schedule(Add, request, completion: Event<u32>.Connect(Complete, rank: 10).Connect(First), rank: -1) {
            Ok => 0,
            Error(rejected) => rejected.Payload.Value + rejected.Payload.Increment,
        };
    }
    public u32 Signal() {
        return match Job.Schedule(Notify, completion: Notified) {
            Ok => 0,
            Error(_) => 1,
        };
    }
    void First(u32 result) { value = result * 2; }
    void Complete(u32 result) { value = value + result; }
    void Notified() { value++; }
    public u32 Read() { return value; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#;
	fs::write(&source, original).unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	assert!(bytes.windows(4).any(|window| window == b"JOBS"));
	let program = Program::load_with_bindings(&bytes, BINDINGS).unwrap();
	let mut app = VmApplication::new(ApplicationLimits {
		native_jobs: 1,
		event_handlers: 2,
		..ApplicationLimits::default()
	})
	.unwrap();
	app.activate(&program).unwrap();
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let submit = find("State.Submit");
	let read = find("State.Read");
	let signal = find("State.Signal");
	assert_eq!(
		app.invoke_component(&program, submit, &[40]).unwrap(),
		Some(0)
	);
	assert_eq!(
		app.invoke_component(&program, submit, &[99]).unwrap(),
		Some(101)
	);
	let (id, task) = app.take_native_job().unwrap();
	assert_eq!(app.invoke_component(&program, read, &[]).unwrap(), Some(0));
	assert_eq!(
		app.invoke_component(&program, signal, &[]).unwrap(),
		Some(1)
	);
	let result = NativeJob::execute(task);
	assert_eq!(
		app.complete_native_job(&program, id, result, 0).unwrap(),
		Admission::Queued
	);
	assert!(app.service(&program, 0, |_| {}).unwrap());
	assert_eq!(app.invoke_component(&program, read, &[]).unwrap(), Some(84));
	assert!(app.service(&program, 0, |_| {}).unwrap());
	assert_eq!(
		app.invoke_component(&program, read, &[]).unwrap(),
		Some(126)
	);
	assert_eq!(
		app.invoke_component(&program, signal, &[]).unwrap(),
		Some(0)
	);
	let (id, task) = app.take_native_job().unwrap();
	assert_eq!(
		app.complete_native_job(&program, id, task.execute(), 0)
			.unwrap(),
		Admission::Queued
	);
	assert!(app.service(&program, 0, |_| {}).unwrap());
	assert_eq!(
		app.invoke_component(&program, read, &[]).unwrap(),
		Some(127)
	);

	let mut constrained = VmApplication::new(ApplicationLimits {
		native_jobs: 2,
		event_handlers: 1,
		..ApplicationLimits::default()
	})
	.unwrap();
	constrained.activate(&program).unwrap();
	assert_eq!(
		constrained
			.invoke_component(&program, submit, &[40])
			.unwrap(),
		Some(42)
	);
	assert!(constrained.take_native_job().is_none());

	// The capability marker is required in addition to the verified operands.
	let mut malformed = bytes.clone();
	let marker = malformed
		.windows(4)
		.position(|window| window == b"JOBS")
		.unwrap();
	malformed.drain(marker..marker + 4);
	assert!(Program::load_with_bindings(&malformed, BINDINGS).is_err());

	for (needle, replacement) in [
		("Job.Schedule(Add, request,", "Job.Schedule(Invalid, value,"),
		(".Connect(First)", ".Connect(Complete)"),
		(".Connect(First)", ".Connect(Notified)"),
		("completion: Notified", "completion: Complete"),
	] {
		fs::write(&source, original.replace(needle, replacement)).unwrap();
		let output = compiler(repository)
			.arg("compile")
			.arg(&source)
			.arg("--output")
			.arg(&image)
			.output()
			.unwrap();
		assert!(!output.status.success());
	}
}
#[test]
fn owned_native_jobs_move_buffers_return_rejections_and_dispatch_ranked_results() {
	use hotpotato_vm::{
		NativeBinding, NativeInvoke, Program, ScalarType,
		application::{ApplicationLimits, NativeJobContext, VmApplication},
		memory::PackedList,
		scheduler::Admission,
	};
	fn transform(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
		let mut buffer = context.take_list(0)?.ok_or("missing request")?;
		PackedList::detached_u8_mut(&mut buffer).map_err(|_| "invalid buffer")?[0] += 1;
		context.set_result_list(0, buffer)
	}
	fn fetch(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
		let mut buffer = context
			.allocate_list(&[ScalarType::U8], 1)
			.map_err(|_| "allocation failed")?;
		PackedList::detached_u8_mut(&mut buffer).map_err(|_| "invalid buffer")?[0] = 50;
		context.set_result_list(0, buffer)
	}
	static BINDINGS: &[NativeBinding] = &[
		NativeBinding {
			name: "Test.Native.Transform",
			parameters: &[ScalarType::ListHandle],
			return_layout: &[ScalarType::ListHandle],
			contextual: false,
			effects: 8,
			invoke: NativeInvoke::Job(transform),
		},
		NativeBinding {
			name: "Test.Native.Fetch",
			parameters: &[],
			return_layout: &[ScalarType::ListHandle],
			contextual: false,
			effects: 8,
			invoke: NativeInvoke::Job(fetch),
		},
	];
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("OwnedJob.hp");
	let image = directory.0.join("OwnedJob.hpbc");
	let original = r#"
import Core.Components;
import Core.Events;
import Core.Jobs;
import Test.Native;
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 value = 0;
    u32 length = 0;
    Result<void, Rejected<List<u8>, JobError>> Submit(u8 input) {
        var request = new List<u8>();
        request.Add(input);
        try Job.Schedule(Transform, move request, completion: Event<List<u8>>.Connect(Consume).Connect(Mutate, rank: 10).Connect(Observe, rank: 11));
        return Ok();
    }
    public u32 Run(u8 input) {
        return match Submit(input) {
            Ok => 0,
            Error(rejected) => Recover(move rejected),
        };
    }
    u32 Recover(move Rejected<List<u8>, JobError> rejected) {
        var request = move rejected.Payload;
        return request[0];
    }
    public u32 FetchResult() {
        return match Job.Schedule(Fetch, completion: Consume) {
            Ok => 0,
            Error(_) => 1,
        };
    }
    void Mutate(borrow mutable List<u8> result) { result.Add(7); }
    void Observe(borrow List<u8> result) { length = result.Length; }
    void Consume(move List<u8> result) { value = result[0]; _ = move result; }
    public u32 Read() { return value; }
    public u32 Length() { return length; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#;
	fs::write(&source, original).unwrap();
	compile(repository, &source, &image);

	// The job IR includes ranked completion tuples and returned handles; a persistent
	// project cache must round-trip them without changing the linked image.
	let project = directory.0.join("cached-job");
	fs::create_dir_all(project.join("src")).unwrap();
	fs::write(
		project.join("hotpotato.toml"),
		format!(
			r#"
[project]
name = "cached-job"
version = "0.1.0"
sdk = "{}"
type = "application"
namespace = "CachedJob"
"#,
			include_str!("../../sdk/VERSION").trim()
		),
	)
	.unwrap();
	fs::write(project.join("src/Main.hp"), original).unwrap();
	let build = || {
		let output = compiler(repository)
			.arg("build")
			.arg(&project)
			.output()
			.unwrap();
		assert!(
			output.status.success(),
			"{}",
			String::from_utf8_lossy(&output.stderr)
		);
		fs::read(project.join("build/debug/cached-job.hpbc")).unwrap()
	};
	let cold = build();
	let artifact = fs::read_dir(project.join("build/cache/ir"))
		.unwrap()
		.next()
		.unwrap()
		.unwrap()
		.path();
	let written = fs::metadata(&artifact).unwrap().modified().unwrap();
	let warm = build();
	assert_eq!(cold, warm);
	assert_eq!(
		fs::metadata(&artifact).unwrap().modified().unwrap(),
		written
	);
	Program::load_with_bindings(&warm, BINDINGS).unwrap();
	let bytes = fs::read(&image).unwrap();
	assert!(bytes.windows(4).any(|window| window == b"JOB2"));
	let program = Program::load_with_bindings(&bytes, BINDINGS).unwrap();
	let native = program
		.functions()
		.position(|f| f.name() == "Test.Native.Transform")
		.unwrap() as u16;
	let submit = program
		.functions()
		.find(|f| f.name() == "State.Submit")
		.unwrap();
	let mut direct = bytes.clone();
	let target = native.to_le_bytes();
	let opcode = submit
		.code()
		.windows(3)
		.position(|word| word == [37, target[0], target[1]])
		.unwrap();
	let offset = submit.code().as_ptr() as usize - bytes.as_ptr() as usize + opcode;
	direct[offset] = 6;
	assert_eq!(
		Program::load_with_bindings(&direct, BINDINGS).unwrap_err(),
		"owned native bindings must be scheduled as jobs"
	);
	let mut missing_marker = bytes.clone();
	let marker = missing_marker
		.windows(4)
		.position(|word| word == b"JOB2")
		.unwrap();
	missing_marker.drain(marker..marker + 4);
	assert!(Program::load_with_bindings(&missing_marker, BINDINGS).is_err());
	let mut app = VmApplication::new(ApplicationLimits {
		native_jobs: 1,
		event_handlers: 3,
		objects: 3,
		object_bytes: 64,
		..ApplicationLimits::default()
	})
	.unwrap();
	app.activate(&program).unwrap();
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let run = find("State.Run");
	let read = find("State.Read");
	let length = find("State.Length");
	let fetch = find("State.FetchResult");
	for _ in 0..50 {
		assert_eq!(app.invoke_component(&program, run, &[40]).unwrap(), Some(0));
		assert_eq!(
			app.invoke_component(&program, run, &[99]).unwrap(),
			Some(99)
		);
		let (id, task) = app.take_native_job().unwrap();
		let result = execute_owned_job(id, task);
		assert_eq!(
			app.complete_native_job(&program, id, result, 0).unwrap(),
			Admission::Queued
		);
		assert!(app.service(&program, 0, |_| {}).unwrap());
		assert!(app.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			app.invoke_component(&program, length, &[]).unwrap(),
			Some(2)
		);
		assert!(app.service(&program, 0, |_| {}).unwrap());
		assert_eq!(app.invoke_component(&program, read, &[]).unwrap(), Some(41));
	}
	assert_eq!(app.invoke_component(&program, fetch, &[]).unwrap(), Some(0));
	let (id, task) = app.take_native_job().unwrap();
	assert_eq!(
		app.complete_native_job(&program, id, execute_owned_job(id, task), 0)
			.unwrap(),
		Admission::Queued
	);
	assert!(app.service(&program, 0, |_| {}).unwrap());
	assert_eq!(app.invoke_component(&program, read, &[]).unwrap(), Some(50));

	// An accepted running job loses its completion when its component is replaced.
	assert_eq!(app.invoke_component(&program, run, &[80]).unwrap(), Some(0));
	let (id, task) = app.take_native_job().unwrap();
	fs::write(
		&source,
		original.replace("value = result[0];", "value = result[0] + 1;"),
	)
	.unwrap();
	compile(repository, &source, &image);
	let replacement_bytes = fs::read(&image).unwrap();
	let replacement = Program::load_with_bindings(&replacement_bytes, BINDINGS).unwrap();
	app.replace(&replacement, Some(&program)).unwrap();
	assert!(
		app.complete_native_job(&replacement, id, execute_owned_job(id, task), 0)
			.is_err()
	);
	assert!(!app.has_pending());

	for (needle, replacement) in [
		(
			"Job.Schedule(Transform, move request,",
			"Job.Schedule(Transform, request,",
		),
		(
			"Event<List<u8>>.Connect(Consume)",
			"Event<List<u8>>.Connect(Consume).Connect(ConsumeOther)",
		),
		(
			"var request = new List<u8>();",
			"var request = new List<u8>(); _ = Transform(move request);",
		),
	] {
		let changed = original.replace(needle, replacement).replace(
			"void Consume(move",
			"void ConsumeOther(move List<u8> result) { _ = move result; } void Consume(move",
		);
		fs::write(&source, changed).unwrap();
		let output = compiler(repository)
			.arg("compile")
			.arg(&source)
			.arg("--output")
			.arg(&image)
			.output()
			.unwrap();
		assert!(!output.status.success());
	}
}
#[test]
fn owned_job_enum_variants_keep_typed_optional_handle_slots() {
	use hotpotato_vm::{
		NativeBinding, NativeInvoke, Program, ScalarType,
		application::{ApplicationLimits, NativeJobContext, VmApplication},
		scheduler::Admission,
	};
	fn echo(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
		context.set_result_word(0, context.argument_word(0)?)?;
		context.set_result_word(1, context.argument_word(1)?)?;
		if let Some(buffer) = context.take_list(2)? {
			context.set_result_list(2, buffer)?;
		}
		Ok(())
	}
	static BINDINGS: &[NativeBinding] = &[NativeBinding {
		name: "Test.Native.Echo",
		parameters: &[
			ScalarType::U8,
			ScalarType::U8,
			ScalarType::OptionalListHandle,
		],
		return_layout: &[
			ScalarType::U8,
			ScalarType::U8,
			ScalarType::OptionalListHandle,
		],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Job(echo),
	}];
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("JobEnum.hp");
	let image = directory.0.join("JobEnum.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Jobs;
import Test.Native;
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 value = 0;
    ReadResult Make(bool data) {
        if (data) {
            var bytes = new List<u8>();
            bytes.Add(42);
            return ReadResult.Buffer(move bytes);
        }
        return ReadResult.Failure(9);
    }
    public u32 Submit(bool data) {
        var request = Make(data);
        return match Job.Schedule(Echo, move request, completion: Complete) {
            Ok => 0,
            Error(rejected) => Recover(move rejected),
        };
    }
    u32 Recover(move Rejected<ReadResult, JobError> rejected) {
        return Read(move rejected.Payload);
    }
    u32 Read(move ReadResult result) {
        return match move result { Buffer(bytes) => bytes[0], Failure(code) => code };
    }
    void Complete(move ReadResult result) { value = Read(move result); }
    public u32 Current() { return value; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(&image).unwrap();
	let program = Program::load_with_bindings(&bytes, BINDINGS).unwrap();
	let mut app = VmApplication::new(ApplicationLimits {
		native_jobs: 1,
		event_handlers: 1,
		objects: 2,
		object_bytes: 32,
		..ApplicationLimits::default()
	})
	.unwrap();
	app.activate(&program).unwrap();
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let submit = find("State.Submit");
	let current = find("State.Current");
	for (boolean, expected) in [(1, 42), (0, 9)].into_iter().cycle().take(40) {
		assert_eq!(
			app.invoke_component(&program, submit, &[boolean]).unwrap(),
			Some(0)
		);
		assert_eq!(
			app.invoke_component(&program, submit, &[boolean]).unwrap(),
			Some(expected)
		);
		let (id, task) = app.take_native_job().unwrap();
		assert_eq!(
			app.complete_native_job(&program, id, execute_owned_job(id, task), 0)
				.unwrap(),
			Admission::Queued
		);
		assert!(app.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			app.invoke_component(&program, current, &[]).unwrap(),
			Some(expected)
		);
	}
}
fn execute_owned_job(
	id: hotpotato_vm::scheduler::JobId,
	task: hotpotato_vm::application::NativeJob,
) -> Result<hotpotato_vm::application::NativeJobResult, &'static str> {
	#[cfg(not(feature = "native-worker"))]
	{
		let _ = id;
		task.execute()
	}
	#[cfg(feature = "native-worker")]
	{
		use hotpotato_vm::{application::NativeJob, worker::NativeWorker};
		let mut worker = NativeWorker::spawn(NativeJob::execute).unwrap();
		worker.submit(id, task).unwrap();
		let deadline = std::time::Instant::now() + std::time::Duration::from_secs(2);
		loop {
			if let Some((completed, result)) = worker.poll() {
				assert_eq!(completed, id);
				break result.unwrap();
			}
			assert!(std::time::Instant::now() < deadline);
			std::thread::yield_now();
		}
	}
}

#[test]
fn project_timer_limits_require_explicit_restart_and_enforce_admission() {
	use hotpotato_vm::{
		Program,
		deployment::{Deployment, RESTART, RESTART_REQUIRED, UPLOAD},
	};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let src = directory.0.join("src");
	fs::create_dir(&src).unwrap();
	fs::copy(
		repository.join("examples/device/Timer.hp"),
		src.join("Timer.hp"),
	)
	.unwrap();

	let build = |timers| {
		let version = hotpotato_vm::product_version();
		let sdk = version.split('+').next().unwrap();
		fs::write(
			directory.0.join("hotpotato.toml"),
			format!("[project]\nname = \"limits\"\nversion = \"0.1.0\"\nsdk = \"{sdk}\"\ntype = \"application\"\nnamespace = \"Limits\"\n[limits]\ntimers = {timers}\n"),
		).unwrap();
		let output = compiler(repository)
			.arg("build")
			.arg(&directory.0)
			.output()
			.unwrap();
		assert!(
			output.status.success(),
			"{}",
			String::from_utf8_lossy(&output.stderr)
		);
		fs::read(directory.0.join("build/debug/limits.hpbc")).unwrap()
	};

	let original = build(1);
	assert_eq!(
		Program::load(&original).unwrap().resource_limits().timers,
		1
	);
	let mut deployment = Deployment::default();
	deployment
		.handle_at(UPLOAD, original.clone(), 1000)
		.unwrap();
	assert!(deployment.service(1100, |_| {}).unwrap());

	let denied = build(0);
	assert_eq!(Program::load(&denied).unwrap().resource_limits().timers, 0);
	assert_eq!(
		deployment
			.handle_at(UPLOAD, denied.clone(), 1150)
			.unwrap_err()
			.status(),
		RESTART_REQUIRED
	);
	assert!(deployment.service(1200, |_| {}).unwrap());
	assert!(deployment.handle_at(RESTART, denied, 1250).is_err());
	assert!(
		deployment
			.take_application_fault()
			.unwrap()
			.contains("TimerError.TimerLimit")
	);
	assert_eq!(deployment.next_wake(1250), None);
	deployment.handle_at(UPLOAD, original, 1300).unwrap();
	assert!(deployment.service(1400, |_| {}).unwrap());
}

#[test]
fn child_initialization_callbacks_are_bounded_and_only_receive_application_errors() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("ChildFailure.hp");
	let image = directory.0.join("ChildFailure.hpbc");
	let original = include_str!("fixtures/ChildFailure.hp");
	fs::write(&source, original).unwrap();
	compile(repository, &source, &image);
	let mut bytes = fs::read(image).unwrap();
	let program = hotpotato_vm::Program::load(&bytes).unwrap();
	let components = (0..)
		.take_while(|&index| program.component(index).is_some())
		.count();
	let layout_size = 4 + 32 * components;
	assert_eq!(&bytes[bytes.len() - layout_size..][..4], b"LAYO");
	let marker = bytes.split_off(bytes.len() - layout_size - 4);
	assert_eq!(&marker[..4], b"FAIL");
	let mut missing = bytes.clone();
	missing.extend_from_slice(&marker[4..]);
	assert!(hotpotato_vm::Program::load(&missing).is_err());
	for (sources, expected_count, expected_value, diagnostic) in [
		(1, b"1", b"42".as_slice(), "TimerError.InvalidDuration"),
		(0, b"0", b"0".as_slice(), "event source limit exceeded"),
	] {
		let mut deployment = Deployment::default();
		let mut candidate = bytes.clone();
		candidate.extend_from_slice(b"LIMT");
		candidate.push(3);
		for (id, value) in [(1, 0u32), (2, sources), (5, 1)] {
			candidate.push(id);
			candidate.extend_from_slice(&value.to_le_bytes());
		}
		candidate.extend_from_slice(&marker);
		deployment.handle_at(UPLOAD, candidate, 0).unwrap();
		assert_eq!(
			deployment
				.handle(INVOKE, b"RootState.Failures".to_vec())
				.unwrap(),
			expected_count
		);
		assert_eq!(
			deployment
				.handle(INVOKE, b"RootState.Last".to_vec())
				.unwrap(),
			expected_value
		);
		assert_eq!(
			deployment
				.handle(INVOKE, b"GoodState.Alive".to_vec())
				.unwrap(),
			b"7"
		);
		assert!(
			deployment
				.take_application_diagnostic()
				.unwrap()
				.contains(diagnostic)
		);
		assert!(deployment.take_application_fault().is_none());
	}
}

#[test]
fn full_depth_timer_initialization_and_rebuild_survive_release_replacement() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
		deployment::{Deployment, INVOKE, UPLOAD},
	};

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let project = directory.0.join("deep-lifecycle");
	let source = project.join("src/Main.hp");
	fs::create_dir_all(project.join("src")).unwrap();
	let original = include_str!("fixtures/DeepLifecycle.hp");
	fs::write(&source, original).unwrap();
	fs::write(
		project.join("hotpotato.toml"),
		format!(
			r#"
[project]
name = "deep-lifecycle"
version = "0.1.0"
sdk = "{}"
type = "application"
namespace = "DeepLifecycle"
"#,
			include_str!("../../sdk/VERSION").trim()
		),
	)
	.unwrap();
	let build = |configuration: &str| {
		let output = compiler(repository)
			.arg("build")
			.arg(&project)
			.args(["--configuration", configuration])
			.output()
			.unwrap();
		assert!(
			output.status.success(),
			"{}",
			String::from_utf8_lossy(&output.stderr)
		);
		fs::read(project.join(format!(
			"build/{}/deep-lifecycle.hpbc",
			configuration.to_lowercase()
		)))
		.unwrap()
	};

	let debug = build("Debug");
	let release = build("Release");
	let program = Program::load(&debug).unwrap();
	let mut application = VmApplication::new(ApplicationLimits::default()).unwrap();
	application.activate(&program).unwrap();
	let mut leaf = application.root().unwrap();
	for _ in 0..7 {
		assert_eq!(leaf.children().len(), 1);
		leaf = &leaf.children()[0];
	}
	assert!(leaf.children().is_empty());
	let leaf_id = leaf.id;
	let count = program
		.functions()
		.position(|function| function.name().ends_with(":DeepLifecycle.LeafState.Count"))
		.unwrap();

	for now in (50..=500).step_by(50) {
		while application.service(&program, now, |_| {}).unwrap() {}
	}
	let mut leaf = application.root().unwrap();
	for _ in 0..7 {
		leaf = &leaf.children()[0];
	}
	assert_eq!(leaf.id, leaf_id);
	assert_eq!(
		application.invoke_component(&program, count, &[]),
		Ok(Some(10))
	);

	let mut deployment = Deployment::default();
	deployment.handle_at(UPLOAD, debug.clone(), 0).unwrap();
	deployment.handle_at(UPLOAD, release, 1000).unwrap();
	assert!(
		deployment
			.handle(INVOKE, b"DeepLifecycle.LeafState.Count".to_vec())
			.is_err()
	);
	for now in (1050..=1500).step_by(50) {
		while deployment.service(now, |_| {}).unwrap() {}
	}
	assert!(deployment.take_application_fault().is_none());
	assert!(deployment.next_wake(1500).is_some());

	fs::write(&source, original.replace("Remaining = 5", "Remaining = 6")).unwrap();
	let over_depth = build("Release");
	assert!(deployment.handle_at(UPLOAD, over_depth, 1600).is_err());
	assert!(
		deployment
			.take_application_fault()
			.unwrap()
			.contains("component tree limit exceeded")
	);
	assert_eq!(deployment.next_wake(1600), None);
	deployment.handle_at(UPLOAD, debug, 1700).unwrap();
	assert_eq!(
		deployment
			.handle(INVOKE, b"DeepLifecycle.LeafState.Count".to_vec())
			.unwrap(),
		b"0"
	);
}

#[test]
fn immutable_strings_move_clone_and_use_distinct_enum_slots() {
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Strings.hp");
	let image = directory.0.join("Strings.hpbc");
	fs::write(
		&source,
		r#"
enum Choice { Text(string value), Bytes(List<u8> value), Both(List<u8> bytes, string text) }
enum Failure { Unavailable }

u32 Size(borrow string text) { return text.ByteLength; }
string Make() { return "\u00e4\U0001F600"; }
Result<string, Failure> TryText(bool ok) {
    if (!ok) { return Error(Failure.Unavailable); }
    return Ok(Make());
}
u32 Measure(bool ok) {
    var result = TryText(ok);
    return match move result { Ok(text) => text.ByteLength, Error(_) => 0 };
}
Choice Pair() {
    var data = new List<u8>();
    data.Add(7);
    return Choice.Both(move data, Make());
}
public u32 Run() {
    u32 count = 0;
    for (u32 i = 0; i < 100; i++) {
        var text = Make();
        var copy = text.Clone();
        var choice = Pair();
        count = count + match move choice {
            Text(value) => value.ByteLength,
            Bytes(value) => value.Length,
            Both(bytes, value) => bytes.Length + value.ByteLength,
        };
        if (text == copy) {
            if (text != "different") {
                count = count + Size(borrow copy) + Measure(true) + Measure(false);
            }
        }
    }
    return count;
}
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	expect(&image, &["Run"], "1900");
}

#[test]
fn string_job_ownership_and_rejection_preserve_utf8() {
	use hotpotato_vm::{
		NativeBinding, NativeInvoke, Program, ScalarType,
		application::{ApplicationLimits, NativeJobContext, VmApplication},
		memory::PackedString,
		scheduler::Admission,
	};
	fn echo(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
		let object = context.take_string(0)?.ok_or("missing string")?;
		assert_eq!(PackedString::detached(&object).unwrap(), "\u{e9}");
		context.set_result_string(0, object)
	}
	static BINDINGS: &[NativeBinding] = &[NativeBinding {
		name: "Test.Native.EchoText",
		parameters: &[ScalarType::StringHandle],
		return_layout: &[ScalarType::StringHandle],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Job(echo),
	}];
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("StringJob.hp");
	let image = directory.0.join("StringJob.hpbc");
	fs::write(&source, r#"
import Core.Components;
import Core.Events;
import Core.Jobs;
import Test.Native;
class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 count = 0;
    Result<void, Rejected<string, JobError>> Submit() {
        var request = "\u00e9";
        try Job.Schedule(EchoText, move request, completion: Event<string>.Connect(Consume).Connect(Observe, rank: 1));
        return Ok();
    }
    public u32 Run() {
        return match Submit() { Ok => 0, Error(rejected) => Recover(move rejected) };
    }
    u32 Recover(move Rejected<string, JobError> rejected) {
        var text = move rejected.Payload;
        return text.ByteLength;
    }
    void Observe(borrow string text) { count = count + text.ByteLength; }
    void Consume(move string text) { count = count + text.ByteLength; }
    public u32 Count() { return count; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#).unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(image).unwrap();
	let program = Program::load_with_bindings(&bytes, BINDINGS).unwrap();
	let mut app = VmApplication::new(ApplicationLimits {
		native_jobs: 1,
		event_handlers: 2,
		objects: 3,
		object_bytes: 32,
		..ApplicationLimits::default()
	})
	.unwrap();
	app.activate(&program).unwrap();
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	for iteration in 1..=25 {
		assert_eq!(
			app.invoke_component(&program, find("State.Run"), &[])
				.unwrap(),
			Some(0)
		);
		assert_eq!(
			app.invoke_component(&program, find("State.Run"), &[])
				.unwrap(),
			Some(2)
		);
		let (id, task) = app.take_native_job().unwrap();
		let result = execute_owned_job(id, task);
		assert_eq!(
			app.complete_native_job(&program, id, result, 0).unwrap(),
			Admission::Queued
		);
		assert!(app.service(&program, 0, |_| {}).unwrap());
		assert!(app.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			app.invoke_component(&program, find("State.Count"), &[])
				.unwrap(),
			Some(iteration * 4)
		);
	}
}

#[test]
fn timer_strings_cross_ranked_event_connections_without_leaking() {
	use hotpotato_vm::{
		Program,
		application::{ApplicationLimits, VmApplication},
	};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let image = directory.0.join("Strings.hpbc");
	compile(
		repository,
		&repository.join("examples/device/Strings.hp"),
		&image,
	);
	let bytes = fs::read(image).unwrap();
	let program = Program::load(&bytes).unwrap();
	let mut app = VmApplication::new(ApplicationLimits {
		objects: 5,
		object_bytes: 256,
		..ApplicationLimits::default()
	})
	.unwrap();
	app.activate(&program).unwrap();
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	for iteration in 1..=100 {
		for _ in 0..3 {
			assert!(app.service(&program, iteration * 50, |_| {}).unwrap());
		}
		assert_eq!(
			app.invoke_component(&program, find("TextState.Count"), &[])
				.unwrap(),
			Some(iteration)
		);
		assert_eq!(
			app.invoke_component(&program, find("TextState.ByteLength"), &[])
				.unwrap(),
			Some(6)
		);
	}
}

#[test]
fn target_sdk_declarations_require_selection_and_execute_on_matching_runtime() {
	use hotpotato_vm::{
		NativeBinding, NativeContext, NativeInvoke, ScalarType,
		deployment::{Deployment, INVOKE, UPLOAD},
	};

	fn probe(
		_: Option<&mut NativeContext<'_>>,
		arguments: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = arguments[0] + 1;
		Ok(())
	}

	static TARGET: &[NativeBinding] = &[NativeBinding {
		name: "Test.Target.Probe",
		parameters: &[ScalarType::U32],
		return_layout: &[ScalarType::U32],
		contextual: false,
		effects: 5,
		invoke: NativeInvoke::Direct(probe),
	}];

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Target.hp");
	let code = "import Core.Components; import Test.Target; class Root : StatelessComponent {} [EntryPoint] public ComponentDescription Start() { return new Root(); } public u32 Answer() { return Probe(<u32>41); }";
	fs::write(&source, code).unwrap();
	let image = directory.0.join("out.hpbc");

	for target in [None, Some("lilygo-t5-v2-4-q299-a")] {
		let mut command = compiler(repository);
		command
			.arg("compile")
			.arg(&source)
			.arg("--output")
			.arg(&image);
		if let Some(target) = target {
			command.arg("--target").arg(target);
		}

		let output = command.output().unwrap();
		assert!(!output.status.success());
		assert!(String::from_utf8_lossy(&output.stderr).contains("Test.Target"));
		assert!(!image.exists());
	}

	let output = compiler(repository)
		.arg("compile")
		.arg(&source)
		.args(["--target", "test-board", "--output"])
		.arg(&image)
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);

	let mut default = Deployment::default();
	assert!(default.handle(UPLOAD, fs::read(&image).unwrap()).is_err());
	let mut targeted = Deployment::with_target_bindings(TARGET, None).unwrap();
	targeted.handle(UPLOAD, fs::read(&image).unwrap()).unwrap();
	assert_eq!(targeted.handle(INVOKE, b"Answer".to_vec()).unwrap(), b"42");

	let project = directory.0.join("project");
	fs::create_dir_all(project.join("src")).unwrap();
	fs::write(project.join("src/Main.hp"), code).unwrap();
	let manifest = project.join("hotpotato.toml");
	let base = format!(
		"[project]\nname = \"targetapp\"\nversion = \"0.1.0\"\nsdk = \"{}\"\ntype = \"application\"\nnamespace = \"TargetApp\"\n",
		include_str!("../../sdk/VERSION").trim()
	);
	fs::write(&manifest, &base).unwrap();
	let build = compiler(repository)
		.arg("build")
		.arg(&project)
		.output()
		.unwrap();
	assert!(!build.status.success());
	let build = compiler(repository)
		.arg("build")
		.arg(&project)
		.args(["--target", "test-board"])
		.output()
		.unwrap();
	assert!(
		build.status.success(),
		"{}",
		String::from_utf8_lossy(&build.stderr)
	);
	fs::write(&manifest, format!("{base}target = \"test-board\"\n")).unwrap();
	let build = compiler(repository)
		.arg("build")
		.arg(&project)
		.output()
		.unwrap();
	assert!(
		build.status.success(),
		"{}",
		String::from_utf8_lossy(&build.stderr)
	);
	let project_image = project.join("build/debug/targetapp.hpbc");
	targeted
		.handle(UPLOAD, fs::read(&project_image).unwrap())
		.unwrap();
	assert_eq!(
		targeted
			.handle(INVOKE, b"TargetApp.Answer".to_vec())
			.unwrap(),
		b"42"
	);

	let previous = fs::read(&project_image).unwrap();
	fs::write(
		&manifest,
		format!("{base}target = \"lilygo-t5-v2-4-q299-a\"\n"),
	)
	.unwrap();
	let build = compiler(repository)
		.arg("build")
		.arg(&project)
		.output()
		.unwrap();
	assert!(!build.status.success());
	assert_eq!(fs::read(project_image).unwrap(), previous);
}

#[test]
fn http_sdk_job_transfers_owned_response_and_reports_typed_errors() {
	use hotpotato_vm::{
		NativeBinding, NativeInvoke, ScalarType,
		application::NativeJobContext,
		deployment::{Deployment, INVOKE, UPLOAD},
		memory::{PackedList, PackedString},
	};

	fn mock_get(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
		let url = context.take_string(0)?.ok_or("missing URL")?;
		let url = PackedString::detached(&url).unwrap();
		assert_eq!(context.argument_word(1)?, 1);
		let max = context.argument_word(2)? as usize;
		if url != "http://example.invalid/" {
			context.set_result_word(0, 1)?;
			return context.set_result_word(1, 0);
		}
		if max < 3 {
			context.set_result_word(0, 1)?;
			return context.set_result_word(1, 3);
		}
		let mut result = match context.allocate_list(&[ScalarType::U8], max) {
			Ok(result) => result,
			Err(_) => {
				context.set_result_word(0, 1)?;
				return context.set_result_word(1, 4);
			},
		};
		PackedList::detached_u8_mut(&mut result).unwrap()[..3].copy_from_slice(b"abc");
		PackedList::truncate_detached_u8(&mut result, 3).unwrap();
		context.set_result_word(0, 0)?;
		context.set_result_word(1, 404)?;
		context.set_result_list(2, result)
	}

	static TARGET: &[NativeBinding] = &[NativeBinding {
		name: "Device.Http.HttpClient.Get",
		parameters: &[ScalarType::StringHandle, ScalarType::U8, ScalarType::U32],
		return_layout: &[
			ScalarType::U8,
			ScalarType::U16,
			ScalarType::OptionalListHandle,
		],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Job(mock_get),
	}];
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Http.hp");
	let image = directory.0.join("Http.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Jobs;
import Device.Http;
import Device.Http.HttpClient;

public class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 value = 0;
    public u32 Submit(bool valid, u32 maximum) {
        var url = "http://example.invalid/";
        if (!valid) { url = "invalid"; }
        var request = new GetRequest {
            Url = move url,
            TimeoutSeconds = 1,
            MaximumResponseBytes = maximum,
        };
        return match Job.Schedule(Get, move request, completion: Complete) {
            Ok => 0,
            Error(rejected) => Recover(move rejected),
        };
    }
    u32 Recover(move Rejected<GetRequest, JobError> rejected) {
        return rejected.Payload.Url.ByteLength;
    }
    void Complete(move Result<HttpResponse, HttpError> response) {
        value = match move response {
            Ok(result) => result.Status + result.Body.Length,
            Error(error) => match error {
                InvalidRequest => 1001,
                Timeout => 1002,
                Transport => 1003,
                ResponseTooLarge => 1004,
                OutOfMemory => 1005,
            },
        };
    }
    public u32 Current() { return value; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#,
	)
	.unwrap();
	let output = compiler(repository)
		.arg("compile")
		.arg(&source)
		.args(["--target", "lilygo-t5-v2-4-q299-a", "--output"])
		.arg(&image)
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}",
		String::from_utf8_lossy(&output.stderr)
	);

	static OLD_TARGET: &[NativeBinding] = &[NativeBinding {
		name: "Device.Http.HttpClient.Get",
		parameters: &[ScalarType::StringHandle, ScalarType::U32, ScalarType::U32],
		return_layout: &[
			ScalarType::U8,
			ScalarType::U16,
			ScalarType::OptionalListHandle,
		],
		contextual: false,
		effects: 8,
		invoke: NativeInvoke::Job(mock_get),
	}];
	let mut old_device = Deployment::with_target_bindings(OLD_TARGET, None).unwrap();
	assert!(
		old_device
			.handle(UPLOAD, fs::read(&image).unwrap())
			.is_err()
	);
	let mut device = Deployment::with_target_bindings(TARGET, None).unwrap();
	device.handle(UPLOAD, fs::read(image).unwrap()).unwrap();
	for (valid, limit, expected) in [
		(true, 20, b"407".as_slice()),
		(false, 20, b"1001"),
		(true, 2, b"1004"),
		(true, 9000, b"1005"),
	]
	.into_iter()
	.cycle()
	.take(40)
	{
		let invocation = format!("State.Submit\0{}\0{limit}", u8::from(valid));
		assert_eq!(
			device.handle(INVOKE, invocation.into_bytes()).unwrap(),
			b"0"
		);
		let (id, task) = device.take_native_job().unwrap();
		device.complete_native_job(id, task.execute(), 0);
		assert!(device.service(0, |_| {}).unwrap());
		assert_eq!(
			device.handle(INVOKE, b"State.Current".to_vec()).unwrap(),
			expected
		);
	}
}

#[path = "../esp32/src/epaper/error.rs"]
mod display_error;
#[path = "../esp32/src/epaper/history.rs"]
mod display_history;
#[path = "../esp32/src/native_functions/display.rs"]
mod display_native;
#[path = "../esp32/src/epaper/raster.rs"]
mod display_raster;
#[path = "../esp32/src/epaper/refresh_kind.rs"]
mod display_refresh_kind;
#[path = "../esp32/src/native_functions/http_body.rs"]
mod http_body;
#[path = "../esp32/src/native_functions/http_error.rs"]
mod http_error;
#[path = "../esp32/src/native_functions/http_framing.rs"]
mod http_framing;
#[path = "../esp32/src/native_functions/http_get.rs"]
mod http_get;
#[path = "../esp32/src/native_functions/http_header_block.rs"]
mod http_header_block;
#[path = "../esp32/src/native_functions/http_header_error.rs"]
mod http_header_error;
#[path = "../esp32/src/native_functions/http_headers.rs"]
mod http_headers;
#[path = "../esp32/src/native_functions/http_request.rs"]
mod http_request;
#[path = "../esp32/src/native_functions/http_send.rs"]
mod http_send;
#[path = "../esp32/src/native_functions/http_transport.rs"]
mod http_transport;
mod epaper {
	use super::display_history::History;
	pub(crate) use super::{
		display_error as error, display_raster as raster, display_refresh_kind as refresh_kind,
	};
	use std::sync::Mutex;
	static HISTORY: Mutex<History> = Mutex::new(History::new());
	static OWNER: Mutex<Option<usize>> = Mutex::new(None);
	static FAILURE: Mutex<Option<error::DisplayError>> = Mutex::new(None);
	std::thread_local! {
		static OVERLAP_FRAME: std::cell::Cell<bool> = const { std::cell::Cell::new(false) };
	}

	pub(crate) fn expect_overlap_frame() {
		OVERLAP_FRAME.set(true);
	}

	pub(crate) fn reset() {
		*HISTORY.lock().unwrap() = History::new();
		*OWNER.lock().unwrap() = None;
		*FAILURE.lock().unwrap() = None;
	}

	pub(crate) fn fail_next(error: error::DisplayError) {
		*FAILURE.lock().unwrap() = Some(error);
	}

	pub(crate) fn present(
		frame: &[u8],
		force_full: bool,
	) -> Result<refresh_kind::RefreshKind, error::DisplayError> {
		assert_eq!(frame.len(), 4000);
		let pixel_black =
			|x: usize, y: usize| frame[(249 - x) * 16 + y / 8] & (0x80 >> (y % 8)) == 0;
		if OVERLAP_FRAME.replace(false) {
			assert!((121..125).all(|x| (22..26).all(|y| pixel_black(x, y))));
			assert!(!pixel_black(125, 22));
			return Ok(refresh_kind::RefreshKind::Full);
		}
		assert!(pixel_black(4, 4));
		assert!(pixel_black(11, 11));
		assert!(!pixel_black(3, 4));
		assert!(!pixel_black(12, 11));
		assert!(pixel_black(200, 100));
		assert!((12..132).any(|x| (20..60).any(|y| pixel_black(x, y))));
		// At scale four, punctuation dots must be solid 8x8 squares, not crosses.
		for (x, y) in [(68, 28), (68, 44), (140, 48)] {
			assert!((x..x + 8).all(|px| (y..y + 8).all(|py| pixel_black(px, py))));
			assert!(!pixel_black(x - 1, y + 3));
			assert!(!pixel_black(x + 8, y + 3));
		}
		assert!(
			frame
				.as_chunks::<16>()
				.0
				.iter()
				.all(|row| row[15] & 0x3f == 0x3f)
		);
		let mut owner = OWNER.lock().unwrap();
		let address = frame.as_ptr() as usize;
		assert_eq!(
			*owner.get_or_insert(address),
			address,
			"completion must return the original allocation"
		);
		HISTORY.lock().unwrap().present(frame, force_full, |_, _| {
			FAILURE.lock().unwrap().take().map_or(Ok(()), Err)
		})
	}

	pub(crate) fn button_pressed() -> bool {
		false
	}
}

mod native_functions {
	pub(crate) fn local_offset_minutes(
		_: Option<&mut hotpotato_vm::NativeContext<'_>>,
		_: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = (-330i64) as u64;
		Ok(())
	}
	pub(crate) fn ntp_configuration_revision(
		_: Option<&mut hotpotato_vm::NativeContext<'_>>,
		_: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = 3;
		Ok(())
	}
	pub(crate) fn ntp_server_name(
		context: &mut hotpotato_vm::NativeValueContext<'_>,
	) -> Result<(), &'static str> {
		let value = context
			.allocate_string("clock.example")
			.map_err(|_| "allocation failed")?;
		context.set_result_word(0, 0)?;
		context.set_result_string(2, value)
	}
	pub(crate) static CLOCK_MILLISECONDS: std::sync::atomic::AtomicU64 =
		std::sync::atomic::AtomicU64::new(1_798_660_800_000);
	pub(crate) fn utc_now_milliseconds(
		_: Option<&mut hotpotato_vm::NativeContext<'_>>,
		_: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		let value = CLOCK_MILLISECONDS.load(std::sync::atomic::Ordering::Relaxed);
		results[0] = u64::from(value == 0);
		results[1] = value;
		Ok(())
	}
	pub(crate) use super::display_native::*;
	pub(crate) use super::http_get::http_get;
	pub(crate) use super::http_headers::*;
	pub(crate) use super::http_send::http_send;

	pub(crate) fn wifi_is_connected(
		_: Option<&mut hotpotato_vm::NativeContext<'_>>,
		_: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = 1;
		Ok(())
	}
}
mod http_sdk_bindings {
	include!("../esp32/src/generated_bindings.rs");
}

#[test]
fn buffered_http_sdk_moves_requests_and_reads_typed_headers() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	use std::{
		io::{Read, Write},
		net::TcpListener,
		thread,
		time::Duration,
	};

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("HttpMessage.hp");
	let image = directory.0.join("HttpMessage.hpbc");
	let listener = TcpListener::bind("127.0.0.1:0").unwrap();
	let url = format!("http://{}/post", listener.local_addr().unwrap());
	let program = r#"
import Core.Components;
import Core.Jobs;
import Device.Http;
import Device.Http.HttpClient;
import Device.Http.HttpHeaders;

public class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 value = 0;
    Result<HttpRequest, HttpHeaderError> Build(bool extension) {
        var headers = try Create();
        try Add(borrow mutable headers, "X-Test", "first");
        try Add(borrow mutable headers, "X-Test", "second");
        var raw = new List<u8>();
        raw.Add(<u8>128);
        try AddBytes(borrow mutable headers, "X-Binary", move raw);
        if (Count(borrow headers) != 3) { return Error(HttpHeaderError.InvalidHeader); }
        var body = new List<u8>();
        body.Add(<u8>42);
        body.Add(<u8>0);
        body.Add(<u8>255);
        var method = HttpMethod.Post;
        if (extension) { method = HttpMethod.Custom("PROPFIND"); }
        return Ok(new HttpRequest {
            Method = move method,
            Url = "FIXTURE_URL",
            Headers = move headers,
            Body = HttpBody.Bytes(move body),
            TimeoutSeconds = 2,
            MaximumResponseHeaderBytes = 256,
            MaximumResponseBytes = 256,
        });
    }
    public u32 Submit(bool extension) {
        return match move Build(extension) {
            Ok(request) => Schedule(move request),
            Error(_) => 1000,
        };
    }
    u32 Schedule(move HttpRequest request) {
        return match Job.Schedule(Send, move request, completion: Complete) {
            Ok => 0,
            Error(rejected) => Reject(move rejected),
        };
    }
    u32 Reject(move Rejected<HttpRequest, JobError> rejected) {
        _ = move rejected;
        return 2000;
    }
    void Complete(move Result<HttpResponseMessage, HttpError> response) {
        value = match move response {
            Ok(message) => Observe(move message),
            Error(_) => 3000,
        };
    }
    u32 Observe(move HttpResponseMessage response) {
        var name = "x-reply";
        return response.Status + response.Body.Length + Count(borrow response.Headers)
            + HeaderByte(Find(borrow response.Headers, borrow name))
            + HeaderByte(At(borrow response.Headers, 2));
    }
    u32 HeaderByte(move Result<HttpHeader, HttpHeaderError> header) {
        return match move header {
            Ok(entry) => entry.Value[0],
            Error(_) => 4000,
        };
    }
    public u32 Current() { return value; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#;
	fs::write(&source, program.replace("FIXTURE_URL", &url)).unwrap();
	let output = compiler(repository)
		.arg("compile")
		.arg(&source)
		.args(["--target", "lilygo-t5-v2-4-q299-a", "--output"])
		.arg(&image)
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}\n{}",
		String::from_utf8_lossy(&output.stdout),
		String::from_utf8_lossy(&output.stderr)
	);
	let bytes = fs::read(image).unwrap();
	let mut malformed = bytes.clone();
	let marker = [0, 0, 2, 3, 1, 1];
	let start = malformed
		.windows(marker.len())
		.position(|window| window == marker)
		.unwrap();
	malformed[start + 3] = 2;
	let mut device = Deployment::with_target_bindings(http_sdk_bindings::BINDINGS, None).unwrap();
	assert!(device.handle(UPLOAD, malformed).is_err());
	device.handle(UPLOAD, bytes).unwrap();

	let server = thread::spawn(move || {
		for index in 0..40 {
			let (mut stream, _) = listener.accept().unwrap();
			stream
				.set_read_timeout(Some(Duration::from_secs(3)))
				.unwrap();
			let mut header = Vec::new();
			while !header.ends_with(b"\r\n\r\n") {
				let mut byte = [0];
				stream.read_exact(&mut byte).unwrap();
				header.push(byte[0]);
			}
			assert!(header.starts_with(if index % 2 == 0 {
				b"POST /post HTTP/1.1\r\n".as_slice()
			} else {
				b"PROPFIND /post HTTP/1.1\r\n"
			}));
			for field in [
				b"Content-Length: 3\r\n".as_slice(),
				b"X-Test: first\r\n",
				b"X-Test: second\r\n",
				b"X-Binary: \x80\r\n",
			] {
				assert!(header.windows(field.len()).any(|window| window == field));
			}
			let mut body = [0; 3];
			stream.read_exact(&mut body).unwrap();
			assert_eq!(body, [42, 0, 255]);
			stream.write_all(b"HTTP/1.1 201 Created\r\nContent-Length: 3\r\nX-Reply: yes\r\nX-Reply: later\r\n\r\nabc").unwrap();
		}
	});
	for index in 0..40 {
		assert_eq!(
			device
				.handle(INVOKE, format!("State.Submit\0{}", index % 2).into_bytes())
				.unwrap(),
			b"0"
		);
		let (id, task) = device.take_native_job().unwrap();
		device.complete_native_job(id, task.execute(), 0);
		assert!(device.service(0, |_| {}).unwrap());
		assert_eq!(
			device.handle(INVOKE, b"State.Current".to_vec()).unwrap(),
			b"436"
		);
	}
	server.join().unwrap();
}

#[test]
fn display_sdk_reuses_canvas_across_present_jobs() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Display.hp");
	let image = directory.0.join("Display.hpbc");
	fs::write(&source, r#"
import Core.Components;
import Core.Jobs;
import Device.Display;
import Device.Display.Canvas;
import Device.Display.Epaper;

public class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 count = 0;
    u32 last = 0;

    public u32 StartFrames() {
        return match move Create() {
            Ok(canvas) => Send(move canvas),
            Error(_) => 100,
        };
    }

    u32 Send(move Canvas canvas) {
        Clear(borrow mutable canvas, PixelColor.White);
        FillRectangle(borrow mutable canvas, <u16>4, <u16>4, <u16>8, <u16>8, PixelColor.Black);
        SetPixel(borrow mutable canvas, <u16>200, <u16>100, PixelColor.Black);
        var label = "12:34.";
        _ = DrawText(borrow mutable canvas, <u16>12, <u16>20, borrow label, <u8>4, PixelColor.Black);
        if (count > 1) {
            FillRectangle(borrow mutable canvas, <u16>80, <u16>90, <u16>8, <u16>8, PixelColor.Black);
        }
        var mode = RefreshMode.Auto;
        if (count == 5) { mode = RefreshMode.Full; }
        var request = new PresentRequest { Frame = move canvas, Mode = mode };
        return match Job.Schedule(Present, move request, completion: Complete) {
            Ok => 0,
            Error(rejected) => Reject(move rejected),
        };
    }

    u32 Reject(move Rejected<PresentRequest, JobError> rejected) {
        _ = move rejected;
        return 200;
    }

    void Complete(move PresentResult result) {
        last = match result.Outcome {
            Ok(info) => match info.Kind { Unchanged => 1, Full => 2, Partial => 3 },
            Error(_) => 100,
        };
        count++;
        if (count < 7) {
            _ = Send(move result.Frame);
        } else {
            _ = move result.Frame;
        }
    }

    public u32 Last() { return last; }
    public u32 Count() { return count; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#).unwrap();
	let output = compiler(repository)
		.arg("compile")
		.arg(&source)
		.args(["--target", "lilygo-t5-v2-4-q299-a", "--output"])
		.arg(&image)
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}\n{}",
		String::from_utf8_lossy(&output.stdout),
		String::from_utf8_lossy(&output.stderr)
	);
	let mut device = Deployment::with_target_bindings(http_sdk_bindings::BINDINGS, None).unwrap();
	device.handle(UPLOAD, fs::read(image).unwrap()).unwrap();
	assert_eq!(
		device
			.handle(INVOKE, b"State.StartFrames".to_vec())
			.unwrap(),
		b"0"
	);
	epaper::reset();
	for (index, expected) in [b"2".as_slice(), b"1", b"100", b"2", b"1", b"100", b"2"]
		.into_iter()
		.enumerate()
	{
		match index {
			2 => epaper::fail_next(display_error::DisplayError::Io),
			5 => epaper::fail_next(display_error::DisplayError::Unavailable),
			_ => {},
		}
		let (id, task) = device.take_native_job().unwrap();
		device.complete_native_job(id, task.execute(), 0);
		assert!(device.service(0, |_| {}).unwrap());
		assert_eq!(
			device.handle(INVOKE, b"State.Last".to_vec()).unwrap(),
			expected
		);
		assert_eq!(
			device.handle(INVOKE, b"State.Count".to_vec()).unwrap(),
			(index + 1).to_string().as_bytes()
		);
	}
	assert!(device.take_native_job().is_none());

	let inaccessible = fs::read_to_string(&source).unwrap().replace(
		"Clear(borrow mutable canvas, PixelColor.White);",
		"_ = canvas.Data.Length;",
	);
	fs::write(&source, inaccessible).unwrap();
	let result = compiler(repository)
		.arg("compile")
		.arg(&source)
		.args(["--target", "lilygo-t5-v2-4-q299-a", "--output"])
		.arg(directory.0.join("Private.hpbc"))
		.output()
		.unwrap();
	assert!(!result.status.success());
	let diagnostic = format!(
		"{}\n{}",
		String::from_utf8_lossy(&result.stdout),
		String::from_utf8_lossy(&result.stderr)
	);
	assert!(
		diagnostic.contains("inaccessible struct member 'Data'"),
		"{diagnostic}"
	);
}

#[test]
fn edited_display_while_worker_owns_previous_canvas() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Overlap.hp");
	let image = directory.0.join("Overlap.hpbc");
	let program = r#"
import Core.Components;
import Core.Jobs;
import Device.Display;
import Device.Display.Canvas;
import Device.Display.Epaper;
public class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    public bool Draw() {
        return match move Create() {
            Ok(canvas) => PresentFrame(move canvas),
            Error(_) => false,
        };
    }
    bool PresentFrame(move Canvas canvas) {
        FillRectangle(borrow mutable canvas, 121, 22, SIZE, SIZE, PixelColor.Black);
        var label = "UTC";
        _ = DrawText(borrow mutable canvas, 140, 72, borrow label, 2, PixelColor.Black);
        var request = new PresentRequest { Frame = move canvas, Mode = RefreshMode.Auto };
        return match Job.Schedule(Present, move request, completion: Complete) {
            Ok => true,
            Error(rejected) => Reject(move rejected),
        };
    }
    bool Reject(move Rejected<PresentRequest, JobError> rejected) {
        _ = move rejected;
        return false;
    }
    void Complete(move PresentResult result) { _ = move result; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#;
	let compile = |size| {
		fs::write(&source, program.replace("SIZE", size)).unwrap();
		let result = compiler(repository)
			.arg("compile")
			.arg(&source)
			.args(["--target", "lilygo-t5-v2-4-q299-a", "--output"])
			.arg(&image)
			.output()
			.unwrap();
		assert!(
			result.status.success(),
			"{} {}",
			String::from_utf8_lossy(&result.stdout),
			String::from_utf8_lossy(&result.stderr)
		);
		fs::read(&image).unwrap()
	};
	let mut device = Deployment::with_target_bindings(http_sdk_bindings::BINDINGS, None).unwrap();
	device.handle(UPLOAD, compile("4")).unwrap();
	assert_eq!(
		device.handle(INVOKE, b"State.Draw".to_vec()).unwrap(),
		b"true"
	);
	let (job, task) = device.take_native_job().unwrap();
	let replacement = compile("6");
	let previous = device.active_fingerprint();
	assert!(matches!(
		device.handle(UPLOAD, replacement.clone()),
		Err(hotpotato_vm::deployment::DeploymentError::Busy)
	));
	assert_eq!(device.active_fingerprint(), previous);
	epaper::expect_overlap_frame();
	device.complete_native_job(job, task.execute(), 0);
	device.handle(UPLOAD, replacement).unwrap();
	assert_ne!(device.active_fingerprint(), previous);
	assert_eq!(
		device.handle(INVOKE, b"State.Draw".to_vec()).unwrap(),
		b"true"
	);
	assert!(device.take_application_fault().is_none());
}

#[test]
fn device_time_sdk_returns_typed_unavailability_and_converts_calendar() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Clock.hp");
	let image = directory.0.join("Clock.hpbc");
	fs::write(
		&source,
		r#"
import Core.Components;
import Core.Time;
import Device.Time;

class Application : StatelessComponent {}
[EntryPoint] public ComponentDescription Start() { return new Application(); }

public u64 Now() {
    return match UtcNowMilliseconds() {
        Ok(value) => value,
        Error(_) => <u64>0,
    };
}
public u64 Calendar(u64 milliseconds, i32 offset) {
    return match FromUnixMillisecondsWithOffset(milliseconds, offset) {
        Ok(date) => (u64)date.Year * 10000000000 + (u64)date.Month * 100000000
            + (u64)date.Day * 1000000 + (u64)date.Hour * 10000
            + (u64)date.Minute * 100 + (u64)date.Second,
        Error(_) => <u64>0,
    };
}
public u64 RoundTrip(u64 milliseconds, i32 offset) {
    return match FromUnixMillisecondsWithOffset(milliseconds, offset) {
        Ok(date) => RoundTripOffset(date),
        Error(_) => <u64>0,
    };
}
u64 RoundTripOffset(DateTimeOffset date) {
    return match OffsetToUnixMilliseconds(date) {
        Ok(value) => value,
        Error(_) => <u64>0,
    };
}
public u64 UtcRoundTrip(u64 milliseconds) {
    return match FromUnixMilliseconds(milliseconds) {
        Ok(date) => UtcConvert(date),
        Error(_) => <u64>0,
    };
}
u64 UtcConvert(DateTime date) {
    return match ToUnixMilliseconds(date) {
        Ok(value) => value,
        Error(_) => <u64>0,
    };
}
public u32 ServerNameLength() {
    return match move NtpServerName() {
        Ok(name) => name.ByteLength,
        Error(_) => 0,
    };
}
public u32 ServerRevision() { return NtpConfigurationRevision(); }
public i32 LocalOffset() { return LocalOffsetMinutes(); }
public u16 Millisecond() {
    return match FromUnixMilliseconds(951868799999) {
        Ok(date) => date.Millisecond,
        Error(_) => <u16>0,
    };
}
"#,
	)
	.unwrap();
	let output = compiler(repository)
		.arg("compile")
		.arg(&source)
		.args(["--target", "lilygo-t5-v2-4-q299-a", "--output"])
		.arg(&image)
		.output()
		.unwrap();
	assert!(
		output.status.success(),
		"{}\n{}",
		String::from_utf8_lossy(&output.stdout),
		String::from_utf8_lossy(&output.stderr)
	);
	let mut device = Deployment::with_target_bindings(http_sdk_bindings::BINDINGS, None).unwrap();
	device.handle(UPLOAD, fs::read(image).unwrap()).unwrap();
	assert_eq!(
		device.handle(INVOKE, b"Now".to_vec()).unwrap(),
		b"1798660800000"
	);
	native_functions::CLOCK_MILLISECONDS.store(0, Ordering::Relaxed);
	assert_eq!(device.handle(INVOKE, b"Now".to_vec()).unwrap(), b"0");
	native_functions::CLOCK_MILLISECONDS.store(1_798_660_800_000, Ordering::Relaxed);
	for (request, expected) in [
		("Calendar\x00951868799999\x000", "20000229235959"),
		("Calendar\x00951868799999\x0060", "20000301005959"),
		("Calendar\x004107542400000\x00-60", "21000228230000"),
		("Calendar\x000\x00-60", "19691231230000"),
		("Calendar\x00253402300799999\x0060", "0"),
		("Calendar\x000\x001440", "0"),
		("Millisecond", "999"),
		("RoundTrip\x00951868799999\x0060", "951868799999"),
		("RoundTrip\x004107542400000\x00-60", "4107542400000"),
		("UtcRoundTrip\x00253402300799999", "253402300799999"),
		("ServerNameLength", "13"),
		("ServerRevision", "3"),
		("LocalOffset", "-330"),
	] {
		assert_eq!(
			device.handle(INVOKE, request.as_bytes().to_vec()).unwrap(),
			expected.as_bytes()
		);
	}
}

#[path = "../esp32/src/clock_server.rs"]
mod clock_server;

#[test]
fn absolute_source_jobs_accept_utc_calendar_and_owned_deadlines() {
	use hotpotato_vm::{
		NativeBinding, NativeInvoke, Program, ScalarType,
		application::{ApplicationLimits, NativeJob, NativeJobContext, VmApplication},
	};
	fn add(
		_: Option<&mut hotpotato_vm::NativeContext<'_>>,
		arguments: &[u64],
		results: &mut [u64],
	) -> Result<(), &'static str> {
		results[0] = arguments[0] + arguments[1];
		Ok(())
	}
	fn echo(context: &mut NativeJobContext<'_>) -> Result<(), &'static str> {
		let text = context.take_string(0)?.ok_or("missing request")?;
		context.set_result_string(0, text)
	}
	static BINDINGS: &[NativeBinding] = &[
		NativeBinding {
			name: "Test.Native.Add",
			parameters: &[ScalarType::U32, ScalarType::U32],
			return_layout: &[ScalarType::U32],
			contextual: false,
			effects: 8,
			invoke: NativeInvoke::Direct(add),
		},
		NativeBinding {
			name: "Test.Native.EchoText",
			parameters: &[ScalarType::StringHandle],
			return_layout: &[ScalarType::StringHandle],
			contextual: false,
			effects: 8,
			invoke: NativeInvoke::Job(echo),
		},
	];

	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("Scheduled.hp");
	let image = directory.0.join("Scheduled.hpbc");
	fs::write(&source, r#"
import Core.Components;
import Core.Jobs;
import Core.Time;
import Test.Native;

class Root : StatefulComponent<State> {}
class State : ComponentState<Root, void> {
    u32 value = 0;
    public u32 SubmitUtc(u64 deadline) {
        var request = new Request { Value = 20, Increment = 2 };
        return match Job.Schedule(Add, request, at: deadline, completion: Complete) {
            Ok => 0,
            Error(rejected) => RejectedRequest(rejected),
        };
    }
    public u32 SubmitDate(u16 year, u8 month, u8 day) {
        var date = new DateTime { Year = year, Month = month, Day = day, Hour = 0, Minute = 0, Second = 0, Millisecond = 0 };
        var request = new Request { Value = 4, Increment = 2 };
        return match Job.Schedule(Add, request, at: date, completion: Complete) {
            Ok => 0,
            Error(rejected) => RejectedRequest(rejected),
        };
    }
    public u32 SubmitOffset() {
        var date = new DateTimeOffset {
            Year = 1970, Month = 1, Day = 1, Hour = 1, Minute = 0, Second = 0, Millisecond = 500, OffsetMinutes = 60,
        };
        var request = new Request { Value = 10, Increment = 2 };
        return match Job.Schedule(Add, request, at: date, completion: Complete) {
            Ok => 0,
            Error(rejected) => RejectedRequest(rejected),
        };
    }
    u32 RejectedRequest(Rejected<Request, JobError> rejected) {
        return match rejected.Error {
            InvalidDeadline => rejected.Payload.Value,
            QueueFull => 999,
            JobQueueFull => 999,
            OutOfMemory => 999,
        };
    }
    public u32 SubmitOwned(u64 deadline) {
        var request = "abc";
        return match move Job.Schedule(EchoText, move request, at: deadline, completion: TextComplete) {
            Ok => 0,
            Error(rejected) => RejectedText(move rejected),
        };
    }
    u32 RejectedText(move Rejected<string, JobError> rejected) {
        u32 reason = match rejected.Error { InvalidDeadline => 0, QueueFull => 999, JobQueueFull => 999, OutOfMemory => 999 };
        var text = move rejected.Payload;
        return text.ByteLength + reason;
    }
    void Complete(u32 result) { value = result; }
    void TextComplete(move string text) { value = text.ByteLength; }
    public u32 Read() { return value; }
}
[EntryPoint] public ComponentDescription Start() { return new Root(); }
"#).unwrap();
	compile(repository, &source, &image);
	let bytes = fs::read(image).unwrap();
	let marker = bytes
		.windows(4)
		.position(|window| window == b"JUTC")
		.expect("absolute job marker");
	let mut invalid = bytes.clone();
	invalid.drain(marker..marker + 4);
	assert!(Program::load_with_bindings(&invalid, BINDINGS).is_err());
	let program = Program::load_with_bindings(&bytes, BINDINGS).unwrap();
	let mut app = VmApplication::new(ApplicationLimits::default()).unwrap();
	app.activate(&program).unwrap();
	let find = |name| program.functions().position(|f| f.name() == name).unwrap();
	let submit = find("State.SubmitUtc");
	let date = find("State.SubmitDate");
	let offset = find("State.SubmitOffset");
	let owned = find("State.SubmitOwned");
	let read = find("State.Read");
	assert_eq!(
		app.invoke_component(&program, submit, &[1000]).unwrap(),
		Some(0)
	);
	assert_eq!(
		app.invoke_component(&program, date, &[1970, 1, 1]).unwrap(),
		Some(0)
	);
	assert_eq!(
		app.invoke_component(&program, offset, &[]).unwrap(),
		Some(0)
	);
	assert_eq!(
		app.invoke_component(&program, date, &[2100, 2, 29])
			.unwrap(),
		Some(4)
	);
	assert_eq!(
		app.invoke_component(&program, owned, &[u64::MAX]).unwrap(),
		Some(3)
	);
	assert_eq!(
		app.invoke_component(&program, owned, &[2000]).unwrap(),
		Some(0)
	);
	assert!(app.take_native_job_at(None).is_none());
	assert_eq!(app.next_job_delay(None), None);
	for (utc, expected) in [(0, 6), (500, 12), (1000, 22), (2000, 3)] {
		let (id, task) = app.take_native_job_at(Some(utc)).expect("eligible job");
		app.complete_native_job(&program, id, NativeJob::execute(task), 0)
			.unwrap();
		assert!(app.service(&program, 0, |_| {}).unwrap());
		assert_eq!(
			app.invoke_component(&program, read, &[]).unwrap(),
			Some(expected)
		);
	}
	assert!(app.take_native_job_at(Some(3000)).is_none());
}

#[path = "../esp32/src/clock_offset.rs"]
mod clock_offset;

#[test]
fn scoped_outcomes_release_owned_payloads_and_locals_on_every_exit() {
	let repository = Path::new(env!("CARGO_MANIFEST_DIR")).parent().unwrap();
	let directory = FixtureDirectory::new();
	let source = directory.0.join("ScopedOutcomes.hp");
	let image = directory.0.join("ScopedOutcomes.hpbc");
	fs::write(
		&source,
		r#"
Result<string, List<u8>> Read(bool ok) {
    if (ok) { return Ok("hello"); }
    var error = new List<u8>();
    error.Add(7);
    return Error(move error);
}
u32 Answer(bool ok) {
    return do {
        var owned = "temporary";
        var value = try Read(ok);
        _ = owned.ByteLength;
        yield move value;
    } match {
        Ok(value) => value.ByteLength,
        Error(List<u8> error) => {
            yield error.Length;
        },
    };
}
public u32 Run() {
    var count = <u32>0;
    for (u32 i = 0; i < 100; i++) {
        count = count + Answer(true) + Answer(false);
    }
    return count;
}
"#,
	)
	.unwrap();
	compile(repository, &source, &image);
	expect(&image, &["Run"], "600");
}

#[test]
fn scoped_outcomes_and_inferred_borrows_preserve_public_state_properties() {
	use hotpotato_vm::deployment::{Deployment, INVOKE, UPLOAD};
	let runtime = Path::new(env!("CARGO_MANIFEST_DIR"));
	let repository = runtime.parent().unwrap();
	let directory = FixtureDirectory::new();
	let image = directory.0.join("ScopedBorrowProperties.hpbc");
	compile(
		repository,
		&runtime.join("tests/fixtures/ScopedBorrowProperties.hp"),
		&image,
	);
	let mut deployment = Deployment::default();
	deployment.handle(UPLOAD, fs::read(image).unwrap()).unwrap();
	for _ in 0..100 {
		for (request, expected) in [
			(b"RootState.Run\x001\x001".as_slice(), b"42".as_slice()),
			(b"RootState.Run\x000\x001", b"1"),
			(b"RootState.Run\x001\x000", b"2"),
		] {
			assert_eq!(
				deployment.handle(INVOKE, request.to_vec()).unwrap(),
				expected
			);
			assert_eq!(
				deployment
					.handle(INVOKE, b"RootState.Last".to_vec())
					.unwrap(),
				expected
			);
		}
	}
}
