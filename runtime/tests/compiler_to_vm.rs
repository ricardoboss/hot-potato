use std::{
	env, fs,
	path::{Path, PathBuf},
	process::{Command, Output},
	time::{SystemTime, UNIX_EPOCH},
};

struct FixtureDirectory(PathBuf);

impl FixtureDirectory {
	fn new() -> Self {
		let stamp = SystemTime::now()
			.duration_since(UNIX_EPOCH)
			.unwrap()
			.as_nanos();
		let path =
			env::temp_dir().join(format!("hotpotato-vm-tests-{}-{stamp}", std::process::id()));
		fs::create_dir(&path).unwrap();

		Self(path)
	}
}

impl Drop for FixtureDirectory {
	fn drop(&mut self) {
		let _ = fs::remove_dir_all(&self.0);
	}
}

fn compile(repository: &Path, source: &Path, destination: &Path) {
	let output = Command::new("dotnet")
		.args(["run", "--project"])
		.arg(repository.join("src/HotPotato.Cli"))
		.args(["-c", "Release", "--", "compile"])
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
[Stateful]
class Counter {
	i32 count = 10;
	i32 step = 2;

	[NonBlocking]
	public i32 Tick() {
		AddStep();
		return count;
	}

	[NonBlocking]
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
	let layout = &program.components()[0];
	assert_eq!(layout.name(), "Counter");
	let mut a = layout.allocate_state().unwrap();
	let mut b = layout.allocate_state().unwrap();
	assert_eq!(a, vec![10, 2]);
	let tick = program
		.functions()
		.iter()
		.position(|function| function.name() == "Counter.Tick")
		.unwrap();
	let read = program
		.functions()
		.iter()
		.position(|function| function.name() == "Counter.Read")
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
		format!("i32 Unrelated() {{ return 42; }}\n{original}"),
	)
	.unwrap();
	let reordered_image = directory.0.join("Reordered.hpbc");
	compile(repository, &reordered_source, &reordered_image);
	let reordered_bytes = fs::read(reordered_image).unwrap();
	let reordered = hotpotato_vm::Program::load(&reordered_bytes).unwrap();
	assert_eq!(
		program.components()[0].code_identity(),
		reordered.components()[0].code_identity()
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
		program.components()[0].code_identity(),
		changed.components()[0].code_identity()
	);
	assert_eq!(changed.remap_component_method(&program, tick), None);
}
