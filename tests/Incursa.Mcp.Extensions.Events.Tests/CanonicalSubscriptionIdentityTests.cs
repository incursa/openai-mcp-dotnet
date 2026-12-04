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
