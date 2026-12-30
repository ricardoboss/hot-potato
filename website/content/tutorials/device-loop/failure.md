---
title: 3. Recover from invalid edits
description: Watch a compilation diagnostic without losing the running app.
---

With watch still running, remove the semicolon after `return 44` in `Answer.hp` and save. This intentionally creates invalid source. The compiler reports a diagnostic and sends no application. Invoke `Answer` from your second terminal: the last good value is still 44.

Restore the semicolon and change the value to 45. Save and invoke again. The new build should run. Stop watch with Ctrl+C when finished.

Try the [timer counter](/tutorials/timers/) next. It is an autonomous app that keeps running without a host command. The [event tutorial](/tutorials/events/) then shows how component state survives changed event connections.
