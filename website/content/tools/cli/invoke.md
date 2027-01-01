---
title: invoke
description: Invoke a named function in the active Debug device application.
---

## Usage

```sh
hotpotato invoke <function> [<arguments>...] [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--port` | When selection is ambiguous and noninteractive | Automatic discovery | Serial port | Select a connected serial device. |
| `--trace-protocol` | No | Off | — | Print decoded protocol requests and responses. |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

```sh
hotpotato invoke Fibonacci 10
hotpotato invoke Monitor.CounterState.Count --port COM3
```

Use the fully qualified callable name for a project. Stateful component methods and getters use the state class name, not the description class name. Debug invocation accepts public nonblocking functions and readable public state properties. Invocation arguments are decimal integers; pass 0 or 1 for boolean inputs.

Scalar results print as signed/unsigned values or booleans. Structs print named fields, enums and `Result<T, E>` print the active case and its payload, strings print quoted text, and lists print their elements. A void result prints nothing. Opaque native handles are not displayed. Structured results require a Debug build and support up to eight nested type levels.

```hotpotato-run Read | Ok(7)
enum ReadError { Unavailable }

public Result<u32, ReadError> Read() {
    return Ok(<u32>7);
}
```
