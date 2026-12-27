# Hot Potato runtime

The runtime is a portable Rust library and a small host executable. The library uses `no_std` and `alloc`, has no external dependencies, and forbids unsafe code. An ESP-IDF firmware adapter can provide the allocator, serial transport and native services without changing the execution engine.

## Build and run on the host

From the repository root:

```sh
cargo build --manifest-path runtime/Cargo.toml --release
dotnet run --project src/HotPotato.Cli -c Release -- compile examples/basics/Fibonacci.hp --output runtime/target/Fibonacci.hpbc
```

On Windows:

```powershell
runtime/target/release/hotpotato-vm.exe runtime/target/Fibonacci.hpbc Fibonacci 10
```

On Unix, omit the `.exe` suffix. The result is `55`.

Use `cargo test --manifest-path runtime/Cargo.toml --release` for arithmetic, malformed images, VM limits, and end-to-end execution of the actual C# compiler output. `cargo test --manifest-path runtime/Cargo.toml --lib` runs only the library tests.

## How it works

| Module | Responsibility |
| --- | --- |
| `src/bytecode/program.rs`, `function.rs`, `reader.rs` | Read the binary format, validate declarations and instruction boundaries, and borrow code directly from the image. |
| `src/instruction.rs` and `instruction/binary_operator.rs` | Decode raw opcodes and operands into typed Rust instruction variants. |
| `src/scalar.rs` | Define scalar type IDs, canonical 64-bit values, checked conversions and arithmetic. |
| `src/vm/machine.rs` (with frame, limits and error types in separate files) | Execute instructions with bounded operand, local and call-frame storage. |
| `src/main.rs` | Host-specific file loading, function-name selection, argument parsing and result/error reporting. |

An application image contains functions with their signatures, typed slots and instruction bytes. The loader makes function metadata available without copying the code. Each invocation starts with its arguments in local slots. The operand stack contains temporary 64-bit values; a `load.local` pushes a value and a `store.local` pops one into a slot. Arithmetic consumes operands and pushes its checked result. Type information is carried by instructions and slot declarations, not by a tag on every operand.

The program counter identifies the next byte offset in the current function. Branches change that offset; a call creates a VM frame with its own local-slot and operand-stack bases. The caller's program counter remains in the previous frame. Return releases the callee's locals and leaves its result on the caller's stack. This is explicit VM bookkeeping rather than recursive calls on the native stack.

Errors report a function index and instruction offset. Resource limits, invalid value ranges, division by zero and checked overflow produce errors rather than silently continuing. The compiler's separate source map can later correlate such offsets to application source.

See the [bytecode specification](../docs/bytecode.md). This library executes the scalar subset of the language; the native services, component lifecycle, upload protocol and hot reload are separate work.

## ESP32 smoke firmware

`esp32-smoke` is a separate binary crate for cross-toolchain verification. It embeds compiler-produced Fibonacci bytecode to check the shared core can be linked with ESP-IDF; this is not the resident deployment mechanism.

Install the [ESP Rust toolchain](https://docs.espressif.com/projects/rust/book/getting-started/toolchain.html) using `espup install --targets esp32 --std` and install the linker wrapper with `cargo install ldproxy --locked`. The smoke crate selects the installed `esp` toolchain, targets `xtensa-esp32-espidf`, and pins the ESP-IDF release in Cargo configuration. The ESP-IDF Rust binding is pinned to the upstream fix for the [libc compatibility issue](https://github.com/esp-rs/esp-idf/issues/673) until a published release contains it. The build obtains the ESP-IDF C toolchain and SDK through its official bindings.

On Windows, ESP-IDF imposes a short build-output path. Create an ignored `runtime/esp32-smoke/.cargo/local.toml` with a short dedicated absolute path on a drive of your choice. For example:

```toml
[build]
target-dir = "C:/hp-esp"
```

The project configuration loads this optional local file, so Cargo and IDEs use the same path. Restart the IDE after toolchain installation if its environment has not picked up the ESP toolchain, or open the host `runtime/Cargo.toml` separately for ordinary VM development.

Generate the fixture using the host compile command above, then build (no flashing is performed):

```sh
cd runtime/esp32-smoke
cargo build --release
```
