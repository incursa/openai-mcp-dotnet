using System.Text.Json;
using Incursa.OpenAI.Mcp.Extensions;
using ModelContextProtocol.Protocol;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

/// <summary>Builds the same OpenAI extension metadata that a production tool catalog attaches during registration.</summary>
internal static class ReferenceExtensionMetadata
{
    public static object Create()
    {
        Tool appTool = new()
        {
            Name = "reference_open_app",
            Description = "Opens the synthetic project reference application.",
            InputSchema = JsonSerializer.SerializeToElement(new
            {
                type = "object",
                additionalProperties = false,
                properties = new { },
            }),
        };
        appTool.WithOpenAiEntrypoints(
            "ui://incursa-reference/index.html",
            new OpenAiGlobalEntryPoint(),
            new OpenAiThreadEntryPoint(),
            new OpenAiFileEntryPoint(".json", ".csv"));

        Tool mentionTool = new()
        {
            Name = "reference_search_mentions",
            Description = "Searches synthetic projects for composer mentions.",
            InputSchema = JsonSerializer.SerializeToElement(new
            {
                type = "object",
                additionalProperties = false,
                properties = new { query = new { type = "string" } },
            }),
        };
        mentionTool.AsOpenAiMentionSearch();

        OpenAiServerCapabilities extensions = new OpenAiServerCapabilities()
            .AddSettings("reference_read_settings", "reference_update_settings")
            .AddMentions(mentionTool.Name)
            .AddFormElicitation()
            .AddModelContext()
            .AddMessageSending();

        return new
        {
            tool = appTool,
            mentionTool,
            resourceMetadata = OpenAiUiMetadata.ForResource(
                [OpenAiDisplayMode.Inline, OpenAiDisplayMode.Fullscreen],
                OpenAiDisplayMode.Inline),
            capabilities = extensions.ToCapabilities(),
            fallback = "Hosts without OpenAI extensions may still call the standard MCP tools.",
        };
    }
}
