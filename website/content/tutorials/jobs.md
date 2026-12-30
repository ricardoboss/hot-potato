---
title: Schedule blocking native work
description: Use a native worker without blocking component callbacks.
---

Use jobs when a native operation might block the dispatcher. Read the [component counter](/tutorials/timers/counter/) if component state is new to you.

## Lessons

1. [Submit a native job](/tutorials/jobs/submit/): Schedule one request and observe its completion.
2. [Handle both kinds of failure](/tutorials/jobs/failure/): Distinguish admission from the native result.
3. [Schedule for a UTC date](/tutorials/jobs/deadline/): Run accepted jobs at a specified time.
