# Capability matrix

The reference app registers global and thread entrypoints, UI display metadata, and composer mention search in its authenticated MCP catalog. Composer mentions are its sole OpenAI server capability, advertised in `capabilities.extensions` for MCP `2025-11-25` `initialize` and `2026-07-28` `server/discover`. [Local discovery evidence](evidence/discovery.md)

The synthetic form tool is callable through the same catalog. Extended form support is declared by the client. [Local elicitation evidence](evidence/elicitation.md)

Live ChatGPT installation, navigation, rendering, deep-link delivery, the composer picker, and native form rendering and continuation are unverified.

| Capability | .NET server/shared | Reference MCP catalog | Browser/host |
| --- | --- | --- | --- |
| Global entrypoint | Tool registration | `tools/list` metadata and callable with `{}` | Global navigation |
| Thread entrypoint | Tool registration | `tools/list` metadata and callable with `{}` | Thread content tab |
| File entrypoint | Metadata and contracts | Absent | Host opens opaque file URI |
| Inline/fullscreen display | Resource metadata | UI content advertises both modes and prefers inline | Host renders entrypoints fullscreen under the pinned contract |
| Deep links | Desktop and mobile URI helpers, host-state DTO | Links target the registered global tool | Official bridge receives host context and the reference view filters projects |
| Composer mentions | Capability and tool registration | App-visible, read-only search returns tenant-scoped resource links | Composer picker |
| Settings | Capability and typed tool contracts | Absent | Host settings UI |
| Onboarding | Manifest example | Packaged skill declared in the manifest | Host executes the skill |
| Extended forms over MRTR | SDK input-required results and keyed continuations on stateless HTTP | `reference_collect_details` on MCP `2026-07-28` with both form capabilities | Local SDK client resolves input and retries the call |
| Legacy extended forms | SDK server request on a bidirectional session | Same tool on MCP `2025-11-25` with stateful legacy HTTP enabled and the extended form capability declared | Local SDK client uses a test responder for the namespaced method |
| Form fallback | Tool arguments with server-side validation | `reference_collect_details` accepts direct values when a form is unavailable | Ordinary tool call |
| Model context | Shared DTO | Absent | Browser method |
| Message initiation | Shared DTO | Absent | Browser method |
| File resources/write | Metadata and URI contracts | Absent | Host-mediated ETags and writes |
| WebMCP | Documentation | Absent | Browser `document.modelContext` |
| Events webhook | Vendor-neutral webhook services and explicit profiles | Absent | Callback receiver |
| Events poll/stream | Unimplemented | Absent | — |
