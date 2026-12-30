# Capability matrix

The reference app registers global and thread entrypoints, UI display metadata, and composer mention search in its authenticated MCP catalog. Composer mentions are its sole OpenAI server capability, advertised in `capabilities.extensions` for MCP `2025-11-25` `initialize` and `2026-07-28` `server/discover`. [Local discovery evidence](evidence/discovery.md)

The source build explicitly declares MCP Apps global and thread entrypoints under `_meta.ui` alongside the OpenAI entries under `_meta["openai/ui"]`. Portable resource modes appear on the listing, and the OpenAI modes remain on the content. The sample built with released Incursa 1.0.0 packages retains its original OpenAI metadata.

The synthetic form tool is callable through the same catalog. Extended form support is declared by the client. [Local elicitation evidence](evidence/elicitation.md)

Live ChatGPT installation, navigation, rendering, deep-link delivery, the composer picker, native form rendering and continuation, and event webhook interoperability are unverified.

See the [live-host qualification checklist and evidence](live-host-qualification.md).

| Capability | .NET server/shared | Reference MCP catalog | Browser/host |
| --- | --- | --- | --- |
| Global entrypoint | Tool registration | `tools/list` metadata and callable with `{}` | Global navigation |
| Thread entrypoint | Tool registration | `tools/list` metadata and callable with `{}` | Thread content tab |
| File entrypoint | Dot-prefixed extensions and opaque file references | Absent | Desktop controls viewer approval and defaults the tab to the filename |
| HTTP(S) deep link entrypoint | Scheme and authority checks for URL patterns, full URL inputs, site association targets and tab reuse DTOs | Absent | Desktop verifies sites, prompts and routes links in local threads |
| App and tab labels | SDK tool title and icons, server icon fallback | Reference projects title | Desktop/web can override via document title and favicon |
| Sandbox permissions | Opt-in `localNetwork` and `loopbackNetwork` on UI resource content | Absent | Desktop controls access |
| Occluding rectangles | Shared host-context DTO | Absent | Desktop/web supply viewport bounds |
| Inline/fullscreen display | MCP Apps listing or content hints and OpenAI content hints | Both modes, inline preferred | Host chooses the initial mode |
| Picture-in-picture | MCP Apps resource metadata only (`pip`) | Absent | Host controls availability |
| App-relative deep links | Desktop, mobile and web URI helpers, host state and `openai/notifications/navigate` parameters | Links target the global tool | Desktop/web use navigate after initialization. Mobile uses host-context updates. The sample reads host context only. |
| Composer mentions | Capability with optional `searchHint` and resource-link search registration | App-visible, read-only search returns tenant-scoped resource links | Composer picker |
| Settings | Capability, layout and schema validation, partial update and effective value checks. Applications register the tools. | Absent | Host settings UI |
| Onboarding | Separate plugin manifest example | Packaged skill declared in the manifest | Host executes the skill |
| Extended form schema | Steps, submit actions, descriptions, thumbnails, resource previews, URI pickers, schema and answer validation | Suggestions and string pattern only | Host renders supported inputs |
| Extended forms over MRTR | SDK input-required results and keyed continuations on stateless HTTP | `reference_collect_details` on MCP `2026-07-28` with both form capabilities | Local SDK client resolves input and retries the call |
| Legacy extended forms | SDK server request on a bidirectional session | Same tool on MCP `2025-11-25` with stateful legacy HTTP enabled and the extended form capability declared | Local SDK client uses a test responder for the namespaced method |
| Form fallback | Tool arguments with server-side validation | `reference_collect_details` accepts direct values when a form is unavailable | Ordinary tool call |
| Model context | Content, groups, presentation metadata, text thumbnails, structured content, update IDs and host state | Absent | Browser method |
| Message initiation | User messages and drafts with resource links, titles and descriptions | Absent | Browser method |
| Annotations | No server wire contract | Absent | Browser Annotation API |
| File resources/write | Read metadata, absolute file-open paths and write contracts | Absent | Host-mediated ETags and writes |
| WebMCP and view state | No server capability | Absent from discovery | Official JavaScript bridge and host |
| Events webhook | SEP-3415 Beta only (capabilities.extensions, callback error -32027). Alternate profile constants are contract-only. Optional event titles, webhook handlers, verified subscriptions, signed delivery and bounded retries | `io.modelcontextprotocol/events` and the webhook-only `reference.signal` event. `events/list`, `events/subscribe`, and `events/unsubscribe` over Streamable HTTP | Local callback receiver verifies signatures and deduplicates events per subscription. [Local webhook evidence](evidence/events-webhooks.md) |
| Events poll/stream | Unimplemented | Absent | — |
