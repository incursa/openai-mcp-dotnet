# Local MCP Events webhook evidence

Run from the repository root.

```bash
dotnet test tests/Incursa.OpenAI.Mcp.ReferenceApp.Tests -c Release \
  --filter FullyQualifiedName~McpEventTests
```

The tests use SDK 2.5.0 `McpClient` and `HttpClientTransport` against the reference app's authenticated `/mcp` endpoint on Kestrel. A separate Kestrel listener verifies each raw webhook request using HMAC-SHA256 and a key generated at runtime. A test-only callback validator maps the fixture's synthetic HTTPS URL to its HTTP listener. Other destinations go through the default validator. The local tests exercise protocol and signature behavior over HTTP. Live TLS and ChatGPT or other host interoperability remain unverified. [Pinned protocol references](../upstream-references.md#event-webhook-conformance)

| Tested behavior | Observed result |
| --- | --- |
| Modern discovery and legacy initialization | `capabilities.extensions["io.modelcontextprotocol/events"]` is present. `events/list` exposes `reference.signal` with `delivery: ["webhook"]` and input and payload schemas. Both versions reject poll and stream calls. A separate test catalog verifies the exact wire shape with and without a display title on both versions. |
| Subscribe and refresh | The receiver verifies the signed challenge and echoes it. The challenge and the event carry the issued subscription ID. Refresh keeps that ID and advances `refreshBefore`. The stored key is protected. |
| Signed event | Publishing through the sample endpoint sends the event name, stable event ID, occurrence timestamp and synthetic payload. The receiver verifies the signature over the exact body bytes. |
| Transient failure and duplicate IDs | A `503` triggers a retry with the same webhook ID and body and a new timestamp and signature. Publishing the upstream event twice leaves one processed occurrence per subscription. |
| Authorization and validation | A caller without subscription scope receives `-32024` before verification. Revoking delivery access stops delivery to an active subscription. Invalid arguments, signing key and HTTP callback receive `-32602`. An unsupported mode receives `-32026`. A prohibited destination or wrong challenge echo receives `-32027`, and no subscription is activated. |
| Unsubscribe and expiry | Another tenant cannot cancel the owner's subscription. An owner can cancel it and stop subsequent deliveries, including pending retries when the same subscription key is registered anew. Advancing the injected clock to the expiration boundary prevents delivery and leaves the expired record pruned. |
