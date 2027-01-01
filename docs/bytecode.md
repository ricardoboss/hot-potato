# Bytecode format

Bytecode uses little-endian fixed-width integers. The compiler emits a self-contained statically linked image; the portable VM loads and validates the image before executing it. This format is an active implementation contract, not a promise of future binary compatibility.

## Image

| Field | Encoding |
| --- | --- |
| Magic | Four ASCII bytes: HPBC |
| Format version | u16 (2) |
| Function count | u16 |

Each function appears in index order:

| Field | Encoding |
| --- | --- |
| Name | u16 byte count, then UTF-8 bytes |
| Return layout | u8 type ID (0 for no result), or 255 followed by u16 word count (at least two) and one u8 non-void type ID per word |
| Parameter word count | u16 |
| Local word slot count | u16, including parameter words first |
| Slot types | One u8 type ID per slot |
| Instruction bytes | u32 byte count, then instruction bytes |

An external function entry has no local slots beyond its parameters. Its instruction field contains marker 0 and a bitmask of its effect contract (Pure=1, ReadOnly=2, NoAlloc=4, MayBlock=8). A third byte of 1 marks a contextual binding requiring a live component. The qualified name, parameter types, return layout, effects and context requirement must match a registered binding during activation. Ordinary calls reference the function table index; the runtime caches the resolved binding with the activated image. No runtime registry order is encoded in the image. External bindings accept and return scalar or inline word sequences by copy. Capability tag 5 contains the scalar signatures; tag 6 contains extended signatures using the same return layout encoding followed by a context flag (0 or 1).

After the function table, a u16 component count is followed by component type entries:

| Field | Encoding |
| --- | --- |
| Stable type name | u16 byte count, then UTF-8 bytes |
| Code identity | 32-byte SHA-256 of typed component code, layout, and relevant dependencies |
| Field count | u16 |
| Field types | One u8 type ID per field |
| Initial field values | Concatenated little-endian scalar values at their type widths (1, 2, 4 or 8 bytes) |
| Method count | u16 |
| Method indices | One u16 function index per method |

Component methods access the state of their current instance. A function belongs to at most one component type; calls to a component method must have the same component receiver.

An image using native job instructions appends the ASCII tag JOBS before the optional LIST table. Feature 8 advertises source-level native job submission. Owned job images use JOB2 instead of JOBS and require feature 9. Images that use scheduled job opcodes 43 or 44 append JUTC immediately after the job marker and require capability feature 14. They push a u64 UTC Unix-millisecond deadline between the job rank and completion ranks; job admission rejects invalid deadlines while returning an owned request. An image using list instructions appends the ASCII tag LIST, a u16 layout count, and each list element layout as a u16 word count followed by its u8 type IDs. Capability tag 10 advertises support for owned lists (feature 1). Images with configured descriptions or description cleanup append the ASCII tag CONF after the optional LIST table. For each component in table order, encode a u16 configuration slot count and that many u8 scalar type IDs. Capability feature 2 advertises configured descriptions. Configuration is separate from mutable component state. Keyed descriptions append the ASCII tag KEYS after the optional CONF table: a u16 layout count, then for each key layout a u16 byte count and UTF-8 structural type identity, a u16 slot count, and one u8 scalar type ID per slot. Capability feature 3 advertises keyed descriptions. Component events append EVNT after the optional KEYS table: for each component in table order, encode a u16 event count, then for each event a u8 coalescing flag (0 or 1), a u16 payload slot count, and that many scalar type IDs. Capability feature 4 advertises first-class component events. Images with chained event connections use EVN2 instead of EVNT with the same layout; capability feature 5 is required. Older runtimes reject EVN2 before activation. Feature 6 advertises optional checked list-handle slots (scalar type 16), used by owned enum layouts. Only the empty handle may be a literal; checked conversions between list handle type 15 and optional type 16 preserve handle identity, and raw packed copies across either handle type are prohibited. Owned event images use EVN3 with the same event table shape, plus typed list-handle slots; feature 7 advertises owned event emission and access-aware subscriptions.

Application resource limit overrides append the ASCII tag LIMT, a u8 count and entries consisting of a u8 resource ID and u32 limit. Feature 10 advertises resource-limit overrides. Images using typed initialization failure callbacks append ASCII FAIL after any optional tables and require feature 11. The event.connect instruction reserves index 65535 for the initialization failure callback, with rank zero. It records parent wiring separately from ordinary event subscriptions; the verifier checks the initializer's error tag width and the nonblocking parent method signature.

Debug images can append ASCII DBGR after the optional tables; capability 15 is required when present.
The section contains a u16 count followed by entries with a u16 function index, u32 descriptor byte count, and descriptor.
Each descriptor begins with a u16 word count and the physical scalar tags, followed by a kind byte:
0 scalar, 1 struct (u16-length UTF-8 type name, u16 member count, names and nested descriptors),
2 enum (u16 case count, each u32 tag, name, u16 payload count and nested descriptors),
3 list (nested element descriptor). Names use u16-length UTF-8.
The loader checks the declared word layout against the function and verifies nested layouts and enum packing.
Descriptors are limited to eight nested levels and absent in Release images.
Invocation formats the active value while temporary owned objects are live, before releasing the temporary owner.
Output is bounded by the protocol payload limit; opaque handles are not printed.


Type IDs: void=0, bool=1, i8=2, i16=3, i32=4, i64=5, u8=6, u16=7, u32=8, u64=9, opaque ComponentDescription=10, TimerTick=11, TimerHandle=12, EventHandle=13, TimerCallback=14, ListHandle=15, OptionalListHandle=16 (internal typed nullable slot). Operand stack words are canonical 64-bit patterns: signed values are sign-extended, unsigned values zero-extended, and bool is 0 or 1. Local and component field storage packs individual scalar widths without padding; load-time verification derives byte offsets, and typed reads restore canonical stack values.

## Instructions

| Opcode | Mnemonic | Operands | Stack behavior |
| --- | --- | --- | --- |
| 1 | push.constant | type u8, bits u64 | Push constant |
| 2 | load.local | slot u16 | Push slot |
| 3 | store.local | slot u16 | Pop into slot |
| 4 | convert | source type u8, target type u8 | Pop, check, push converted value |
| 5 | binary | operator u8, operand type u8 | Pop right, pop left, push result |
| 6 | call | function index u16 | Pop argument words, push return words in layout order |
| 7 | jump | byte offset u32 | Jump within current function |
| 8 | branch.false | byte offset u32 | Pop bool; jump if false |
| 9 | return | none | Return all words in the declared layout order |
| 10 | return.void | none | Return without value |
| 11 | load.field | field u16 | Push current component field |
| 12 | store.field | field u16 | Pop into current component field |
| 13 | describe.component | component index u16 | Push an opaque component description |
| 14 | entry.point | none | Mark the first instruction of a Debug entry point |
| 15 | debug.callable | none | Mark the first instruction of a public nonblocking Debug function |
| 16 | release.entry.point | none | Mark the first instruction of a Release entry point |
| 17 | may.block | none | Mark a function that may block; absence means nonblocking |
| 18 | timer.deadline | none | Convert the typed TimerTick payload to its monotonic deadline (u64 milliseconds) |
| 19 | copy.packed | target slot, target byte offset, source slot, source byte offset, byte count (all u16) | Copy checked local storage ranges; no operand stack change |
| 20 | initialize | error tag width u8; error type name; case count u16; case names, each name length-prefixed u16 UTF-8 | Mark a nonblocking, parameterless component initializer; no operand stack change |
| 21 | bind.callback | function index u16 | Push a verified nonblocking timer callback of the current component |
| 22 | list.new | element layout index u16 | Push a checked list handle |
| 23 | list.append | element layout index u16 | Pop inline element words and list handle; append |
| 24 | list.length | element layout index u16 | Pop handle; push u32 length |
| 25 | list.get | element layout index u16 | Pop u32 index and handle; push element words |
| 26 | list.release | element layout index u16 | Pop and release the owned list handle |
| 27 | child.descriptions | none | Mark the read-only, nonblocking component method returning a list of descriptions |
| 28 | describe.configured | component index u16 | Pop configuration words and push a checked owned description handle |
| 29 | configuration.load | configuration slot u16 | Read an immutable configuration slot of the current component |
| 30 | description.release | none | Pop and release an owned description |
| 31 | describe.keyed | component index u16, key layout index u16 | Pop configuration and key words; push a checked owned description handle |
| 32 | event.connect | component index, event index, handler function index (all u16) | Pop rank i32 and descriptor, append a checked parent connection, push the descriptor |
| 33 | event.emit | event index u16 | Pop the copyable event payload; push admission status u8 (0 accepted, 1 queue full, 2 out of memory) |
| 34 | event.emit.owned | event index u16 | Consume the owned payload; push one optional handle for each owned handle slot (empty on success), followed by admission status u8 |
| 35 | event.connect.owned | component index, event index, handler index (u16 each), access u8 (0 read, 1 mutable, 2 move) | Pop rank and description; push the same description with an independently ranked connection |
| 36 | job.schedule | native function index u16, completion count u16, completion function indices u16 | Pop completion ranks, job rank and request words; push u8 admission status (0 accepted, 1 event queue full, 2 job queue full, 3 out of memory) |
| 37 | job.schedule.owned | native function index u16, completion count u16, then each completion function index u16 and payload access u8 | Consume the request and transfer owned allocations; push optional handle slots for rejected input, followed by admission status u8 |

Binary operator IDs: add=0, subtract=1, multiply=2, divide=3, remainder=4, equal=5, not equal=6, less=7, less or equal=8, greater=9, greater or equal=10. Comparisons produce bool. Arithmetic and narrowing conversions fault on overflow; division and remainder fault on zero divisors. Branch offsets are absolute relative to the beginning of the function's instruction bytes and must identify instruction boundaries.

The loader rejects malformed image boundaries, invalid type IDs, unknown instructions, out-of-range references and non-instruction branch targets. It also checks stack types, branch joins, component field layouts and method ownership before activation. It is not a full ownership verifier; the compiler is trusted. The runtime checks stack/storage limits, argument and return values, arithmetic, conversions, and instruction budget. Source locations are retained by the emitter in a separate host-side map; the executable image does not carry source text or effect metadata.

The PC runner reports faults with function name and instruction byte offset. The core is independent of host I/O and suitable for integration with a target adapter; ESP32 deployment is implemented; source-level application activation and allocation budgets still require integration.
