# Publishing releases

The release streams are independent. Commit the appropriate version file and release notes before tagging.

| Stream | Tag | Version source | Published artifacts |
| --- | --- | --- | --- |
| CLI | `cli/v<version>` | `VERSION` | Windows x64 and Linux x64 installers, experimental Linux ARMv7 and ARM64 installers, matched VM and firmware, bundled SDK, CLI and bundled SDK documentation |
| SDK | `sdk/v<version>` | `sdk/VERSION` | Standalone SDK installer and reference documentation |
| VS Code | `vscode/v<version>` | `editors/vscode/package.json` | VSIX extension |
| Zed | `zed/v<version>` | `editors/zed/extension.toml` and `Cargo.toml` | Extension archive, manifest, sources and notices |

Maintain `sdk/COMPILER` alongside `sdk/VERSION` when SDK changes alter compiler compatibility. Use SemVer, including prerelease identifiers when applicable. Tags must match the committed versions exactly. Push only the intended release tag; the corresponding workflow validates, builds and publishes the release. The CLI includes the SDK from its tagged checkout. Standalone SDK releases can be installed alongside bundled versions; the CLI resolves the configured SDK from all installed versions. Only stable CLI releases set GitHub's latest-release marker.

## First-time Pages setup

1. In GitHub, verify ownership of `ricardoboss.dev` and select **GitHub Actions** as the repository's Pages source.
2. Configure the repository's Pages custom domain as `hot-potato.ricardoboss.dev`.
3. Create a DNS CNAME for `hot-potato` pointing to `ricardoboss.github.io`, then enable HTTPS when verification completes.
4. Allow the `cli/v*` and `sdk/v*` tag patterns in the `github-pages` deployment environment if deployment restrictions are enabled.

CLI and SDK tag workflows attach immutable documentation snapshots and deploy the assembled website after publishing. Each area selects its newest stable version, or its newest prerelease when no stable version exists. A standalone SDK snapshot takes precedence over the same SDK version bundled in a CLI release. Editor extension releases do not change the website.

For local build and acceptance checks, see [packaging](../packaging/README.md) and [website](../website/README.md). The hosted workflows run the test suite before packaging the CLI and SDK. Editor releases validate and package the corresponding extension independently.

CI restores isolated .NET SDKs and WebAssembly workloads, NuGet and Cargo dependencies, and pinned build tools from caches. Builds and tests still run on cache hits.

On ordinary pushes and pull requests, CI selects compiler/VM, flasher, Zed, VS Code and website checks from their changed inputs. Superseded branch or PR runs are cancelled; release calls verify all test groups and build their release documentation once. The browser build restores a pinned WebAssembly workload and downloads the checksum-verified upstream wasm-bindgen binary instead of compiling the tool.
