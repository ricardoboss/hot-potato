---
title: device
description: Discover, provision and inspect embedded devices.
---

## Usage

```sh
hotpotato device list [options]
hotpotato device setup [options]
hotpotato device wifi configure|status|forget [options]
hotpotato device time status [options]
hotpotato device time configure <server> [options]
hotpotato device time offset <offset> [options]
hotpotato device app status [options]
```

## Options

| Name | Required | Default | Options | Description |
| --- | --- | --- | --- | --- |
| `--port` | When selection is ambiguous and noninteractive | Automatic discovery | Serial port | Select a serial device (all subcommands except list). |
| `--trace-protocol` | No | Off | — | Print decoded protocol requests and responses (Wi-Fi, time and app status). |
| `--yes` | Noninteractive setup | Off | — | Confirm replacement of the firmware (setup only). |
| `--wait` | No | Off | — | Wait up to 30 seconds for Wi-Fi to connect (wifi configure only). |
| `-?`, `-h`, `--help` | No | Off | — | Show command help. |

## Examples

### List and setup

```sh
hotpotato device list
hotpotato device setup
```

`list` inspects USB serial adapters without opening them. `setup` installs the resident runtime and requires exclusive access and firmware-replacement confirmation (`--yes` for non-interactive use).

All device commands use shared discovery: select the only recognized USB serial candidate automatically, prompt when several qualify, or pass `--port PORT` explicitly. Noninteractive commands with multiple candidates require an explicit port.

### Wi-Fi

```sh
hotpotato device wifi configure --wait
hotpotato device wifi status
hotpotato device wifi forget
```

`configure` prompts for credentials. `forget` removes saved credentials.

### Time

```sh
hotpotato device time status
hotpotato device time configure pool.ntp.org
hotpotato device time offset +01:00
```

Set an NTP hostname or IPv4 address and an explicit local UTC offset independently. Settings persist on the device.

### Installed application

```sh
hotpotato device app status
```

Shows the installed and running application fingerprints.
