---
title: Organize a project
description: Create an application or library with a TOML manifest and multiple source files.
---

## Create an application

```sh
hotpotato new demo-clock --target lilygo-t5-v2-4-q299-a
cd demo-clock
hotpotato build
hotpotato run DemoClock.Answer
```

Omit `--target` for a core-only application. The scaffold creates the project manifest, a runnable `src/Main.hp` and `.gitignore`. It refuses to modify an existing directory.

## Application

```text
monitor/
├── hotpotato.toml
├── hotpotato.lock
├── src/
│   ├── Main.hp
│   └── Measurements/
│       └── Temperature.hp
└── build/
```

`hotpotato.toml`:

```toml
[project]
version = "0.1.0"
sdk = ">=0.1.0-alpha.14 <0.2.0"

[toolchain]
allow-prerelease = true
```

The project name defaults to the directory name (`monitor`), the namespace to its PascalCase form (`Monitor`), and the type to application when an included source declares `[EntryPoint]`, or library otherwise. Set `name`, `namespace`, or `type` explicitly to override these defaults.

`src/Main.hp`:

```hotpotato
import Monitor.Measurements;
import Core.Components;

class MonitorApp : StatelessComponent {
    protected override List<ComponentDescription> DescribeChildren() { return []; }
}

[EntryPoint]
public ComponentDescription Start() {
    return new MonitorApp();
}

public i32 Sample() {
    return Temperature();
}
```

`src/Measurements/Temperature.hp`:

```hotpotato
internal i32 Temperature() {
    return 42;
}
```

```sh
hotpotato build
hotpotato run Monitor.Sample
hotpotato watch --invoke Monitor.Sample
```

Build creates `build/debug/monitor.hpbc` and its source map. Use `--configuration Release` to select the Release output directory; Release activation restarts the root and excludes debug invocation; flash persistence and optimization remain planned.

Project builds, uploads and watch automatically reuse unchanged source-file IR in the ignored `build/cache/ir` directory. Deleting that directory forces a clean build. Debug and Release share the same cached IR; final linking produces the selected configuration.

Every application and library declares a compatible SDK version range. The resolver selects the highest installed SDK
that satisfies every project in the dependency graph and supports the selected compiler, then records its exact version and source hash in
`hotpotato.lock`. Commit the lockfile with the project.

Use comparison ranges such as `>=0.1.0-alpha.14 <0.2.0` or caret ranges such as `^0.1.0`. Prereleases require a
range that explicitly includes them. SDK snapshots ship with versioned toolchain bundles and are independently
versioned. SDK-only releases are also available under `sdk/v<version>` tags. Extract the SDK ZIP and run
`Install-Sdk.ps1` on Windows or `bash Install-Sdk.sh` on Linux to install it beside the bundled SDKs without replacing your CLI. Use `hotpotato --list-sdks` to list
available SDK versions and locations. Builds, watch and editor analysis use the selected snapshot.

An SDK declares its supported compiler versions in its `COMPILER` file. Use `hotpotato --info` to see the selected
SDK and its selection policy. If a pinned SDK is incompatible with the selected CLI, choose a compatible CLI or
run `hotpotato restore --update` to resolve another SDK. Legacy SDKs without compiler metadata remain selectable.

Run `hotpotato restore --update` to resolve compatible SDK and Git dependencies again. Normal restore preserves a
compatible SDK lock. If the manifest or a dependency changes its SDK requirement and excludes the locked version,
restore selects a compatible installed SDK and updates the lock. The editor resolves the same version without writing
the lockfile. A missing or damaged locked SDK still requires intervention. Backend compatibility is checked against the
actual device native bindings, not its release version.

## CLI version selection

The launcher selects an installed CLI for each project. No pin selects the latest stable release across all majors. If you have only alpha releases, add the following to the project manifest (new alpha projects already include it):

```toml
[toolchain]
allow-prerelease = true
```

To select an exact version:

```toml
[toolchain]
cli = "0.1.0-alpha.48"
```

An explicit prerelease pin permits that prerelease. A pin requires the exact version by default; set `roll-forward` to permit newer installed versions. Available policies:

| Policy | Selection |
| --- | --- |
| `disable` | Exact requested version. |
| `patch` | Exact version if present, otherwise highest compatible patch. |
| `minor` | Nearest compatible minor, highest patch. |
| `major` | Nearest compatible major and minor, highest patch. |
| `latestPatch` | Highest patch in the requested minor. |
| `latestMinor` | Highest version in the requested major. |
| `latestMajor` | Highest version across all majors. |

The selectors do not download releases or roll back to versions below the pin. Use `hotpotato --info` to see the selected toolchain and the manifest policy. Use `hotpotato --list-clis` for the installed CLI versions and locations. `hotpotato --version` always reports the running CLI. Source-file commands honor available explicit CLI pins in the nearest manifest; an absent or unavailable pin uses the running CLI. When a project-required command has no compatible installed version and no CLI pin, the terminal offers to pin the newest installed version.

## Target selection

Core-only projects do not need a target. Select a bundled board for target-specific SDK APIs:

```toml
[project]
target = "lilygo-t5-v2-4-q299-a"
```

Add the target key to the existing project table, or pass `--target lilygo-t5-v2-4-q299-a` to build, compile, run, upload or watch. Compile against the SDK's bundled target declarations; upload validates the device's actual native bindings. Board-specific driver APIs are not implemented yet.

## Source and namespace rules

By default, every `.hp` under `src/` is included recursively. The base namespace defaults to the project name in PascalCase; override it in the manifest if needed. Directory names define subnamespaces. A declaration is file-private by default, `internal` within the package, or `public` across packages.

Customize discovery with:

```toml
[sources]
root = "src"
include = ["**/*.hp"]
exclude = ["Generated/**"]
```

## Source libraries and dependencies

A project without an entry point is a library by default. Add or remove dependencies by their project names:

```sh
hotpotato package add monitor_math --path ../monitor-math
hotpotato package add sensors --git https://github.com/example/sensors.git --tag v0.2.0
hotpotato package remove sensors
```

These commands update the project's manifest and restore its dependencies. Use `--project DIR` to select another project. Relative library paths are relative to that project. You can also declare dependencies directly:

```toml
[dependencies]
monitor_math = { path = "../monitor-math" }
sensors = { git = "https://github.com/example/sensors.git", tag = "v0.2.0" }
```

Git references may use `branch`, `tag`, or `rev`; `subdir` selects a project inside a repository. Omit the reference to use its default branch.

Build and watch restore dependencies automatically. Git must be installed when fetching an uncached dependency. The user-wide cache stores sources by repository and commit; `hotpotato.lock` pins the resolved commits. If a cached snapshot is damaged, remove the directory reported by the diagnostic and run `hotpotato restore`.

```sh
hotpotato restore
hotpotato restore --update
```

Watch monitors local dependencies in place, including added and removed source files. To develop a Git library locally, create an untracked `hotpotato.override.toml` in the application:

```toml
[dependencies]
sensors = { path = "../sensors" }
```

Commit the manifest and lockfile. Ignore `build/` and `hotpotato.override.toml`.

## Standalone files

```sh
hotpotato compile Hello.hp
hotpotato run Hello.hp Answer
```

See the [command-line reference](/tools/cli/) for project and single-file command forms.


## Application resource limits

Application projects can reduce their resource limits below the device ceilings:

```toml
[limits]
timers = 4
eventHandlers = 8
objectBytes = 4096
```

Omitted limits use the device maxima. Other supported keys are `eventSources`, `eventSubscriptions`, `nativeJobs`, `components`, `componentDepth`, `objects`, `instructions`, `callDepth`, `stackValues` and `localBytes`. Component and execution limits must be positive; other limits can be zero. Changing effective limits requires a hot restart (`hotpotato upload --restart`); an interactive watch session asks before restarting.

The compiler reports errors when a function or call cannot fit its declared local or operand storage. It warns about potential timer, event and job admission failures; recoverable rejection remains legal. Dynamic workloads are checked by the runtime.

## Project and namespace documentation

Add a `README.md` at the project root for the project overview and another in each source directory for that namespace. The source root can be configured in `[sources]`.

For example, the `monitor` project uses the root namespace `Monitor`:

```text
monitor/
  README.md
  hotpotato.toml
  src/
    README.md
    Main.hp
    Measurements/
      README.md
      Power.hp
```

Hover over `import Monitor.Measurements;` to read its namespace documentation. The root namespace hover includes both the project and source-root overviews. Use ordinary Markdown with inline code and standard links.
