---
title: Document your code
description: Markdown comments with scoped links and context-aware parameter documentation.
---

Leave a blank line above each `///` documentation block, except at the start of a file or declaration body. Place the block immediately before its declaration or attributes, without an intervening blank line. Wrap prose at or before 120 characters, including indentation and `///`; keep references and inline code intact. Use ordinary Markdown with paragraphs, lists, code blocks and links; no tags or mandatory metadata sections are required.

```hotpotato
/// Compute a bounded rectangle width.
///
/// The [width] is the requested size in pixels. The [available] width
/// limits it to the remaining drawable region.
///
/// Returns the smaller of the two values.
public u16 ClipWidth(u16 width, u16 available) {
    if (width > available) { return available; }
    return width;
}
```

Bracketed identifiers refer to declarations and parameters in scope. Use the same names and namespace qualification as in code. Regular Markdown hyperlinks and code examples retain their usual meanings.

## Parameter help

A documentation paragraph is associated with each parameter it explicitly references. In the example, both parameters share the same explanation. When an editor requests signature help for an argument, show its associated paragraphs; there is no obligation to write a separate description for every parameter.

Return values are explained in the same prose. Mention return types, error types and generic parameters when their identity matters. A documentation error does not change application execution or prevent an ordinary build.

## SDK reference

The [SDK API reference](/reference/sdk/) is generated from the documented SDK declarations, including the native binding manifest. The tutorials use actual compile-checked examples.
