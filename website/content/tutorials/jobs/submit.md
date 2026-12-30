---
title: 1. Submit a native job
description: Submit one bounded request from a nonblocking component method.
---

## Dispatcher and native worker

Components run their callbacks on the dispatcher. A blocking network call could prevent every other component from receiving events. `Job.Schedule` puts the operation on the separate native worker instead.

A job takes one typed request (or no arguments for a parameterless native function). `completion:` names the nonblocking instance method the runtime calls with the result. The request here deliberately targets an unavailable local endpoint, so the first lesson works without setting up a server.

Save as `JobDemo.hp`:

```hotpotato-device lilygo-t5-v2-4-q299-a
import Core.Components;
import Core.Jobs;
import Device.Http;
import Device.Http.HttpClient;

public class JobDemo : StatefulComponent<JobState> {}

class JobState : ComponentState<JobDemo, void> {
    u32 completed = 0;
    bool succeeded = false;

    [NonBlocking]
    public bool Submit() {
        var request = new GetRequest {
            Url = "http://127.0.0.1:1/",
            TimeoutSeconds = 1,
            MaximumResponseBytes = 32,
        };
        return match Job.Schedule(Get, move request, completion: Complete) {
            Ok => true,
            Error(rejected) => Reject(move rejected),
        };
    }

    [NonBlocking]
    bool Reject(move Rejected<GetRequest, JobError> rejected) {
        _ = move rejected;
        return false;
    }

    [NonBlocking]
    void Complete(move Result<HttpResponse, HttpError> response) {
        succeeded = match move response {
            Ok(value) => Success(move value),
            Error(_) => false,
        };
        completed++;
    }

    [NonBlocking]
    bool Success(move HttpResponse response) {
        _ = move response;
        return true;
    }

    [NonBlocking]
    public u32 Completed() { return completed; }

    [NonBlocking]
    public bool Succeeded() { return succeeded; }
}

[EntryPoint, NonBlocking]
public ComponentDescription Start() { return new JobDemo(); }
```

## Try it

```sh
hotpotato upload JobDemo.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke JobDemo.Submit
hotpotato invoke JobDemo.Completed
hotpotato invoke JobDemo.Succeeded
```

The first returns `true` when the job has been queued. Wait a second, then check `Completed`: it advances even though `Succeeded` is false. The callback executes after the worker finishes, not when you call `Schedule`.

Next: [handle both kinds of failure](/tutorials/jobs/failure/).
