---
title: 3. Recover from invalid edits
description: Watch a compilation diagnostic without losing the running app.
---

With watch still running, remove the semicolon after `return 44` in `Answer.hp` and save. This intentionally creates invalid source. The compiler reports a diagnostic and sends no application. Invoke `Answer` from your second terminal: the last good value is still 44.

Restore the semicolon and change the value to 45. Save and invoke again. The new build should run. Stop watch with Ctrl+C when finished.

The [event tutorial](/tutorials/events/) also shows how component state survives changed event connections.
