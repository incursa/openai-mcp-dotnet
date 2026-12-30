// Copyright (c) Incursa
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//     http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

using System.Text.Json;
using System.Text.Json.Nodes;
using Incursa.OpenAI.Mcp.Extensions;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

internal static class ReferenceMcpRegistration
{
    private const string UiUri = "ui://incursa-reference/index.html";
    private const string HtmlMimeType = "text/html;profile=mcp-app";
    private const string ProjectMimeType = "application/json";

    public static IMcpServerBuilder WithReferenceApp(this IMcpServerBuilder builder)
    {
        var app = McpServerTool.Create(OpenAppAsync, new McpServerToolCreateOptions
        {
            Name = "reference_open_app",
            Title = "Reference projects",
            Description = "Opens the synthetic project reference application.",
            ReadOnly = true,
            UseStructuredContent = true,
        });
        var ui = McpServerResource.Create(ReadApp, new McpServerResourceCreateOptions
        {
            UriTemplate = UiUri,
            Name = "Reference projects",
            MimeType = HtmlMimeType,
            Meta = JsonNode.Parse("""
                {"ui":{"csp":{"resourceDomains":["https://esm.sh"]}}}
                """)!.AsObject(),
        });
        var project = McpServerResource.Create(ReadProjectAsync, new McpServerResourceCreateOptions
        {
            UriTemplate = ReferenceStore.ProjectResourceTemplate,
            Name = "Reference project",
            MimeType = ProjectMimeType,
        });

#if !RELEASED_MCP_PACKAGES
        // The 1.0.0 packages predate the portable MCP Apps metadata helpers.
        app.ProtocolTool.WithMcpAppEntrypoints(UiUri, McpAppEntrypoint.Global, McpAppEntrypoint.Thread);
        ui.ProtocolResource!.WithMcpAppDisplayModes([McpAppDisplayMode.Inline, McpAppDisplayMode.Fullscreen], McpAppDisplayMode.Inline);
#endif

        return builder.WithOpenAiEntrypoints(app, ui, new OpenAiGlobalEntryPoint(), new OpenAiThreadEntryPoint())
            .WithResources([project])
            .WithTools<ReferenceFormTool>()
            .WithOpenAiMentionSearch(
                "reference_search_mentions", "Searches visible synthetic projects for composer mentions.", SearchMentionsAsync);
    }

    private static async Task<ProjectsView> OpenAppAsync(RequestContext<CallToolRequestParams> context, CancellationToken cancellationToken)
    {
        var snapshot = await context.Services!.GetRequiredService<ReferenceStore>()
            .GetSnapshotAsync(context.User!, cancellationToken);
        return new ProjectsView(snapshot.Projects);
    }

    private static ResourceContents ReadApp()
    {
        using var stream = typeof(ReferenceMcpRegistration).Assembly.GetManifestResourceStream(
            "Incursa.OpenAI.Mcp.ReferenceApp.McpApp.html")!;
        using var reader = new StreamReader(stream);

        return new TextResourceContents { Uri = UiUri, MimeType = HtmlMimeType, Text = reader.ReadToEnd() }
            .WithOpenAiDisplayModes([OpenAiDisplayMode.Inline, OpenAiDisplayMode.Fullscreen], OpenAiDisplayMode.Inline);
    }

    private static async Task<OpenAiMentionSearchResult> SearchMentionsAsync(
        OpenAiMentionSearchParams input,
        RequestContext<CallToolRequestParams> context,
        CancellationToken cancellationToken)
    {
        var matches = await context.Services!.GetRequiredService<ReferenceStore>()
            .SearchAsync(input.Query, context.User!, cancellationToken);
        return new OpenAiMentionSearchResult(matches.Select(match => new ResourceLinkBlock
        {
            Uri = match.DeepLink,
            Name = match.Label,
        }).ToArray());
    }

    private static async Task<ResourceContents> ReadProjectAsync(
        string projectId,
        RequestContext<ReadResourceRequestParams> context,
        CancellationToken cancellationToken)
    {
        var snapshot = await context.Services!.GetRequiredService<ReferenceStore>()
            .GetSnapshotAsync(context.User!, cancellationToken);
        var project = snapshot.Projects.SingleOrDefault(item => item.Id == projectId)
            ?? throw new McpProtocolException("Project was not found for the current tenant.", McpErrorCode.InvalidParams);

        return new TextResourceContents
        {
            Uri = context.Params.Uri,
            MimeType = ProjectMimeType,
            Text = JsonSerializer.Serialize(project, OpenAiMcpJson.Default),
        };
    }

    private sealed record ProjectsView(IReadOnlyList<ProjectRecord> Projects);
}
