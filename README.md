# Hot Potato

A statically typed programming language and live-programmable runtime for embedded devices.
Write, run and update applications without rebuilding or reflashing the entire firmware every time.

[Documentation](https://hot-potato.ricardoboss.dev/) · [Downloads](https://github.com/ricardoboss/hot-potato/releases) · [Examples](examples)

## Try it

Create `Hello.hp`:

```csharp
public u32 Answer() {
    return 40 + 2;
}
```

```sh
hotpotato run Hello.hp Answer
# 42
```

The local VM needs no hardware. Try the browser playground in the [CLI documentation](https://hot-potato.ricardoboss.dev/cli/) or upload an application to a supported ESP32 and watch it update as you edit.

## Install

Download and extract the CLI bundle for your platform. On Windows x64, run in PowerShell:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Install.ps1
```

On Linux x64 or experimental ARMv7/ARM64, run:

```sh
bash Install.sh
```

The bundle includes the compiler, SDK, local VM and device tools. See the [installation guide](website/content/getting-started/install.md) for details.

## Contributing

[Contributor guide](CONTRIBUTING.md) · [Architecture decisions](docs/adr) · [Changelog](CHANGELOG.md) · [Open work](TODO.md)

## License

[MIT](LICENSE). Third-party components retain their respective licenses.
