# Hot Potato documentation

The developer website lives beside the compiler and runtime in this repository. It uses Astro Starlight and Markdown/MDX.

From this directory, with a compatible Node.js version (22.23.4 or newer):

```sh
npm ci
npm run dev
```

The development server prints its local URL. To build and serve the production output:

```sh
npm run build
npm run preview
```

The static output is in `dist/`. No publishing service or backend is required.

## Contributing

Articles are in `src/content/docs/` and sidebar ordering is in `astro.config.mjs`. Prefer short topic pages, runnable examples and expected output. Mark design features explicitly and verify examples against the real CLI and VM. Keep project installation, tutorials, language reference, style, tooling and internals separate.

Editorial references: [Dart language tour](https://dart.dev/language), [Effective Dart](https://dart.dev/effective-dart), [Flutter learning pathway](https://docs.flutter.dev/learn/pathway), [Flutter architecture](https://docs.flutter.dev/resources/architectural-overview), [Go tutorials](https://go.dev/doc/tutorial/), [The Rust Book](https://doc.rust-lang.org/book/), and the [C# guide](https://learn.microsoft.com/dotnet/csharp/). These are structural inspirations, not copied articles.

Run `npm run check:examples` to compile and execute the runnable tutorial snippets using the actual host tools. This requires the .NET, Java and Rust toolchains described in the installation guide.

The current upstream Astro dependency tree reports npm audit advisories in build-time SVG/CSS processing. The site builds only repository-controlled content and serves static output locally; keep the dependencies updated before public deployment.
