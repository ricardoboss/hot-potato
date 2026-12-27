# ADR 0008 — Static developer website and browser playground

- **Status:** Accepted
- **Date:** 2026-12-27

Use the existing project technologies for the documentation website instead of introducing a JavaScript/TypeScript build stack. Keep the written content as Markdown with a small .NET static generator based on Markdig and Razor components. Produce ordinary static HTML and assets, so a deployed website does not require an application server. Use minimal JavaScript only for native browser interop and static-page controls.

Run the existing C# compiler and portable Rust runtime in the browser through Blazor WebAssembly and a separate wasm-bindgen adapter. Do not duplicate compiler, lexer, bytecode, or execution semantics. Reuse shared token classification for code snippets. Embed a reusable Razor code editor and console throughout documentation where a runnable example makes sense; label design-only snippets rather than claiming they execute. Build-time compilation and optional host VM result checks validate the executable documentation examples. A browser sandbox and bounded execution do not turn device bytecode loading into a general untrusted-code sandbox.

Documentation and the website live in the source repository. The icon is retained as a vector with a reproducible geometric specification in the website directory.
