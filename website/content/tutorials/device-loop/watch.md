---
title: 2. Change code while it runs
description: Automatically build and deploy source edits.
---

With the `Answer.hp` example from lesson 1, start watch:

```sh
hotpotato watch Answer.hp --invoke Answer
```

Save a change from 43 to 44. Watch builds the changed source, uploads it, and prints the new answer. In another terminal, `hotpotato invoke Answer` calls the active application using the existing watcher connection.

Debug watch sends a binary patch when it is smaller than the full image and validates the replacement before activation. Compatible component state and timer subscriptions survive a Debug reload. Changes to live state layouts require a hot restart. Initializers do not rerun for retained state. In a project directory, `hotpotato watch .` watches the whole project.
