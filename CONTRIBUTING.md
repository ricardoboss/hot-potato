# Contributing to Hot Potato

Install .NET 11, Java and Rust. See [build from source](website/content/reference/build-from-source.md) for prerequisites and hardware setup.

```sh
dotnet build src/HotPotato.Cli -c Release
cargo build --manifest-path runtime/Cargo.toml --release
dotnet test .github/ci/Tests.slnf -c Release
cargo test --manifest-path runtime/Cargo.toml --release --locked
```

Use [the CLI reference](website/content/tools/cli.md) for development commands. See the [Zed extension](editors/zed), [website](website), [runtime](runtime), and [benchmarks](benchmarks) for their respective workflows.

## Code and SDK

Regenerate and check the native binding catalog when changing SDK bindings:

```sh
dotnet run --file tools/GenerateBindings.cs
dotnet run --file tools/GenerateBindings.cs -- --check
```

To reformat C# source:

```sh
dotnet tool restore
dotnet jb cleanupcode HotPotato.slnx "--profile=Built-in: Reformat Code" --no-build "--include=**/*.cs"
```

Keep [architecture decisions](docs/adr), [TODO](TODO.md), and [changelog](CHANGELOG.md) current. Update the affected website pages and examples with each user-facing change.

## Releases

See [packaging](packaging/README.md) for Windows bundles and clean-install acceptance, and [publishing releases](docs/releasing.md) for CI, release tags and versioned documentation.
