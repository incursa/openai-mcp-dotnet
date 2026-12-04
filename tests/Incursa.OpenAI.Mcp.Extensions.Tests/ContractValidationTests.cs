using System.Text.Json;
using System.Text.Json.Nodes;
using Shouldly;

namespace Incursa.OpenAI.Mcp.Extensions.Tests;

public sealed class ContractValidationTests
{
    [Fact]
    public void SettingsRequireEffectiveValuesForEveryProperty()
    {
        var schema = OpenAiSettingsSchema.CreateObject(
            new Dictionary<string, JsonObject>
            {
                ["units"] = OpenAiSettingsSchema.String("Units", values: ["mm", "in"]),
                ["showGrid"] = OpenAiSettingsSchema.Boolean("Show grid"),
            });
        var result = new OpenAiSettingsReadResult(schema, new JsonObject { ["units"] = "in" });

        Should.Throw<InvalidOperationException>(result.Validate).Message.ShouldContain("showGrid");
        result.Values["showGrid"] = false;
        Should.NotThrow(result.Validate);
    }

    [Fact]
    public void SettingsUpdatesRejectNestedValues()
    {
        var update = new OpenAiSettingsUpdateArguments(
            new Dictionary<string, JsonNode?> { ["nested"] = new JsonObject() });

        Should.Throw<InvalidOperationException>(update.Validate);
    }

    [Fact]
    public void ResourceWritesSerializeExactlyOneRepresentation()
    {
        var text = OpenAiResourceWriteParams.FromText("host-resource://file", "hello", "v1");
        var json = JsonSerializer.SerializeToNode(text, OpenAiMcpJson.Default)!.AsObject();

        json["text"]!.GetValue<string>().ShouldBe("hello");
        json["blob"].ShouldBeNull();
        json["ifMatch"]!.GetValue<string>().ShouldBe("v1");
    }

    [Fact]
    public void BlobWritesValidateAndEncodeBase64()
    {
        var write = OpenAiResourceWriteParams.FromBytes("host-resource://file", [1, 2, 3]);
        var json = JsonSerializer.SerializeToNode(write, OpenAiMcpJson.Default)!.AsObject();

        json["blob"]!.GetValue<string>().ShouldBe("AQID");
        json["text"].ShouldBeNull();
    }

    [Fact]
    public void DeepLinksEncodeOpaqueIdentifiersAndRelativePath()
    {
        var uri = OpenAiDeepLinks.CreateDesktopUri("plugin id", "local store", "projects.open", "/projects?id=7");

        uri.AbsoluteUri.ShouldBe("codex://plugins/plugin%20id@local%20store/app/projects.open?path=%2Fprojects%3Fid%3D7");
        Should.Throw<ArgumentException>(() => OpenAiDeepLinks.CreateDesktopUri("p", null, "t", "/path#fragment"));
    }

    [Fact]
    public void HostPathIsAcceptedOnlyFromExplicitMetadataAndOnlyWhenAbsolute()
    {
        var metadata = new JsonObject
        {
            [OpenAiMcpConstants.ResourceMetadata] = new JsonObject { ["path"] = @"C:\data\example.txt" },
        };

        OpenAiFileContext.TryGetOpenedFilePath(metadata, out var path).ShouldBeTrue();
        path.ShouldBe(@"C:\data\example.txt");
        OpenAiFileContext.TryGetOpenedFilePath(
            new JsonObject { [OpenAiMcpConstants.ResourceMetadata] = new JsonObject { ["path"] = "/srv/data/example.txt" } },
            out var unixPath).ShouldBeTrue();
        unixPath.ShouldBe("/srv/data/example.txt");
        OpenAiFileContext.TryGetOpenedFilePath(
            new JsonObject { [OpenAiMcpConstants.ResourceMetadata] = new JsonObject { ["path"] = @"\\server\share\example.txt" } },
            out var uncPath).ShouldBeTrue();
        uncPath.ShouldBe(@"\\server\share\example.txt");
        OpenAiFileContext.TryGetOpenedFilePath(
            new JsonObject { [OpenAiMcpConstants.ResourceMetadata] = new JsonObject { ["path"] = "relative.txt" } },
            out _).ShouldBeFalse();
        OpenAiFileContext.TryGetOpenedFilePath(
            new JsonObject { [OpenAiMcpConstants.ResourceMetadata] = new JsonObject { ["path"] = @"C:relative.txt" } },
            out _).ShouldBeFalse();
    }
}
