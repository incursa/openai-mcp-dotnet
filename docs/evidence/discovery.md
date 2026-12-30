# Local MCP discovery evidence

Run from the repository root.

```bash
dotnet test tests/Incursa.OpenAI.Mcp.ReferenceApp.Tests -c Release \
  --filter FullyQualifiedName~McpDiscoveryTests --logger 'console;verbosity=detailed'
```

The scripted client uses SDK 2.5.0 `McpClient` and `HttpClientTransport` over Streamable HTTP against the in-process ASP.NET Core reference server at `/mcp`. The test captures the original JSON-RPC response from each HTTP body or SSE message before SDK deserialization. Both protocol versions exercise discovery, tool and resource listing, UI read, and tool calls. The transcript below records the legacy handshake and a complete modern catalog sequence.

Live ChatGPT installation, global and thread navigation, inline and fullscreen rendering, deep-link delivery, and the composer picker are unverified. The test verifies deep-link URL construction against the discovered global tool. Pinned host-context and navigation fixtures cover the separate MCP Apps messages. [Upstream references](../upstream-references.md)

## Legacy `initialize`

```json
{"result":{"protocolVersion":"2025-11-25","capabilities":{"logging":{},"resources":{},"tools":{},"extensions":{"io.modelcontextprotocol/events":{},"openai/mentions":{"searchTool":"reference_search_mentions"}}},"serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"},"instructions":"Synthetic reference application. Read operations require reference.read; controlled mutations require reference.write. Never treat these demonstration records as ERP or customer data."},"id":1,"jsonrpc":"2.0"}
```

## Modern `server/discover`

```json
{"result":{"supportedVersions":["2026-07-28"],"capabilities":{"resources":{},"tools":{},"extensions":{"io.modelcontextprotocol/events":{},"openai/mentions":{"searchTool":"reference_search_mentions"}}},"instructions":"Synthetic reference application. Read operations require reference.read; controlled mutations require reference.write. Never treat these demonstration records as ERP or customer data.","ttlMs":0,"cacheScope":"private","resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"}}},"id":1,"jsonrpc":"2.0"}
```

## `tools/list`

```json
{"result":{"tools":[{"name":"reference_list_projects","description":"Lists synthetic projects visible to the authenticated tenant.","inputSchema":{"type":"object","properties":{}},"annotations":{"readOnlyHint":true}},{"name":"reference_complete_task","description":"Completes one synthetic task after the caller has explicit reference.write scope.","inputSchema":{"type":"object","properties":{"taskId":{"description":"Stable synthetic task identifier.","type":"string"}},"required":["taskId"]},"annotations":{"destructiveHint":false,"idempotentHint":true}},{"name":"reference_open_app","title":"Reference projects","description":"Opens the synthetic project reference application.","inputSchema":{"type":"object","properties":{}},"outputSchema":{"type":"object","properties":{"projects":{"type":"array","items":{"type":"object","properties":{"id":{"type":"string"},"tenantId":{"type":"string"},"customerId":{"type":"string"},"name":{"type":"string"},"status":{"type":"string"}},"required":["id","tenantId","customerId","name","status"]}}},"required":["projects"]},"annotations":{"title":"Reference projects","readOnlyHint":true},"_meta":{"ui":{"resourceUri":"ui://incursa-reference/index.html","entrypoints":[{"type":"global"},{"type":"thread"}]},"openai/ui":{"entrypoints":[{"type":"global"},{"type":"thread"}]}}},{"name":"reference_collect_details","description":"Collects a synthetic label and copy count through a form or direct tool arguments.","inputSchema":{"type":"object","properties":{"label":{"description":"Optional label of 2 to 12 uppercase letters.","type":["string","null"],"default":null},"copies":{"description":"Optional copy count from 1 to 5.","type":["integer","null"],"default":null}}},"outputSchema":{"type":"object","properties":{"status":{"type":"string"},"message":{"type":"string"},"values":{"type":["object","null"],"properties":{"label":{"type":"string"},"copies":{"type":"integer"}},"required":["label","copies"],"default":null}},"required":["status","message"]},"annotations":{"readOnlyHint":true}},{"name":"reference_search_mentions","description":"Searches visible synthetic projects for composer mentions.","inputSchema":{"type":"object","properties":{"query":{"description":"Search text, which may be empty.","type":"string"}},"required":["query"]},"outputSchema":{"type":"object","properties":{"items":{"type":"array","items":{"type":"object","properties":{"type":{"const":"resource_link"},"uri":{"type":"string","format":"uri"},"name":{"type":"string"}},"required":["type","uri","name"]}}},"required":["items"],"additionalProperties":false},"annotations":{"readOnlyHint":true},"_meta":{"ui":{"visibility":["app"]}}}],"ttlMs":0,"cacheScope":"private","resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"}}},"id":2,"jsonrpc":"2.0"}
```

## `resources/list`

```json
{"result":{"resources":[{"name":"Reference projects","uri":"ui://incursa-reference/index.html","mimeType":"text/html;profile=mcp-app","_meta":{"ui":{"csp":{"resourceDomains":["https://esm.sh"]},"availableDisplayModes":["inline","fullscreen"],"preferredDisplayMode":"inline"}}}],"ttlMs":0,"cacheScope":"private","resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"}}},"id":3,"jsonrpc":"2.0"}
```

## `resources/read` for the UI

```json
{"result":{"contents":[{"uri":"ui://incursa-reference/index.html","mimeType":"text/html;profile=mcp-app","text":"\u003C!doctype html\u003E\n\u003Chtml lang=\u0022en\u0022\u003E\n\u003Chead\u003E\n  \u003Cmeta charset=\u0022utf-8\u0022\u003E\n  \u003Cmeta name=\u0022viewport\u0022 content=\u0022width=device-width, initial-scale=1\u0022\u003E\n  \u003Ctitle\u003EReference projects\u003C/title\u003E\n  \u003Cstyle\u003E\n    body { font-family: system-ui, sans-serif; color-scheme: light dark; margin: 1rem; }\n    li { padding-block: 0.25rem; }\n  \u003C/style\u003E\n\u003C/head\u003E\n\u003Cbody\u003E\n  \u003Cmain\u003E\n    \u003Ch1\u003EReference projects\u003C/h1\u003E\n    \u003Cp id=\u0022status\u0022 role=\u0022status\u0022\u003ELoading synthetic projects\u2026\u003C/p\u003E\n    \u003Cul id=\u0022projects\u0022\u003E\u003C/ul\u003E\n  \u003C/main\u003E\n  \u003Cscript type=\u0022module\u0022\u003E\n    import { App } from \u0022https://esm.sh/@modelcontextprotocol/ext-apps@2.2.0?bundle\u0022;\n    import { OpenAIExtensions } from \u0022https://esm.sh/@openai/mcp-extensions@0.2.1/app?bundle\u0022;\n\n    const app = new App({ name: \u0022reference-projects\u0022, version: \u00220.1.0\u0022 }, {\n      availableDisplayModes: [\u0022inline\u0022, \u0022fullscreen\u0022],\n    }, { autoResize: true, webMcpBridge: false });\n    const extensions = new OpenAIExtensions(app);\n    const status = document.querySelector(\u0022#status\u0022);\n    const list = document.querySelector(\u0022#projects\u0022);\n    let projects;\n\n    function render() {\n      if (!projects) return;\n\n      const url = extensions.deepLink.getCurrent()?.url ?? \u0022/\u0022;\n      const route = \u0022/projects?\u0022;\n      const term = url.startsWith(route) ? new URLSearchParams(url.slice(route.length)).get(\u0022q\u0022)?.toLowerCase() : null;\n      const visible = term ? projects.filter(project =\u003E project.name.toLowerCase().includes(term)) : projects;\n      status.textContent = visible.length ? \u0060${visible.length} synthetic projects\u0060 : \u0022No matching projects.\u0022;\n      list.replaceChildren(...visible.map(project =\u003E {\n        const item = document.createElement(\u0022li\u0022);\n        item.textContent = \u0060${project.name} (${project.status})\u0060;\n        return item;\n      }));\n    }\n\n    app.ontoolresult = result =\u003E {\n      projects = result.structuredContent?.projects ?? [];\n      render();\n    };\n    app.onhostcontextchanged = render;\n    app.connect().then(render).catch(() =\u003E { status.textContent = \u0022Unable to connect to the host.\u0022; });\n  \u003C/script\u003E\n\u003C/body\u003E\n\u003C/html\u003E\n","_meta":{"openai/ui":{"availableDisplayModes":["inline","fullscreen"],"preferredDisplayMode":"inline"}}}],"ttlMs":0,"cacheScope":"private","resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"}}},"id":4,"jsonrpc":"2.0"}
```

## `tools/call` for the entrypoint with empty arguments

```json
{"result":{"content":[{"type":"text","text":"{\u0022projects\u0022:[{\u0022id\u0022:\u0022project_launch\u0022,\u0022tenantId\u0022:\u0022demo\u0022,\u0022customerId\u0022:\u0022customer_alpine\u0022,\u0022name\u0022:\u0022Spring launch\u0022,\u0022status\u0022:\u0022active\u0022},{\u0022id\u0022:\u0022project_refresh\u0022,\u0022tenantId\u0022:\u0022demo\u0022,\u0022customerId\u0022:\u0022customer_harbor\u0022,\u0022name\u0022:\u0022Store refresh\u0022,\u0022status\u0022:\u0022planning\u0022}]}"}],"structuredContent":{"projects":[{"id":"project_launch","tenantId":"demo","customerId":"customer_alpine","name":"Spring launch","status":"active"},{"id":"project_refresh","tenantId":"demo","customerId":"customer_harbor","name":"Store refresh","status":"planning"}]},"resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"}}},"id":5,"jsonrpc":"2.0"}
```

## `tools/call` for mentions with query `STORE`

```json
{"result":{"content":[],"structuredContent":{"items":[{"type":"resource_link","uri":"incursa-reference://project/project_refresh","name":"Store refresh"}]},"resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"}}},"id":6,"jsonrpc":"2.0"}
```

## `resources/read` for the mention result

```json
{"result":{"contents":[{"uri":"incursa-reference://project/project_refresh","mimeType":"application/json","text":"{\u0022id\u0022:\u0022project_refresh\u0022,\u0022tenantId\u0022:\u0022demo\u0022,\u0022customerId\u0022:\u0022customer_harbor\u0022,\u0022name\u0022:\u0022Store refresh\u0022,\u0022status\u0022:\u0022planning\u0022}"}],"ttlMs":0,"cacheScope":"private","resultType":"complete","_meta":{"io.modelcontextprotocol/serverInfo":{"name":"incursa-openai-mcp-reference","version":"0.1.0"}}},"id":7,"jsonrpc":"2.0"}
```
