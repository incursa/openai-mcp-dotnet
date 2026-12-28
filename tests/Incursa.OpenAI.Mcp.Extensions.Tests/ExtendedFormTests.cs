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
using ModelContextProtocol.Protocol;
using Shouldly;

namespace Incursa.OpenAI.Mcp.Extensions.Tests;

public sealed class ExtendedFormTests
{
    [Fact]
    public void BothProtocolsCarryTheSameExtendedSchema()
    {
        var fixture = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "extended-form.json")))!;
        var options = fixture["properties"]!["part"]!["x-openai-input"]!["options"]!.Deserialize<Resource[]>(OpenAiMcpJson.Default)!;
        var part = new JsonObject { ["type"] = "string", ["title"] = "Reference file", ["default"] = "cad://parts/hex-bolt" }
            .WithResourceInput(options, new OpenAiUserResourceOptions(OpenAiResourceKind.File, [".stl", ".step"]));
        var mode = new JsonObject { ["type"] = "string" }.WithOptions(
            new OpenAiFormOption("open", "Open", new Uri("https://example.com/open.png")) { Description = "View part" });
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["part"] = part, ["note"] = new JsonObject { ["type"] = "string" }, ["mode"] = mode },
            ["required"] = new JsonArray("mode"),
        }.WithGroups(["part"], ["note"]).WithAcceptOptionsProperty("mode");

        var modern = OpenAiElicitation.CreateModernRequest("Choose", schema)["params"]!;
        var legacy = OpenAiElicitation.CreateLegacyRequest("Choose", schema)["params"]!;
        JsonNode.DeepEquals(modern["_meta"]!["openai/elicitation"]!["requestedSchema"], fixture).ShouldBeTrue();
        JsonNode.DeepEquals(legacy["requestedSchema"], fixture).ShouldBeTrue();
        modern["requestedSchema"]!["properties"]!.AsObject().Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("""{"x-openai-groups":[]}""")]
    [InlineData("""{"x-openai-groups":[{"properties":[]}]}""")]
    [InlineData("""{"x-openai-groups":[{"properties":["note"]},{"properties":["note"]}]}""")]
    [InlineData("""{"x-openai-groups":[{"properties":["unknown"]}]}""")]
    [InlineData("""{"x-openai-groups":[{"properties":["mode"]}],"x-openai-accept-options-property":"mode"}""")]
    [InlineData("""{"required":["absent"]}""")]
    [InlineData("""{"x-openai-accept-options-property":null}""")]
    [InlineData("""{"x-openai-accept-options-property":"absent"}""")]
    [InlineData("""{"x-openai-accept-options-property":"note"}""")]
    public void RawSchemasCannotBypassFieldReferenceChecks(string extra)
    {
        var schema = JsonNode.Parse("""{"type":"object","properties":{"note":{"type":"string"},"mode":{"type":"string","enum":["yes"]}}}""")!.AsObject();
        foreach (var pair in JsonNode.Parse(extra)!.AsObject())
        {
            schema[pair.Key] = pair.Value?.DeepClone();
        }

        Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateModernRequest("Choose", schema));
        Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateLegacyRequest("Choose", schema));
    }

    [Theory]
    [InlineData("""{"type":"string","enum":[]}""")]
    [InlineData("""{"type":"string","enum":["a","a"]}""")]
    [InlineData("""{"type":"string","oneOf":[{"const":"a","title":"A"},{"const":"a","title":"B"}]}""")]
    [InlineData("""{"type":"array","items":{"enum":["a"]}}""")]
    public void ActionsRequireUniqueSingleSelectValues(string field)
    {
        var schema = Form(JsonNode.Parse(field)!.AsObject());
        schema["x-openai-accept-options-property"] = "pick";
        Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateModernRequest("Choose", schema));
    }

    [Theory]
    [InlineData("""{"type":"string","format":"uri","x-openai-input":{"type":"file","options":[]}}""")]
    [InlineData("""{"type":"array","items":{"type":"string","format":"uri","x-openai-input":{"type":"file","options":[]}}}""")]
    [InlineData("""{"type":"string","format":"uri","x-openai-input":{"type":"resource","options":[],"userOptions":{"accept":[".pdf",".PDF"]}}}""")]
    [InlineData("""{"type":"string","format":"uri","x-openai-input":{"type":"resource","options":[],"userOptions":{"kind":"folder"}}}""")]
    [InlineData("""{"type":"string","x-openai-input":{"type":"resource","options":[]}}""")]
    [InlineData("""{"type":"string","format":"uri","x-openai-input":{"type":"resource","options":[],"selection":"explicit"}}""")]
    [InlineData("""{"type":"string","format":"uri","default":"file:///a","x-openai-input":{"type":"resource","options":[],"userOptions":{}}}""")]
    [InlineData("""{"type":"array","items":{"type":"string","format":"uri"},"default":[],"x-openai-input":{"type":"resource","options":[],"selection":"implicit"}}""")]
    [InlineData("""{"type":"string","oneOf":[{"const":"a","title":"A","x-openai-preview":{}}]}""")]
    [InlineData("""{"type":"array","items":{"anyOf":[{"const":"a","title":"A","x-openai-thumbnail":{"src":"http://example.com/a"}}]}}""")]
    [InlineData("""{"type":"string","x-openai-suggestions":[{"const":"a","title":"A","x-openai-thumbnail":{"src":"data:text/plain;base64,YQ=="}}]}""")]
    public void RejectsInvalidPickersAndOptionMetadata(string field)
    {
        var schema = Form(JsonNode.Parse(field)!.AsObject());
        Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateModernRequest("Choose", schema));
    }

    [Fact]
    public void ExplicitAndImplicitPickersValidateUriAnswers()
    {
        var field = new JsonObject { ["type"] = "array" }.WithResourceInput(
            [new Resource { Name = "A", Uri = "cad://parts/a" }], selection: OpenAiResourceSelection.Explicit);
        field["default"] = new JsonArray("cad://parts/a");
        var schema = Form(field);
        OpenAiElicitation.ValidateSelections(schema, Answer("""["cad://parts/a"]"""));
        Should.Throw<ArgumentException>(() => OpenAiElicitation.ValidateSelections(schema, Answer("""["file:///tmp/b"]""")));
        field.Remove("default");
        field["x-openai-input"]!["selection"] = "implicit";
        OpenAiElicitation.ValidateSelections(schema, Answer("""["file:///tmp/b"]"""));
        Should.Throw<ArgumentException>(() => OpenAiElicitation.ValidateSelections(schema, Answer("""["relative"]""")));
        var directory = new JsonObject { ["type"] = "string" }.WithResourceInput([], new OpenAiUserResourceOptions(OpenAiResourceKind.Directory));
        directory["x-openai-input"]!["userOptions"]!["kind"]!.GetValue<string>().ShouldBe("directory");
    }

    [Fact]
    public void OptionalAndRequiredActionsDoNotInventAnswers()
    {
        var form = Form(JsonNode.Parse("""{"type":"string","enum":["once","always"]}""")!.AsObject()).WithAcceptOptionsProperty("pick");
        OpenAiElicitation.ValidateSelections(form, new Dictionary<string, JsonElement>());
        form["required"] = new JsonArray("pick");
        Should.Throw<ArgumentException>(() => OpenAiElicitation.ValidateSelections(form, new Dictionary<string, JsonElement>()));
        Should.Throw<ArgumentException>(() => OpenAiElicitation.ValidateSelections(form, Answer("\"unknown\"")));
        OpenAiElicitation.ValidateSelections(form, Answer("\"once\""));
    }

    [Fact]
    public void ThumbnailRequiresHttpsOrBase64Image()
    {
        var field = new JsonObject { ["type"] = "string" };
        field.WithSuggestions(new OpenAiFormOption("a", "A", new Uri("data:image/png;base64,YQ==")));
        OpenAiElicitation.CreateLegacyRequest("Choose", Form(field));
        Should.Throw<ArgumentException>(() => field.WithOptions(new OpenAiFormOption("a", "A", new Uri("http://example.com/a"))));
        Should.Throw<ArgumentException>(() => field.WithOptions(new OpenAiFormOption("a", "A", new Uri("data:image/png;base64,?"))));
    }

    [Fact]
    public void MultiSelectUsesTitledItemOptionsAndPreservesArrayBounds()
    {
        var field = new JsonObject { ["type"] = "array", ["minItems"] = 1 }
            .WithOptions(new OpenAiFormOption("a", "A", new Uri("https://example.com/a.png")) { Description = "Details" });
        var expected = JsonNode.Parse("""
            {
              "type":"array","minItems":1,
              "items":{"anyOf":[{"const":"a","title":"A","description":"Details","x-openai-thumbnail":{"src":"https://example.com/a.png"}}]}
            }
            """);
        JsonNode.DeepEquals(field, expected).ShouldBeTrue();
        OpenAiElicitation.CreateModernRequest("Select", Form(field));
    }

    [Theory]
    [InlineData("explicit")]
    [InlineData("implicit")]
    public void ResourcePickersEnforceBoundsUniquenessAndItemRules(string selection)
    {
        var field = JsonNode.Parse("""
            {
              "type":"array","minItems":1,"maxItems":2,"uniqueItems":true,
              "items":{"type":"string","format":"uri","pattern":"^reports:","minLength":12,"maxLength":18},
              "x-openai-input":{"type":"resource","options":[
                {"uri":"reports://annual","name":"Annual"},{"uri":"reports://annual","name":"Again"},
                {"uri":"reports://may","name":"May"},{"uri":"reports://june","name":"June"},
                {"uri":"reports://a","name":"A"},{"uri":"reports://september","name":"September"},
                {"uri":"other://annual","name":"Other"}]}
            }
            """)!.AsObject();
        field["x-openai-input"]!["selection"] = selection;
        var schema = Form(field);
        OpenAiElicitation.ValidateSelections(schema, Answer("""["reports://annual","reports://may"]"""));
        foreach (var invalid in new[]
        {
            "[]",
            """["reports://annual","reports://annual"]""",
            """["reports://may","reports://june","reports://annual"]""",
            """["other://annual"]""",
            """["reports://a"]""",
            """["reports://september"]""",
            """[1]""",
        })
        {
            Should.Throw<ArgumentException>(() => OpenAiElicitation.ValidateSelections(schema, Answer(invalid)));
            field["default"] = JsonNode.Parse(invalid);
            Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateModernRequest("Choose", schema));
            Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateLegacyRequest("Choose", schema));
            field.Remove("default");
        }

        field["uniqueItems"] = false;
        OpenAiElicitation.ValidateSelections(schema, Answer("""["reports://annual","reports://annual"]"""));
        if (selection == "explicit")
        {
            field["default"] = new JsonArray("reports://annual", "reports://annual");
            OpenAiElicitation.CreateLegacyRequest("Choose", schema);
        }
    }

    [Theory]
    [InlineData("""{"type":"object"}""")]
    [InlineData("""{"type":"string","minLength":3,"maxLength":2}""")]
    [InlineData("""{"type":"string","pattern":42}""")]
    [InlineData("""{"type":"string","pattern":"["}""")]
    [InlineData("""{"type":"string","enum":["a"],"default":"b"}""")]
    [InlineData("""{"type":"string","enum":["a"],"enumNames":[]}""")]
    [InlineData("""{"type":"string","oneOf":[{"const":"a","title":"A"}],"default":"b"}""")]
    [InlineData("""{"type":"string","oneOf":[],"enum":["a"]}""")]
    [InlineData("""{"type":"integer","minimum":3,"maximum":2}""")]
    [InlineData("""{"type":"integer","default":2.1}""")]
    [InlineData("""{"type":"number","minimum":"1"}""")]
    [InlineData("""{"type":"boolean","default":null}""")]
    [InlineData("""{"type":"boolean","minLength":1}""")]
    [InlineData("""{"type":"array"}""")]
    [InlineData("""{"type":"array","items":{"type":"integer"}}""")]
    [InlineData("""{"type":"array","items":{"type":"string","pattern":false}}""")]
    [InlineData("""{"type":"array","items":{"type":"string","minLength":2,"default":"x"}}""")]
    [InlineData("""{"type":"array","items":{"type":"string"},"minItems":2,"maxItems":1}""")]
    [InlineData("""{"type":"array","items":{"type":"string"},"uniqueItems":"true"}""")]
    [InlineData("""{"type":"array","items":{"enum":["a"]},"default":["b"]}""")]
    public void BothRequestsRejectInvalidFieldDefinitions(string definition)
    {
        var schema = Form(JsonNode.Parse(definition)!.AsObject());
        Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateModernRequest("Choose", schema));
        Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateLegacyRequest("Choose", schema));
    }

    [Theory]
    [InlineData("""{"type":"string","enum":["yes"]}""", "\"yes\"", "\"no\"")]
    [InlineData("""{"type":"string","oneOf":[{"const":"a","title":"A"}]}""", "\"a\"", "\"A\"")]
    [InlineData("""{"type":"string","pattern":"^[a-z]+$"}""", "\"a\"", "\"A\"")]
    [InlineData("""{"type":"string","minLength":1,"maxLength":1}""", "\"🌟\"", "\"ab\"")]
    [InlineData("""{"type":"string","minLength":2}""", "\"ab\"", "\"a\"")]
    [InlineData("""{"type":"string","format":"date"}""", "\"2024-02-29\"", "\"2025-02-29\"")]
    [InlineData("""{"type":"number","minimum":0}""", "0", "-0.1")]
    [InlineData("""{"type":"integer","maximum":3}""", "3", "4")]
    [InlineData("""{"type":"integer"}""", "3", "2.5")]
    [InlineData("""{"type":"number"}""", "2.5", "\"2.5\"")]
    [InlineData("""{"type":"boolean","default":true}""", "false", "1")]
    [InlineData("""{"type":"array","items":{"type":"string","minLength":1}}""", """["yes"]""", """[""]""")]
    [InlineData("""{"type":"array","items":{"enum":["a"]}}""", """["a"]""", """["a","a"]""")]
    [InlineData("""{"type":"array","items":{"anyOf":[{"const":"a","title":"A"}]}}""", """["a"]""", """["b"]""")]
    public void OrdinaryFieldsValidateUnchangedAnswers(string definition, string valid, string invalid)
    {
        var schema = Form(JsonNode.Parse(definition)!.AsObject());
        schema["required"] = new JsonArray("pick");
        Should.Throw<ArgumentException>(() => OpenAiElicitation.ValidateSelections(schema, new Dictionary<string, JsonElement>()));
        Should.Throw<ArgumentException>(() => OpenAiElicitation.ValidateSelections(schema, Answer(invalid)));
        var submitted = Answer(valid);
        OpenAiElicitation.ValidateSelections(schema, submitted);
        submitted["pick"].GetRawText().ShouldBe(valid);
    }

    [Fact]
    public void OptionalActionDistinguishesAnEmptyValueFromOmission()
    {
        var field = new JsonObject { ["type"] = "string" }.WithOptions(new OpenAiFormOption(string.Empty, "Default"));
        var schema = Form(field).WithAcceptOptionsProperty("pick");
        var answers = new Dictionary<string, JsonElement>();
        OpenAiElicitation.ValidateSelections(schema, answers);
        answers.ShouldBeEmpty();
        answers = Answer("\"\"");
        OpenAiElicitation.ValidateSelections(schema, answers);
        answers["pick"].GetString().ShouldBe(string.Empty);
        Should.Throw<ArgumentException>(() => field.WithOptions(new OpenAiFormOption("a", " ")));
    }

    [Theory]
    [InlineData("application/pdf;v=1")]
    [InlineData("application/p(df)")]
    [InlineData("application/p:df")]
    [InlineData("image/π")]
    [InlineData("text/plain ")]
    [InlineData(".jpg,.png")]
    public void AcceptRequiresSingleExtensionsOrMimeTokens(string invalid)
    {
        var field = new JsonObject { ["type"] = "string" };
        field.WithResourceInput([], new OpenAiUserResourceOptions(Accept: [".pdf", "image/*", "image/svg+xml"]));
        Should.Throw<ArgumentException>(() => field.WithResourceInput([], new OpenAiUserResourceOptions(Accept: [invalid])));
    }

    [Fact]
    public void ResourcePreviewTargetsRoundTripThroughSdkMetadata()
    {
        var tool = new OpenAiPreviewTarget("open", new JsonObject { ["page"] = 1 });
        var link = new OpenAiPreviewTarget(new ResourceLinkBlock { Name = "A", Uri = "reports://annual" });
        var resource = new Resource { Name = "A", Uri = "reports://annual" }.WithOpenAiPreview(tool);
        var target = resource.Meta!["openai/preview"]!["target"]!;
        target["type"]!.GetValue<string>().ShouldBe("mcp_app_tool");
        target.Deserialize<OpenAiPreviewTarget>(OpenAiMcpJson.Default)!.Arguments!["page"]!.GetValue<int>().ShouldBe(1);
        resource.WithOpenAiPreview(link);
        target = resource.Meta["openai/preview"]!["target"]!;
        target.Deserialize<OpenAiPreviewTarget>(OpenAiMcpJson.Default)!.Link!.Uri.ShouldBe("reports://annual");
        new JsonObject { ["type"] = "string" }.WithResourceInput([resource]);
    }

    [Theory]
    [InlineData("""{"type":"mcp_app_tool","name":" "}""")]
    [InlineData("""{"type":"mcp_app_tool","name":"open","arguments":[]}""")]
    [InlineData("""{"type":"mcp_app_tool","name":"open","extra":true}""")]
    [InlineData("""{"type":"resource_link","name":"A"}""")]
    [InlineData("""{"type":"resource_link","name":"A","uri":"relative"}""")]
    [InlineData("""{"type":"unknown"}""")]
    public void RawResourcesRejectInvalidPreviewTargets(string target)
    {
        var field = new JsonObject { ["type"] = "string" }.WithResourceInput([new Resource { Name = "A", Uri = "reports://annual" }]);
        field["x-openai-input"]!["options"]![0]!["_meta"] = new JsonObject
        {
            ["openai/preview"] = new JsonObject { ["target"] = JsonNode.Parse(target) },
        };
        Should.Throw<ArgumentException>(() => OpenAiElicitation.CreateLegacyRequest("Choose", Form(field)));
    }

    private static JsonObject Form(JsonObject field) => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject { ["pick"] = field },
    };

    private static Dictionary<string, JsonElement> Answer(string json) => new() { ["pick"] = JsonSerializer.Deserialize<JsonElement>(json) };
}
