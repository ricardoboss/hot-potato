---
title: 2. Handle both kinds of failure
description: Distinguish an immediately rejected submission from a later typed result.
---

## Admission

Look at `Submit` from the last lesson. `Job.Schedule` returns immediately. Success means the runtime accepted the work and reserved space for completion. An `Error(rejected)` means the job was not accepted; the `Rejected<GetRequest, JobError>` contains the original request, so ownership is not lost.

```hotpotato
return match Job.Schedule(Get, move request, completion: Complete) {
    Ok => true,
    Error(rejected) => Reject(move rejected),
};
```

## Completion

The worker executes `Get`, whose return type is `Result<HttpResponse, HttpError>`. The completion handler receives that exact result. A connection failure reaches the `Error` arm. The runtime does not call a separate error callback. A runtime fault, in contrast, is reported through diagnostics.

```hotpotato
succeeded = match move response {
    Ok(value) => Success(move value),
    Error(_) => false,
};
```

Try submitting several jobs using the previous example. Then read `Completed`. Only accepted jobs can complete; a rejected call does not increment it. When a job should run ahead of another pending one, specify `rank:`; a larger rank does not interrupt running work.

Next: [schedule for a UTC date](/tutorials/jobs/deadline/).
