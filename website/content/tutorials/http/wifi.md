---
title: 1. Connect to Wi-Fi
description: Provision device-owned credentials and prepare a local server.
---

## Configure the device

Wi-Fi credentials belong to the device. They are not stored in the application or its source files. Run:

```sh
hotpotato device wifi configure --wait
hotpotato device wifi status
```

Enter the network name and password at the prompts. The `--wait` option waits until connected or reports failure. Keep the device and test server on the same accessible local network.

## Prepare a response

If you have Python installed, run the following in a directory containing only files you want to serve on your LAN (for example a text file `message.txt` containing Hello):

```sh
python -m http.server 8000
```

Find your PC's LAN IP address, not `127.0.0.1`. Try `http://YOUR-PC-IP:8000/message.txt` in a browser. Stop the server with Ctrl+C when finished. If a firewall needs a rule, permit access only on the trusted local network.

Next: [send a single GET](/tutorials/http/get/).
