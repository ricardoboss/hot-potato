# Hot Potato documentation

This static website is generated from Markdown with Markdig and Razor components. The same compiler and syntax highlighter used by the CLI are referenced directly. Interactive examples compile locally in Blazor WebAssembly and execute the shared Rust VM through a small wasm-bindgen adapter. No npm, TypeScript, server API or code execution service is required.

## Build and preview

Install the .NET 11 SDK, Java and Rust toolchain as described in the [contributor guide](../CONTRIBUTING.md), plus the official browser toolchains:

```sh
dotnet workload install wasm-tools
rustup target add wasm32-unknown-unknown
cargo install wasm-bindgen-cli --version 0.2.131 --locked
```

The CLI must match the pinned wasm-bindgen dependency in `runtime/web/Cargo.toml`.

From the repository root:

```sh
dotnet run --project website/HotPotato.Website -c Release -- --serve
```

Open <http://127.0.0.1:4322/>. Omit `--serve` to generate the static site without starting a server. Publish the contents of `website/HotPotato.Website/bin/site/` to a static host at the domain root. Serve `.wasm` as `application/wasm`, JavaScript modules as JavaScript and other binary runtime assets as appropriate; no fallback routes or backend application are required. The preview server serves only static files.

```sh
dotnet run --project website/HotPotato.Website -c Release -- --check
```

The optional check also runs every inline example's bytecode with the host VM and verifies its expected output. Every interactive example is compiled when the site is generated.

## Versioned release documentation

Generate immutable CLI and SDK snapshots from their release checkout:

```sh
dotnet run --project website/HotPotato.Website -c Release -- --area cli --check
dotnet run --project website/HotPotato.Website -c Release -- --area sdk --check
```

The CLI area uses the repository `VERSION` and includes its matching compiler, browser playground, language, tool and tutorial pages.
The SDK area uses `sdk/VERSION` and includes only the generated API reference and supported targets. A CLI build links to the SDK version bundled with that CLI.

Each command emits `website/HotPotato.Website/bin/hotpotato-docs-{cli|sdk}-v<VERSION>/`. Archive the contents directly at the ZIP
root (including `snapshot.json`), using the directory name plus `.zip`. Keep release assets immutable; archive the bundled SDK
reference from a CLI release when that SDK does not yet have an independent documentation release.

Collect release ZIPs or extracted snapshot directories of those names in one folder and assemble the portal:

```powershell
pwsh -File website/Assemble-Docs.ps1 -Snapshots ./snapshots -Output ./site
```

The assembler validates snapshot identity, required pages and bundled SDK references. An empty output directory is required.
The output contains `versions.json` and the version roots `/cli/v<VERSION>/` and `/sdk/v<VERSION>/`.
The root is a version-independent landing page with search across the latest stable CLI and SDK. The `/docs/`, `/sdk/` and `/playground/` shortcuts open the latest stable snapshots automatically (the latest prerelease if no stable release exists).
Documentation version selectors live in their own sidebars. The full-screen playground switches between compiler/SDK pairs from CLI snapshots;
it does not load arbitrary device SDKs into the browser. Version changes preserve the current source, function and arguments.
Run `pwsh -File website/Test-DocsAssembly.ps1` to exercise latest-version redirects and the compiler/SDK catalog.

The ordinary unversioned build and `--serve` commands remain available for local authoring. For navigation and version-selector reviews, assemble the matching versioned CLI and SDK snapshots and preview that portal: the unversioned authoring build combines both areas and does not display version selectors.

## Contributing

Editorial decision (2026-12-27): Getting Started describes the intended packaged CLI, SDK and local VM workflow, with hardware optional. Keep source-build prerequisites in the contributor reference and mark planned capabilities clearly rather than implying they are already available.

CLI reference pages use Usage, Options and Examples sections in that order. Options tables have Name, Required, Default, Options and Description columns, with prose following the options. Keep subcommands on their parent command page.

Articles live in `content/`. Each has a title and description in its front matter. The sidebar order is defined in `HotPotato.Website/Content/Navigation.cs`. The website generates previous and next links from this order; do not duplicate them in article prose. Use Markdown, and prefer focused tutorials with expected outputs over long all-in-one pages. To embed the shared inline Razor playground, use a fenced block with the function name, whitespace-separated arguments and expected result:

````markdown
```hotpotato-run Double 21 | 42
public u32 Double(u32 value) {
    return value * 2;
}
```
````

The SDK API reference is generated from `sdk/` declarations and their `///` documentation comments, including native declarations generated from the binding manifest. Namespace indexes group public declarations by kind; each declaration has a dedicated API page with its signature and documented members. References and navigation use these pages directly. A public declaration without documentation fails the site build. Device tutorials can include a checked-in example using `{{device-example:Timer.hp}}` on its own line; the site compiler checks target bytecode emission when it builds.

Use `hotpotato` fences for non-executable Hot Potato language design snippets. Mark unsupported features clearly. Static snippets use Blism and desktop playgrounds use Monaco with a lightweight touch fallback. The lexer and token classification are shared with the CLI; editor colors and typography follow the same CSS palette. Monaco supplies line numbers, matching brackets, keyword completions from the grammar, and compiler diagnostic markers. The playground is a Razor component, and the website's small native browser scripts handle mounting, Monaco integration, navigation, search, theme and clipboard interactions. The VM adapter is under `runtime/web`.

The canonical icon and its exact geometric specification are recorded in [BRAND.md](BRAND.md).

Editorial references: [Dart language tour](https://dart.dev/language), [Effective Dart](https://dart.dev/effective-dart), [Flutter learning pathway](https://docs.flutter.dev/learn/pathway), [Flutter architecture](https://docs.flutter.dev/resources/architectural-overview), [Go tutorials](https://go.dev/doc/tutorial/), [The Rust Book](https://doc.rust-lang.org/book/), and the [C# guide](https://learn.microsoft.com/dotnet/csharp/).
