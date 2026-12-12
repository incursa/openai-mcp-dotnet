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
using Shouldly;

namespace Incursa.OpenAI.Mcp.Extensions.Tests;

public sealed class ResourceWriteTests
{
    [Fact]
    public void Write_contracts_round_trip()
    {
        Check(OpenAiResourceWriteParams.FromText("file:///a", "abc", "v1"));
        Check(OpenAiResourceWriteParams.FromBytes("file:///a", [1, 2, 3]));
        Check(OpenAiResourceWriteResult.Saved("v2"));
        Check(OpenAiResourceWriteResult.Conflict("v3"));
        Check(OpenAiResourceWriteResult.TooLarge(100));
    }

    [Theory]
    [InlineData("""{"uri":"x"}""")]
    [InlineData("""{"uri":"x","text":"","blob":""}""")]
    [InlineData("""{"uri":"x","text":"","ifMatch":" "}""")]
    public void Invalid_requests_fail(string json) =>
        Should.Throw<ArgumentException>(() => JsonSerializer.Deserialize<OpenAiResourceWriteParams>(json, OpenAiMcpJson.Default));

    [Fact]
    public void Malformed_blob_fails() =>
        Should.Throw<FormatException>(() => JsonSerializer.Deserialize<OpenAiResourceWriteParams>("""{"uri":"x","blob":"?"}""", OpenAiMcpJson.Default));

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"outcome":"unknown"}""")]
    [InlineData("""{"outcome":"saved"}""")]
    [InlineData("""{"outcome":"saved","etag":"v","maxBytes":1}""")]
    [InlineData("""{"outcome":"conflict","etag":" "}""")]
    [InlineData("""{"outcome":"too-large","maxBytes":0}""")]
    [InlineData("""{"outcome":"too-large","maxBytes":"1"}""")]
    [InlineData("""{"outcome":"too-large","maxBytes":1,"etag":"v"}""")]
    public void Invalid_outcomes_fail(string json) =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<OpenAiResourceWriteResult>(json, OpenAiMcpJson.Default));

    private static void Check<T>(T value)
    {
        var json = JsonSerializer.Serialize(value, OpenAiMcpJson.Default);
        JsonSerializer.Deserialize<T>(json, OpenAiMcpJson.Default).ShouldBe(value);
    }
}
