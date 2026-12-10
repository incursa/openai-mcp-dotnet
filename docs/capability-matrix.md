# Capability matrix

This matrix states library responsibility and intended support. Live-host status is recorded in verification evidence, not inferred from protocol tests.

See the [live-host qualification checklist and evidence](live-host-qualification.md).

| Capability | .NET server/shared | Browser/host | Compatibility note |
| --- | --- | --- | --- |
| Global entrypoint | Supported metadata | Official JS bridge | Global tool accepts `{}` |
| Thread panel | Supported metadata | Official JS bridge | Thread tool accepts `{}` |
| File entrypoint | Supported metadata/contracts | Host opens opaque file URI | Desktop host support varies |
| Inline/fullscreen display | Supported resource metadata | Host rendering | Entrypoints open fullscreen |
| Deep links | Typed registration/context | Host navigation | Android support varies |
| Settings | Capability and typed tool contracts | Host settings UI | Server persists values |
| Onboarding | Manifest contract/example | Host executes packaged skill | No runtime C# handler |
| Composer mentions | Capability/search contracts | Host composer UI | Search tool must be read-only and app-visible |
| Extended forms | MRTR and legacy helpers | Host elicitation UI | MRTR requires core and OpenAI form capabilities |
| Model context | Shared DTO/example only | Browser method | Replaces prior app-instance context |
| Message initiation | Shared DTO/example only | Browser method | Supports send and editable draft |
| File resources/write | Metadata and safe URI contracts | Host-intercepted methods | ETag semantics are host-mediated |
| WebMCP | Documentation/example only | Browser `document.modelContext` | Desktop-only; no C# browser port |
| Events webhook | Supported | Host callback receiver | SEP-3415 and OpenAI profiles explicit |
| Events poll/stream | Not advertised | Not implemented | Follow-up after stable SDK transport hooks |
