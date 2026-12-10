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

public sealed class CanonicalSubscriptionIdentityTests
{
    [Fact]
    public void Property_order_does_not_change_identity()
    {
        using var left = JsonDocument.Parse("{\"project\":42,\"filter\":{\"b\":2,\"a\":1}}");
        using var right = JsonDocument.Parse("{\"filter\":{\"a\":1,\"b\":2},\"project\":42}");

        var leftIdentity = CanonicalSubscriptionIdentity.Create("tenant/user", new Uri("https://example.com:443/hooks"), "project.updated", left.RootElement);
        var rightIdentity = CanonicalSubscriptionIdentity.Create("tenant/user", new Uri("https://EXAMPLE.com/hooks"), "project.updated", right.RootElement);

        leftIdentity.ShouldBe(rightIdentity);
        leftIdentity.Length.ShouldBe(64);
    }

    [Fact]
    public void Array_order_remains_significant()
    {
        using var left = JsonDocument.Parse("[1,2]");
        using var right = JsonDocument.Parse("[2,1]");

        CanonicalSubscriptionIdentity.Create("p", new Uri("https://example.com/h"), "e", left.RootElement)
            .ShouldNotBe(CanonicalSubscriptionIdentity.Create("p", new Uri("https://example.com/h"), "e", right.RootElement));
    }
}
