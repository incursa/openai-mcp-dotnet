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
using System.Text.Json.Serialization;
using ModelContextProtocol.Protocol;

namespace Incursa.OpenAI.Mcp.Extensions;

public sealed record OpenAiMentionSearchParams(
    [property: JsonPropertyName("query")] string Query);

/// <summary>Structured mention results containing only MCP resource links.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record OpenAiMentionSearchResult(
    [property: JsonRequired, JsonPropertyName("items"), JsonConverter(typeof(MentionLinksConverter))]
    IReadOnlyList<ResourceLinkBlock> Items);

/// <summary>Reads through the SDK content discriminator so a different block cannot be silently reinterpreted as a link.</summary>
internal sealed class MentionLinksConverter : JsonConverter<IReadOnlyList<ResourceLinkBlock>>
{
    public override bool HandleNull => true;

    public override IReadOnlyList<ResourceLinkBlock> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var blocks = JsonSerializer.Deserialize<ContentBlock[]>(ref reader, options);
        if (blocks is null || blocks.Any(static item => item is not ResourceLinkBlock))
        {
            throw new JsonException("Mention items must be MCP resource links.");
        }

        return blocks.Cast<ResourceLinkBlock>().ToArray();
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyList<ResourceLinkBlock> value, JsonSerializerOptions options)
    {
        if (value is null || value.Any(static link => link is null))
        {
            throw new JsonException("Mention items must be MCP resource links.");
        }

        JsonSerializer.Serialize<IReadOnlyList<ContentBlock>>(writer, value, options);
    }
}
