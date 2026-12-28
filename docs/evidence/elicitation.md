# Local extended form elicitation evidence

## SDK 2.4.1 surface

The `net8.0` and `net10.0` XML docs shipped with the installed packages were inspected. Run from the repository root after restore.

```bash
rg 'name="[MPT]:.*(IsMrtrSupported|InputRequiredException|InputRequiredResult|ForElicitation|ElicitResultJsonTypeInfo|RequestParams.InputResponses|RequestParams.RequestState|McpServer.ClientCapabilities|McpClientHandlers.ElicitationHandler|SendRequestAsync)' \
  <nuget-packages>/modelcontextprotocol.core/2.4.1/lib/{net8.0,net10.0}/ModelContextProtocol.Core.xml
rg 'name="[FTP]:.*(HttpServerSessionMode|HttpServerTransportOptions.SessionMode)' \
  <nuget-packages>/modelcontextprotocol.aspnetcore/2.4.1/lib/{net8.0,net10.0}/ModelContextProtocol.AspNetCore.xml
```

| Area | Observed SDK support and limits |
| --- | --- |
| MRTR | `McpServer.IsMrtrSupported`, `InputRequest.ForElicitation`, and `InputRequiredException` are public. The SDK serializes the exception's `InputRequiredResult`. The retried tool call exposes `RequestParams.InputResponses` and `RequestParams.RequestState`. The SDK can also resolve standard MRTR methods over older stateful connections, so the adapter checks the negotiated revision as well as `IsMrtrSupported`. |
| Capability negotiation | The SDK captures legacy client capabilities during `initialize` and projects modern request capabilities onto the request-scoped server. Its typed core elicitation capability normalizes a blank object to form support. The adapter checks the original modern metadata for the explicit core and extension form objects required by the specification. |
| Legacy server request | `McpServer.ElicitAsync` handles core elicitation. The SDK has no typed helper for `openai/elicitation/create`. The adapter uses the public `SendRequestAsync(JsonRpcRequest, CancellationToken)` on the request-scoped server and the public `ElicitResult` JSON type information. The request carries the extended schema directly. |
| Client dispatch | `McpClientHandlers.ElicitationHandler` handles standard `elicitation/create` requests and MRTR input requests of that method. The built-in client has no handler registration for the namespaced legacy method. The legacy test uses public `IClientTransport` and `ITransport` to answer that method through the official HTTP transport. |
| HTTP | Stateless Streamable HTTP supports MRTR on MCP `2026-07-28`. Legacy server-initiated requests require a stateful session with affinity. `StatefulForInitializeClients` enables those sessions and continues serving modern calls statelessly. A fully stateful endpoint requires modern clients to downgrade, as its sessions depend on `initialize`. |

[Pinned SDK source](https://github.com/modelcontextprotocol/csharp-sdk/tree/668a3f817e379f3b74353328ea75b9ac476c56eb) · [Pinned extended form specification](https://github.com/openai/mcp-extensions/blob/8ffe0f651cf6118f666f6c3e76904b1d98a86ae9/docs/spec.md#openai-form-elicitation)

## Protocol verification

```bash
dotnet test tests/Incursa.OpenAI.Mcp.ReferenceApp.Tests -c Release \
  --filter FullyQualifiedName~McpElicitationTests --logger 'console;verbosity=detailed'
```

A real SDK `McpClient` uses `HttpClientTransport` against the in-process ASP.NET Core reference server. The tests record JSON-RPC messages at the client transport boundary and assert their IDs, methods, schemas, and results. Both paths cover accept, decline, cancel, a successful retry, and two invalid submissions. Fallback cases cover missing capabilities, a blank or URL-only core elicitation declaration, and a legacy client advertising both capabilities against the default stateless endpoint. The fallback uses normal tool arguments and applies the same value validation.

A test-only tool exercises grouped steps, submit actions and a resource picker through both transports. The tests check invalid envelopes and selections for `InvalidParams`, distinguish a required empty-string action from a missing answer, and preserve cancel and decline. The MRTR test also sends an unrelated response key and verifies the SDK requests the expected input again. The sample catalog remains unchanged.

### Modern stateless HTTP

In the retry case, the initial tool call receives the following response. The excerpt omits the SDK's server identity metadata.

```json
{
  "jsonrpc": "2.0",
  "id": 2,
  "result": {
    "resultType": "input_required",
    "inputRequests": {
      "details": {
        "method": "elicitation/create",
        "params": {
          "mode": "form",
          "message": "Enter a synthetic label and number of copies.",
          "requestedSchema": {"type":"object","properties":{}},
          "_meta": {
            "openai/elicitation": {
              "requestedSchema": {
                "type": "object",
                "properties": {
                  "label": {
                    "type": "string",
                    "pattern": "^[A-Z]{2,12}$",
                    "x-openai-suggestions": [{"const":"ALPHA","title":"Alpha"},{"const":"BETA","title":"Beta"}]
                  },
                  "copies": {"type":"integer","minimum":1,"maximum":5}
                },
                "required": ["label","copies"]
              }
            }
          }
        }
      }
    },
    "requestState": "details"
  }
}
```

The SDK continues the call with `inputResponses.details` containing `{"action":"accept","content":{"label":"alpha","copies":"2"}}`. The server returns another `input_required` response with the correction prompt and a fresh `details-retry` key. The SDK sends the valid submission in a new JSON-RPC request.

```json
{
  "jsonrpc": "2.0",
  "id": 4,
  "method": "tools/call",
  "params": {
    "name": "reference_collect_details",
    "_meta": {
      "io.modelcontextprotocol/protocolVersion": "2026-07-28",
      "io.modelcontextprotocol/clientInfo": {"name":"reference-form-test","version":"1.0"},
      "io.modelcontextprotocol/clientCapabilities": {
        "elicitation": {"form":{}},
        "extensions": {"openai/elicitation":{"form":{}}}
      }
    },
    "inputResponses": {"details-retry":{"action":"accept","content":{"label":"ALPHA","copies":2}}},
    "requestState": "details-retry"
  }
}
```

The final result has `resultType: "complete"` and `structuredContent` of `{"status":"accepted","message":"Details collected.","values":{"label":"ALPHA","copies":2}}`.

### Legacy stateful HTTP

The client declares `extensions["openai/elicitation"].form` in `initialize` and receives a session ID. During the single `tools/call`, the server sends the form on the HTTP response stream and the scripted client replies to its JSON-RPC ID.

```json
{"jsonrpc":"2.0","id":1,"method":"openai/elicitation/create","params":{"mode":"form","message":"Enter a synthetic label and number of copies.","requestedSchema":{"type":"object","properties":{"label":{"type":"string","pattern":"^[A-Z]{2,12}$","x-openai-suggestions":[{"const":"ALPHA","title":"Alpha"},{"const":"BETA","title":"Beta"}]},"copies":{"type":"integer","minimum":1,"maximum":5}},"required":["label","copies"]}}}
```

```json
{"jsonrpc":"2.0","id":1,"result":{"action":"accept","content":{"label":"ALPHA","copies":2}}}
```

The original tool call returns `structuredContent.status: "accepted"` and the validated values. If the first answer is invalid, the server sends a second server-to-client request before returning the original tool result.

## Live host qualification

Native ChatGPT rendering, client capability declaration, and continuation are unverified. The local tests establish the server and transport behavior using scripted responses.
