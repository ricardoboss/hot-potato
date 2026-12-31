---
title: device
description: Discover, provision and inspect embedded devices.
---

## List and setup

```sh
hotpotato device list
hotpotato device setup
```

`list` inspects USB serial adapters without opening them. `setup` installs the resident runtime and requires exclusive access and firmware-replacement confirmation (`--yes` for non-interactive use).

All device commands use shared discovery: select the only recognized USB serial candidate automatically, prompt when several qualify, or pass `--port PORT` explicitly. Noninteractive commands with multiple candidates require an explicit port.

## Wi-Fi

```sh
hotpotato device wifi configure --wait
hotpotato device wifi status
hotpotato device wifi forget
```

`configure` prompts for credentials. `--wait` waits up to 30 seconds for a connection. `forget` removes saved credentials.

## Time

```sh
hotpotato device time status
hotpotato device time configure pool.ntp.org
hotpotato device time offset +01:00
```

Set an NTP hostname or IPv4 address and an explicit local UTC offset independently. Settings persist on the device.

## Installed application

```sh
hotpotato device app status
```

Shows the installed and running application fingerprints.
