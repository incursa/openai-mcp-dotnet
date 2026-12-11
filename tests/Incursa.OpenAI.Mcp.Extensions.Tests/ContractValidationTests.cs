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
    public void SettingsSchemasOmitUnspecifiedConstraints()
    {
        var properties = new JsonObject
        {
            ["color"] = OpenAiSettingsSchema.String("Color"),
            ["scale"] = OpenAiSettingsSchema.Number("Scale"),
            ["count"] = OpenAiSettingsSchema.Number("Count", integer: true),
            ["grid"] = OpenAiSettingsSchema.Boolean("Grid"),
        };

        var actual = JsonSerializer.SerializeToNode(properties, OpenAiMcpJson.Default);
        var expected = JsonNode.Parse("""
            {
              "color": { "type": "string", "title": "Color" },
              "scale": { "type": "number", "title": "Scale" },
              "count": { "type": "integer", "title": "Count" },
              "grid": { "type": "boolean", "title": "Grid" }
            }
            """);
        JsonNode.DeepEquals(actual, expected).ShouldBeTrue($"Received {actual}.");
    }

    [Fact]
    public void SettingsSchemasPreserveSuppliedConstraints()
    {
        var properties = new JsonObject
        {
            ["color"] = OpenAiSettingsSchema.String(
                "Color", "Fill color", ["red", "blue"], minLength: 0, maxLength: 4, pattern: "^[a-z]+$"),
            ["scale"] = OpenAiSettingsSchema.Number("Scale", minimum: 0, maximum: 2.5m, multipleOf: 0.25m),
        };

        var actual = JsonSerializer.SerializeToNode(properties, OpenAiMcpJson.Default);
        var expected = JsonNode.Parse("""
            {
              "color": {
                "type": "string", "title": "Color", "description": "Fill color",
                "enum": ["red", "blue"], "minLength": 0, "maxLength": 4, "pattern": "^[a-z]+$"
              },
              "scale": {
                "type": "number", "title": "Scale", "minimum": 0, "maximum": 2.5, "multipleOf": 0.25
              }
            }
            """);
        JsonNode.DeepEquals(actual, expected).ShouldBeTrue($"Received {actual}.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SettingsSchemasRejectInvertedNumericBounds(bool integer)
    {
        var exception = Should.Throw<ArgumentOutOfRangeException>(() =>
            OpenAiSettingsSchema.Number("Limit", integer, minimum: 2, maximum: 1));

        exception.ParamName.ShouldBe("property");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SettingsSchemasPreserveEqualNumericBounds(bool integer)
    {
        var property = OpenAiSettingsSchema.Number("Limit", integer, minimum: 2, maximum: 2);

        property["minimum"]!.GetValue<decimal>().ShouldBe(2m);
        property["maximum"]!.GetValue<decimal>().ShouldBe(2m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SettingsSchemasAllowEitherNumericBoundToBeOmitted(bool integer)
    {
        var lowerBounded = OpenAiSettingsSchema.Number("Limit", integer, minimum: 1);
        var upperBounded = OpenAiSettingsSchema.Number("Limit", integer, maximum: -1);

        lowerBounded["minimum"]!.GetValue<decimal>().ShouldBe(1m);
        lowerBounded.ContainsKey("maximum").ShouldBeFalse();
        upperBounded.ContainsKey("minimum").ShouldBeFalse();
        upperBounded["maximum"]!.GetValue<decimal>().ShouldBe(-1m);
    }

    [Fact]
    public void SettingsSchemasValidateManuallyConstructedIntegerBounds()
    {
        var property = new JsonObject { ["type"] = "integer", ["title"] = "Count", ["minimum"] = 1, ["maximum"] = 2 };
        var properties = new Dictionary<string, JsonObject> { ["count"] = property };

        Should.NotThrow(() => OpenAiSettingsSchema.CreateObject(properties));
        property["minimum"] = 3;
        Should.Throw<ArgumentOutOfRangeException>(() => OpenAiSettingsSchema.CreateObject(properties));
    }

    [Fact]
    public void SettingsUpdatesAcceptConstructedAndParsedScalars()
    {
        var update = new OpenAiSettingsUpdateArguments(
            new Dictionary<string, JsonNode?>
            {
                ["color"] = "red",
                ["grid"] = true,
                ["count"] = 3,
                ["offset"] = -4L,
                ["limit"] = ulong.MaxValue,
                ["size"] = JsonValue.Create(Int128.MaxValue),
                ["ratio"] = JsonValue.Create((Half)0.75),
                ["opacity"] = 0.5f,
                ["scale"] = 1.25d,
                ["step"] = 0.25m,
                ["large"] = 1e100,
            });
        var json = JsonSerializer.Serialize(update, OpenAiMcpJson.Default);
        var parsed = JsonSerializer.Deserialize<OpenAiSettingsUpdateArguments>(json, OpenAiMcpJson.Default)!;

        Should.NotThrow(update.Validate);
        Should.NotThrow(parsed.Validate);
    }

    [Fact]
    public void SettingsUpdatesRejectNullNestedAndNonFiniteValues()
    {
        JsonNode?[] invalidValues =
        [
            null, new JsonObject(), new JsonArray(),
            JsonValue.Create(Half.NaN),
            double.NaN, double.PositiveInfinity, double.NegativeInfinity,
            float.NaN, float.PositiveInfinity, float.NegativeInfinity,
            JsonNode.Parse("1e999"),
        ];

        foreach (var value in invalidValues)
        {
            var update = new OpenAiSettingsUpdateArguments(new Dictionary<string, JsonNode?> { ["value"] = value });
            Should.Throw<InvalidOperationException>(update.Validate);
        }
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
