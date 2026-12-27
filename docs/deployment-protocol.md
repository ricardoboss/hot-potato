# USB deployment protocol

The resident ESP32 runtime listens on UART0 at 115200 baud, 8 data bits, no parity, one stop bit. Do not toggle DTR or RTS when opening the port: these lines can reset the development board. Boot messages may precede the first response.

## Frames

All multi-byte fields are little-endian. Each request and response begins with this 13-byte header:

| Offset | Width | Field |
| --- | --- | --- |
| 0 | 4 | ASCII `HPD1` protocol signature |
| 4 | 1 | Command or response status |
| 5 | 4 | Payload byte count, at most 32768 |
| 9 | 4 | IEEE CRC-32 of payload (polynomial `0xedb88320`, initial and final XOR `0xffffffff`) |

Immediately after the header, send exactly the declared number of bytes. CRC-32 detects accidental corruption, not malicious traffic. A receiver scans for the signature after a timeout; it rejects incomplete, oversized, malformed and corrupted requests. Wait for the response before sending another request.

| Command | Payload | Success response |
| --- | --- | --- |
| 1 — Upload | Complete HPBC image | UTF-8 upload confirmation |
| 2 — Invoke | UTF-8 function name, then zero or more NUL-delimited decimal scalar arguments | UTF-8 result (empty for void) |
| 3 — Ping | Empty | Binary capability record (see below) |
| 4 — Patch | Binary delta (see below) | UTF-8 patch confirmation |

Responses use the same framing; 128 means success, 129 means patch base mismatch, and 255 means error, with a binary Ping response or a UTF-8 message for other commands. Runtime faults report the function and bytecode offset. No unsolicited application messages are defined.

The uploader queries Ping before the first upload on a serial connection and caches the advertised capabilities until the connection closes. The capability record is binary, and incomplete or unrecognized records are rejected. Compatibility uses the bytecode format in the image header and the explicitly advertised accepted versions, not the product build version. Missing or unrecognized capability responses are rejected.

## Ping capabilities

| Field | Encoding |
| --- | --- |
Each field is encoded as tag u8, value length u16, then value bytes. Unknown tags are skipped, and duplicate known tags are rejected.

| Tag | Field | Value encoding | Required |
| --- | --- | --- | --- |
| 1 | Product version | UTF-8 | Yes |
| 2 | Supported bytecode versions | List of u16 | Yes |
| 3 | Supported patch versions | List of u8 | No |
| 4 | Maximum image bytes | u32 | Yes |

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
