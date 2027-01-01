# USB deployment protocol

The resident ESP32 runtime listens on UART0 at 115200 baud, 8 data bits, no parity, one stop bit. Do not toggle DTR or RTS when opening the port: these lines can reset the development board. Boot messages may precede the first response.

## Frames

All multi-byte fields are little-endian. Every message begins with this 17-byte header:

| Offset | Width | Field |
| --- | --- | --- |
| 0 | 4 | ASCII `HPD2` protocol signature |
| 4 | 1 | Message kind |
| 5 | 4 | Payload byte count, at most 32768 |
| 9 | 4 | IEEE CRC-32 of payload (polynomial `0xedb88320`, initial and final XOR `0xffffffff`) |
| 13 | 4 | Correlation ID; zero for unsolicited notifications |

The host sends the header and at most 2048 payload bytes. For a nonfinal window, the receiver sends a correlated ReceiveCredit message containing the cumulative payload bytes consumed as a u32. The host checks this offset before sending the next window. Empty payloads and the final window receive the normal command response instead of a credit. The device sends response frames in full. This limits outstanding request data to one 2 KiB window plus the header, which fits the ESP32's 4 KiB receive buffer even during synchronous callbacks. The original framing is incompatible; update the CLI and firmware together.

CRC-32 detects accidental corruption, not malicious traffic. The receiver rejects incomplete, oversized, malformed and corrupted requests. The PC owns the request queue and sends one request at a time. A credit or final response has a 15-second progress limit and a 65-second total request limit; these allow legitimate long callbacks without replaying ambiguous requests.

| Command | Payload | Success response |
| --- | --- | --- |
| 1 — Upload | Complete HPBC image | ApplicationChanged (SHA-256 image fingerprint) |
| 2 — Invoke | UTF-8 function name, then zero or more NUL-delimited decimal scalar arguments | UTF-8 result (empty for void) |
| 3 — Ping | Empty | Binary capability record (see below) |
| 4 — Patch | Binary delta (see below) | ApplicationChanged (SHA-256 image fingerprint) |
| 5 — Restart | Complete HPBC image | ApplicationChanged (SHA-256 image fingerprint) |
| 10 — Time configure | UTF-8 NTP server hostname or IPv4 address (1–253 bytes) | UTF-8 configuration result |
| 11 — Time status | Empty | UTF-8 UTC availability, NTP synchronization and local offset |
| 12 — Time offset | Signed little-endian i16 minutes from UTC (-1439…1439) | UTF-8 configuration result |
| 13 — Install | Complete HPBC image | ApplicationChanged (SHA-256 image fingerprint) |
| 14 — Persistent status | Empty | UTF-8 installed and running image fingerprints |

### Device messages

| Kind | Message | Correlation | Payload | Routing |
| --- | --- | --- | --- | --- |
| 128 | Success | Request ID | Binary capabilities or UTF-8 invocation result | Requester |
| 129 | Base mismatch | Request ID | UTF-8 error | Requester |
| 130 | ApplicationChanged | Request ID | SHA-256 active image fingerprint (32 bytes) | Requester and other active watchers |
| 131 | RuntimeFault | 0 | UTF-8 fault details | Active watchers |
| 132 | ApplicationCrashed | 0 | UTF-8 fault details (reserved for application lifecycle) | Active watchers |
| 133 | ApplicationOutput | 0 | UTF-8 output (reserved for autonomous application activity) | Active watchers |
| 134 | RuntimeStarted | 0 | Empty | Active watchers |
| 135 | Restart required | Request ID | UTF-8 error | Requester |
| 136 | Deployment busy | Request ID | UTF-8 explanation | Requester |
| 137 | ReceiveCredit | Request ID | u32 cumulative bytes consumed | Requester |
| 255 | Error | Request ID | UTF-8 error | Requester |

The shared host session assigns nonzero correlation IDs and routes outcomes to the originating CLI command. ApplicationChanged is both the successful deployment response and the state-change notification. Restart validates the complete candidate and evaluates its entry point before replacing all live component instances, even if the image is unchanged. Emit it only after atomic activation; failed deployments do not broadcast. The host checks the returned fingerprint against its candidate image before caching it. The device does not address individual CLI processes.

The runtime emits RuntimeStarted once after UART initialization. Receiving it invalidates an established host serial session, including capabilities and cached image; an in-flight request fails rather than being replayed. A newly connected host without an established session can receive the startup announcement before or during its first Ping without invalidating the empty session. A new connection renegotiates before the next upload. Notifications are live and are not replayed after reconnecting. A request timeout invalidates the physical session; reconnect before the next request without replaying the timed-out operation. The host then renegotiates capabilities and has no cached base image. USB removal is detected by the shared host session through OS serial-port enumeration, without firmware traffic. The host broadcasts DeviceDisconnected to active watchers, which exit and release the session. Runtime faults not associated with a request use correlation ID zero; invocation faults remain correlated error responses.

The uploader queries Ping before the first upload on a serial connection and caches the advertised capabilities until the connection closes. The capability record is binary, and incomplete or unrecognized records are rejected. Compatibility uses the bytecode format in the image header and the explicitly advertised accepted versions, not the product build version. Missing or unrecognized capability responses are rejected.

## Ping capabilities

Each field is encoded as tag u8, value length u16, then value bytes. Unknown tags are skipped, and duplicate known tags are rejected.

| Tag | Field | Value encoding | Required |
| --- | --- | --- | --- |
| 1 | Product version | UTF-8 | Yes |
| 2 | Supported bytecode versions | List of u16 | Yes |
| 3 | Supported patch versions | List of u8 | No |
| 4 | Maximum image bytes | u32 | Yes |
| 5 | Scalar native signatures | See bytecode format | No |
| 6 | Extended native signatures | See bytecode format | No |
| 7 | Reset cause | u8 | No |
| 8 | Main-task stack bytes | u32 | No |
| 9 | Optional supported commands | List of u8 command IDs (5 = Restart, 13 = Install, 14 = Persistent status) | No |
| 10 | Optional bytecode features | List of u8 feature IDs (1 = owned lists, 2 = configured component descriptions, 3 = typed component keys, 4 = component events, 5 = chained event connections, 6 = owned enum handle slots, 7 = owned event payloads, 8 = native job submission, 9 = owned native job payloads, 10 = application resource limits) | No |
| 11 | Maximum application resource limits | List of records: resource ID u8, maximum u32 | No |

Resource IDs: 1 = event handler slots, 2 = event sources, 3 = event subscriptions, 4 = native jobs, 5 = timers, 6 = components, 7 = component depth, 8 = object count, 9 = object bytes, 10 = instructions per invocation, 11 = call depth, 12 = operand stack words, 13 = local storage bytes. A limits field contains each known ID exactly once; future unknown IDs may be skipped.

Application images may end with a LIMT metadata table: marker ASCII LIMT, entry count u8, then ID u8 and value u32 per entry. Omitted resources use the device maximum. The uploader checks explicit limits against advertised ceilings; the runtime validates them independently. A hot reload that changes effective limits returns status 135 (Restart required). Explicit restart reinitializes application resources; a running native job must finish before changing its allocation budget.

Missing optional fields indicate unsupported features. The format is extensible without accepting obsolete unstructured capability strings.

## Differential patch format

All integers are little-endian. Patch v1 payload:

| Field | Encoding |
| --- | --- |
| Patch version | u8 (1) |
| Base image fingerprint | SHA-256, 32 bytes |
| Result image fingerprint | SHA-256, 32 bytes |
| Result image length | u16 |
| Copy operation | u8 (0), source offset u16, length u16 |
| Insert operation | u8 (1), length u16, literal bytes |

Copy ranges refer to the unchanged active image. Operations produce the replacement sequentially; the declared result length must not exceed the maximum image size. Verify base fingerprint, all ranges, result fingerprint, and HPBC structure before replacing the active buffer. A base mismatch returns status 129; the host sends the complete image. Reject other invalid patches without activation.

## Activation and lifecycle

An upload is received in a separate bounded buffer and structurally validated using `Program::load`. Only on success does it replace the active application. Invalid bytecode, checksum mismatch or incomplete transfer preserve the previous image. Invocations run one at a time using VM execution limits. A fault ends that invocation, not the resident process. The application remains in RAM until it is replaced or the device resets.

## Verified on hardware

A complete Fibonacci image (260 bytes) was uploaded and invoked on an ESP32-D0WD-V3. A different scalar program (466 bytes) replaced it without flashing. Invalid HPBC, incorrect CRC, and a truncated payload were rejected; successful invocation after each rejection confirmed the previous image remained active. An overflow fault was recoverable at the invocation boundary. A Windows x64 Native AOT CLI run measured 240 ms for compilation plus upload and 53 ms for invocation, including CLI startup.

Persistent installation validates the image, writes and verifies the inactive slot, activates at a safe boundary, and publishes its generation-numbered integrity record only after successful activation. If native work is running, install returns status 136; the host retries without changing the existing slot or live application. The newest intact committed image is attempted at boot; the older valid image is a fallback if activation fails. RAM uploads do not write the app partition.
