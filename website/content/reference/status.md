---
title: Feature status
description: Know which features you can run today and which are design fixtures.
---

Hot Potato is an experimental toolchain. The syntax baseline is broader than the executable subset.

| Area | Status |
| --- | --- |
| Lexing, parsing, syntax AST, Mermaid inspection | Implemented |
| Formatting and source-highlighted diagnostics | Implemented |
| Signed and unsigned integer operations, booleans, local slots, functions, scalar control flow | Executable subset |
| Compile-time scalar constant evaluation | Implemented for supported expressions |
| Host bytecode VM and classic ESP32 VM | Tested on PC and physical ESP32 |
| Browser-only playground | C# compiler and Rust VM run in WebAssembly |
| Complete RAM image upload and named invocation over USB | Implemented and tested on hardware |
| Float, character, string execution | Not implemented yet |
| Classes, structs, arrays, lists, enums, optional and Result value semantics | Grammar/design fixtures |
| Generics, lambdas, native libraries and effect/borrow checking | Grammar/design fixtures; implementation incomplete |
| Windows x64 alpha installer, unified CLI, local VM and ESP32 runtime bundle | Built and tested locally |
| Automatic tool updates, target detection and richer SDK libraries | Planned |
| Multi-file projects, dependency resolution, target manifests | Planned |
| Event scheduling, native jobs and component lifecycle | Planned |
| Automatic compile and complete RAM-image upload on save | Implemented and tested on hardware |
| Debug incremental builds, differential reload, flash persistence, Wi-Fi | Planned |

The source examples are automatically discovered by parser tests. A successful parse does not imply successful compilation. To check a specific program, use `hotpotato ir` or `hotpotato compile`. Unsupported features report diagnostics rather than pretending to run.

If you encounter a bug, record a small source file, the exact command and its output. Include the host platform and target chip when relevant.
