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

See the [bytecode specification](../docs/bytecode.md). This library executes the scalar subset of the language; the native services, component lifecycle and hot reload are separate work.

## ESP32 resident firmware

The `esp32` binary crate links the same VM with ESP-IDF and exposes a USB serial deployment service. It starts with no application in RAM; ordinary uploads never write firmware flash.

Install the [ESP Rust toolchain](https://docs.espressif.com/projects/rust/book/getting-started/toolchain.html) using `espup install --targets esp32 --std` and install the linker wrapper with `cargo install ldproxy --locked`. Load the environment exported by espup. The crate selects the installed `esp` toolchain, targets `xtensa-esp32-espidf`, and pins the ESP-IDF release in Cargo configuration. The ESP-IDF Rust binding is pinned to the upstream fix for the [libc compatibility issue](https://github.com/esp-rs/esp-idf/issues/673) until a published release contains it.

On Windows, ESP-IDF imposes a short build-output path. Create an ignored `runtime/esp32/.cargo/local.toml` with a dedicated short absolute path, for example:

```toml
[build]
target-dir = "C:/hp-esp"
```

Restart your IDE after installing the ESP toolchain, or open `runtime/Cargo.toml` separately for ordinary VM development. Build the resident firmware:

```sh
cd runtime/esp32
cargo build --locked --release
```

The firmware is `target/xtensa-esp32-espidf/release/hotpotato-esp32` (or relative to your configured target directory). Flash it once using ESP-IDF-compatible flashing tools and the generated bootloader, partition table and app image. **Flashing replaces the existing firmware.** Consult the generated `flasher_args.json` for the board's offsets and flash configuration.

After the runtime is installed, return to the repository root and use:

```sh
dotnet run --project src/HotPotato.Cli -c Release -- upload examples/basics/Fibonacci.hp --port COM3
dotnet run --project src/HotPotato.Cli -c Release -- invoke Fibonacci 10 --port COM3
```

Replace `COM3` with your own serial port. The runtime replies with `55`. Compile and upload another source file to replace the application without reflashing; disconnecting the serial client does not discard the image, but resetting the ESP32 does. The current endpoint is a scalar function invocation service, not the complete event-driven component runtime.

See the [USB deployment protocol](../docs/deployment-protocol.md) for wire details and failure behavior.
