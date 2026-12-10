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

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class EventProtocolTests
{
    [Theory]
    [InlineData(EventCompatibilityProfile.Sep3415Beta, -32027)]
    [InlineData(EventCompatibilityProfile.OpenAiWebhook, -32015)]
    public void Callback_error_is_profile_specific(EventCompatibilityProfile profile, int expected) =>
        EventProtocolConstants.CallbackEndpointError(profile).ShouldBe(expected);

    [Fact]
    public void Advertised_capability_is_webhook_only()
    {
        var json = JsonSerializer.Serialize(new EventCapability(new WebhookEventCapability()));

        json.ShouldContain("\"webhook\"");
        json.ShouldNotContain("poll", Case.Insensitive);
        json.ShouldNotContain("stream", Case.Insensitive);
    }

    [Fact]
    public void Event_envelope_uses_stable_wire_names()
    {
        using var data = JsonDocument.Parse("{\"id\":7}");
        var json = JsonSerializer.Serialize(new EventEnvelope("evt_1", "task.updated", DateTimeOffset.UnixEpoch, data.RootElement, "cursor-2"));

        json.ShouldContain("\"eventId\":\"evt_1\"");
        json.ShouldContain("\"event\":\"task.updated\"");
        json.ShouldContain("\"cursor\":\"cursor-2\"");
        json.ShouldNotContain("truncated");
    }
}
