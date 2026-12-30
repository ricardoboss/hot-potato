---
title: 2. Change code while it runs
description: Automatically build and deploy source edits.
---

With the `Answer.hp` example from lesson 1, start watch:

```sh
hotpotato watch Answer.hp --invoke Answer
```

Save a change from 43 to 44. Watch builds the changed source, uploads it, and prints the new answer. In another terminal, `hotpotato invoke Answer` calls the active application using the existing watcher connection.

Debug watch sends a binary patch when it is smaller than the full image and validates the replacement before activation. Unchanged component state can be preserved. In a project directory, `hotpotato watch .` watches the whole project.

Next: [recover from invalid edits](/tutorials/device-loop/failure/).
