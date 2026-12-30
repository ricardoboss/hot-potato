---
title: 2. Send a single GET
description: Read a response from your own server.
---

## Request and response

`GetRequest` specifies the URL, timeout in seconds and maximum body size in bytes. Replace the illustrative LAN address with the actual address from the previous lesson.

A successful transport delivers an `HttpResponse`: `Status` contains the HTTP status code, and `Body` contains the response bytes. An HTTP 404 is still an HTTP response, not a transport failure. A connection or time limit failure returns a typed `HttpError`.

Save as `HttpDemo.hp`:

```hotpotato-device lilygo-t5-v2-4-q299-a
import Core.Components;
import Core.Jobs;
import Device.Http;
import Device.Http.HttpClient;

public class HttpDemo : StatefulComponent<HttpState> {}

class HttpState : ComponentState<HttpDemo, void> {
    u32 completed = 0;
    u32 status = 0;
    u32 bytes = 0;

    [NonBlocking]
    public bool Submit() {
        var request = new GetRequest {
            Url = "http://192.168.1.10:8000/message.txt",
            TimeoutSeconds = 1,
            MaximumResponseBytes = 256,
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
        status = match move response {
            Ok(value) => Observe(move value),
            Error(_) => 0,
        };
        completed++;
    }

    [NonBlocking]
    u32 Observe(move HttpResponse response) {
        bytes = response.Body.Length;
        return response.Status;
    }

    [NonBlocking]
    public u32 Completed() { return completed; }

    [NonBlocking]
    public u32 Status() { return status; }

    [NonBlocking]
    public u32 Bytes() { return bytes; }
}

[EntryPoint, NonBlocking]
public ComponentDescription Start() { return new HttpDemo(); }
```

## Try it

```sh
hotpotato upload HttpDemo.hp --target lilygo-t5-v2-4-q299-a
hotpotato invoke HttpDemo.Submit
hotpotato invoke HttpDemo.Status
hotpotato invoke HttpDemo.Bytes
```

After completion, expect a status of 200 and a body length matching your file. If you get 0, check that the server is reachable. Try decreasing the response budget or stopping the server to exercise the failure path.

Next: [fetch periodically](/tutorials/http/periodic/).
