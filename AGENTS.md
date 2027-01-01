# Hot Potato

Read [README.md](README.md) and its linked [architecture decisions](docs/adr) before proposing or implementing architectural changes. Accepted ADRs live in docs/adr; unsettled design ADRs live in docs/adr/provisional with explicit promotion criteria. Keep accepted contracts separate from pending design and track implementation-only work in TODO.md. Promote a provisional ADR only after its contract is settled and the required evidence is available. Do not implement unsettled architecture choices without discussing them with the project maintainer.

Keep repository documentation suitable for public release: describe this project, not private or local projects, personal conversations, or machine-specific details. The README links to the ADR directory, not individual records. No firmware flashing or hardware changes are implied by editing design documents.

## Project tracking (2026-12-28)

Maintain TODO.md as the prioritized list of open work; remove completed items and reflect agreed changes to milestone order. Summarize decisions in project terms without verbatim conversation quotes. Maintain CHANGELOG.md for user-visible changes from its introduction, under Unreleased until a version is prepared for public distribution. Both are repository-only documents. Do not add them to the website unless explicitly requested.

## Release authority (2026-12-31)

Only the project maintainer authorizes a release. Agents must not create or push release tags, or publish releases, unless explicitly instructed to do so. Pushing ordinary source commits and running CI does not authorize publication.

## CI push discipline (2026-12-31)

During 0.1.1 development, commit changes locally and use focused local tests. Do not push until CI results are needed and the maintainer authorizes a push. Wait for the previous push's CI to finish before pushing again. Fix any failed checks before the next push. Cancel superseded branch/PR runs per ref, but never cancel a release run due to a source push.

## Verification cadence (2026-12-31)

Ricardo: "I'd like to reduce verification time. And do a full verification run just before package release." Run focused tests for changed behavior during implementation; run the full relevant suites and website checks once at the package release gate. Avoid redundant intermediate full runs. For CLI routing changes, cover standalone commands both inside and outside projects with incompatible toolchain configuration.

## Website synchronization (2026-12-27)

Keep the developer website synchronized with every project or documentation change. Ricardo's decision: "changing anything in the project or documentation requires that we also update the website accordingly". Review the affected website pages, examples, and playground content in the same change; update anything affected and verify the site and runnable examples when applicable. Distinguish implemented features from planned behavior. Synchronizing affected pages does not imply publishing repository-only documents or creating new pages without agreement.

Tutorial pacing (2026-12-31): "They need to be split up into their own pages with multiple steps and explain every concept slowly from the beginning." Use short, independently runnable checkpoints introducing one concept at a time; build toward a complete application instead of starting with a capstone.

When editing source or Markdown through scripts, explicitly decode and encode UTF-8 instead of relying on the machine locale.

## Language design (2027-01-01)

Require at least two unrelated, concrete use cases before introducing new language syntax. Prefer existing constructs, ordinary SDK APIs and virtual method overrides to use-case-specific syntax.

## C# code style (2026-12-27)

Use the repository's .editorconfig. Keep one top-level type per file, use extension blocks where possible, and use the least necessary accessibility (including preserving intentional public APIs and test discovery). Prefer sealed concrete classes and static utility classes; use abstract classes only for intentional inheritance. Use var whenever inference permits it and target-typed new() when the target type is evident, explicit discards for intentionally unused non-void results, trailing commas wherever C# permits them, except when the trailing comma in a collection expression shares the closing bracket's line, one enum member and one attribute per line, file-scoped namespaces, Allman braces, and remove unnecessary using directives. Tabs have width four; files use UTF-8, LF, a final newline, and no trailing whitespace in source. One blank line separates properties and methods; keep consecutive fields together and no blank line against type braces. Separate return statements and statements containing blocks from neighboring statements, except at scope boundaries. Private fields, including static readonly fields, use camelCase without an underscore. Prefer collection expressions wherever the type and behavior can be preserved, including spreads instead of ToArray() or ToList() in target-typed contexts; keep simple auto-properties on one line. Prefer switch statements or expressions for mutually exclusive cases of the same discriminant, and guard clauses with early returns over nested conditionals. Prefer property and list patterns over separate member tests on the same value. Avoid local names that shadow outer variables or fields. Select from an enumerable in one pass when only one result is needed. Separate every if statement from the following statement with a blank line, including an unbraced if, except at scope boundaries. Chop C# lines over 120 columns into semantic multiline constructs, if a list is multiline, every argument, parameter, initializer item or pattern gets its own line; do not simply wrap them. Multi-property object initializers always use Allman braces and one property per line (2026-12-28). Use `System.Threading.Lock` rather than generic `object` lock gates (2026-12-27). In asynchronous code, prefer available async I/O and disposal overloads, including `await using` (2026-12-28).

## Named constants (2026-12-30)

Name protocol codes, error codes, bit masks, resource limits and other non-obvious numeric values with appropriately scoped constants or enums. When extending a protocol feature table, name every feature ID in that table on both the producer and consumer, preserving wire values.
Use typed protocol models and source-generated serializers rather than crafting JSON fields with a writer. Prefer property and list patterns for combined checks. Import referenced type namespaces; fully qualify only to resolve an actual ambiguity.

## Diagnostics and implementation wording

Describe unsupported features as not implemented yet. Do not encode development phases, milestones, or temporary version labels in code, comments, or diagnostics; actual format and compatibility versions are separate technical contracts.

## Rust code style

Use runtime/rustfmt.toml and idiomatic Rust syntax: hard tabs with width four, LF, final newline, trailing commas in multiline lists and match arms, and separate attributes. Group adjacent fields and related statements without blank lines. Separate control-flow blocks and return statements or final result expressions from neighboring statements, except at scope boundaries; keep else branches attached and prefer early returns and match expressions where appropriate. Rustfmt does not enforce statement-level blank lines; preserve these manually. Keep one declared type (struct, enum, trait, or named alias) per file, with its impl blocks and related functions alongside it; group related types in submodules. Keep fields private unless wider access is necessary, preserve the public API through re-exports, and run cargo fmt and Clippy on the host crate.
