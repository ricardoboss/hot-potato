---
title: Schedule blocking native work
description: Use typed requests, job admission, completion callbacks and absolute UTC deadlines.
---

Event handlers run on the application dispatcher and must be nonblocking. Queue a job to execute a blocking native function on the separate worker. The function accepts either one typed request or no arguments.

## Submit a request

```hotpotato
var request = new GetRequest {
    Url = "http://127.0.0.1:1/",
    TimeoutSeconds = 1,
    MaximumResponseBytes = 32,
};
return match Job.Schedule(Get, move request, completion: Complete) {
    Ok => true,
    Error(rejected) => Reject(move rejected),
};
```

The request moves to the worker only on successful admission. `Rejected<GetRequest, JobError>` returns the owned request on rejection. The nonblocking completion method receives the actual native result, for example `move Result<HttpResponse, HttpError>`. Job admission errors are different from errors returned by the native function. Runtime faults are diagnostics.

## Run at an absolute time

The following example makes requests to a deliberately unavailable address. It demonstrates that a transport failure still reaches the completion callback rather than stopping the app.

{{device-example:ScheduledJob.hp}}

```sh
hotpotato upload examples/device/ScheduledJob.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke ScheduledJob.SubmitUtc 0
hotpotato invoke ScheduledJob.Completed
```

A deadline of zero is overdue when UTC is valid. The count advances once, even if the request itself fails. If UTC is not yet valid, the accepted job waits. You can also supply a UTC `DateTime` or `DateTimeOffset` as `at:`.

Set `rank:` when one queued job should be serviced ahead of another. Rank never interrupts a running job; bound requests and timeouts to keep the worker responsive.

Next: [make network requests](/tutorials/http/) or [present an e-paper frame](/tutorials/display/).
