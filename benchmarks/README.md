# Deployment benchmark

Run from a Windows host with the Hot Potato CLI installed and a connected development board. The benchmark replaces the active application; stop other watch sessions to avoid mixing their traffic into the measurements.

```powershell
.\benchmarks\Measure-Deployment.ps1
```

The script generates five-file scalar applications at several sizes, records compile-and-upload timings from the real watch command, and verifies the result of each deployment. It also builds larger images on the host without attempting to transfer them. Use `-Port COM3` to select a specific device. Results and raw protocol logs are written to the reported temporary directory.

## 2026-12-28: ESP32, alpha.14

Classic ESP32, Windows x64 Native AOT CLI, UART at 115200 baud (8N1), max image size 32,768 bytes. Median of three repeated edits on the same connection:

| Image (bytes) | Full (ms) | One-literal patch (ms) | Distributed patch (bytes / ms) |
| ---: | ---: | ---: | ---: |
| 1,037 | 102 | 24 | 122 / 38 |
| 4,169 | 381 | 25 | 302 / 62 |
| 8,171 | 736 | 32 | 532 / 88 |
| 16,349 | 1,464 | 47 | 1,002 / 143 |
| 24,527 | 2,191 | 61 | 1,472 / 199 |
| 32,705 | 2,923 | 81 | 1,942 / 257 |

Single-literal patches were 81 bytes at every size. Distributed patches changed a literal in all but one generated function. Each distributed patch is one sample. First full upload at the largest size took 2.946 s. At 32,705 bytes the full transfer and response took 2.890 s; compilation and other host work accounted for roughly 33 ms. The stopwatch excludes debounce (100 ms), watch process startup and optional invocation.

Larger host-only builds, including CLI startup, restore and build artifact writes:

| Image (bytes) | Median build (ms) |
| ---: | ---: |
| 65,417 | 112 |
| 98,303 | 173 |
| 114,833 | 191 |
| 130,493 | 236 |

Linear extrapolation of measured full-transfer rate and host build cost reaches ten seconds near 111,000 bytes (109 KiB). This is not a measured transfer: the current device rejects images above 32 KiB. Throughput is approximately 11.3 kB/s; the 115200 baud theoretical maximum is 11.52 kB/s. Raising image limits, UART speed or implementing incremental compilation changes the estimate.

## Alpha.15 verifier regression check

One near-limit sample (32,705 bytes): full save-to-upload 2,957 ms, 81-byte patch 115 ms, distributed 1,942-byte patch 291 ms. The firmware accepted the largest image after stack verification was added.

## Alpha.16 entry-point regression check

With a real application root (187 generated functions, 32,646 bytes): full save-to-upload 2,971 ms, 81-byte patch 135 ms, distributed 1,932-byte patch 313 ms. The 1,152-byte application uploaded in 123 ms, and its 81-byte patch took 29 ms. The 65,532-byte host-only build took 124 ms. Single samples; the 32 KiB device limit is unchanged.

Alpha.17 retained the verified image in RAM and switched the UART adapter to safe HAL APIs. At 32,646 bytes: full save-to-upload 3,028 ms, 81-byte patch 196 ms, distributed 1,932-byte patch 409 ms (one sample each). The same image limit remains.

## 2026-12-29: source-file IR cache

The Native AOT CLI supports a persistent project-local IR cache. Compare separate process builds (including restore and artifact writes) with the earlier CLI using:

```powershell
.\benchmarks\Measure-Compilation.ps1 -Cli hotpotato -BaselineCli C:\path\to\previous\hotpotato.exe
```

Median of three builds per input on Windows, with four application function groups and a local source-library dependency:

| Functions | Image (bytes) | Previous (ms) | Cold (ms) | Unchanged (ms) | Local body edit (ms) | Library body edit (ms) | Library API edit (ms) |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 187 | 32,688 | 119 | 143 | 121 | 118 | 100 | 132 |
| 750 | 130,650 | 404 | 386 | 285 | 341 | 333 | 357 |

Small separate-process builds are similar in speed; startup, parsing and declaration binding remain. Large unchanged builds benefit from reusing lowered IR. All compared images matched. The 130,650-byte image is a host-only benchmark, not an ESP32 upload.

With the existing five-file 32,737-byte device fixture, the physical ESP32 accepted all changes with both CLIs. Median of three small edits:

| Transfer | Previous compile + upload | Incremental compile + upload |
| --- | ---: | ---: |
| Full image | 3,058 ms | 3,034 ms |
| 81-byte patch | 242 ms | 178 ms |

The 81-byte wire transfer remained 157–158 ms, so the improvement comes from less host work. Watch retains the parsed syntax and IR in memory and updates the on-disk artifact on a miss. Timings exclude debounce and optional invocation.
