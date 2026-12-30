# ADR 0020 — Markdown documentation and scoped references

- **Status:** Accepted
- **Date:** 2026-12-30

Use contiguous `///` comments immediately before a declaration, including types, functions, methods, constructors, properties, fields, enum cases, events, and constants. Their content is Markdown, preserving paragraphs, code blocks, lists, and ordinary Markdown links. Leave a blank line above a documentation block except at the beginning of a file or declaration body; wrap prose at or before 120 columns, preserving Markdown structure. No XML, at-sign tags, compulsory summary or remarks wrapper, or separate mandatory parameter/return sections.

Use `[identifier]` for a semantic reference to a declaration, parameter or generic parameter in scope, resolving the same names/imports and visibility as the program. A reference such as `[Timer.Create]` resolves relative to the containing namespace or imports, without requiring full qualification. Fully qualified references disambiguate. Ordinary Markdown links, escaped brackets and inline/fenced code take precedence. Unresolved references are documentation diagnostics, not executable-code failures.

Decision (2026-12-30): "That sounds like a really good idea" and "Yeah, um let's go with that proposal. Lock it down in documentation and an ADR". Associate each Markdown paragraph with every parameter it explicitly references. Signature help uses those paragraphs for the active argument, including named arguments. A single paragraph may describe several parameters; undocumented parameters do not require filler. Return-type and generic-parameter references remain ordinary scoped references; do not require a separate returns section or invent a return tooltip until there is an editor use case.

Render the full comment as standard Markdown for LSP hovers and completions, and use the same parsed documentation for the generated SDK reference. Native binding descriptions originate in the binding manifest and are generated alongside declarations. Navigation opens real project files; SDK declarations use on-demand stubs from the embedded, matching SDK, outside the project. Generate version-specific declaration library projects with a manifest and namespace-derived source directories for navigation. Core remains compiler-provided; the synthetic projects are not application dependencies or executable implementations (2026-12-30). Do not copy SDK implementation source into the installed bundle or use a network repository to create stubs.

Decision (2026-12-30): "Generate SDK reference from documented source (recommended)" and "Generate declaration-only stubs". The website builds its API signatures from the compiler's parsed actual declarations and compiles included device tutorials for their target.

## Verification

The generated API reference and device tutorials are checked as part of website generation. Editor navigation, reference association and signature-help coverage are implementation tasks verified through the reusable language server.
