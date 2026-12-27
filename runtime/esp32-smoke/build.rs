use std::{env, fs, path::PathBuf};

fn main() {
	embuild::espidf::sysenv::output();
	let image = PathBuf::from("../target/Fibonacci.hpbc");
	println!("cargo:rerun-if-changed={}", image.display());
	let out = PathBuf::from(env::var_os("OUT_DIR").expect("Cargo provides OUT_DIR"));
	fs::copy(image, out.join("Fibonacci.hpbc"))
		.expect("Compile Fibonacci.hp to runtime/target/Fibonacci.hpbc first");
}
