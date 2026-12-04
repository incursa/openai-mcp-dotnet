using System.Net;
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class CallbackEndpointValidatorTests
{
    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("100.64.1.2")]
    [InlineData("169.254.1.1")]
    [InlineData("172.16.0.1")]
    [InlineData("192.168.0.1")]
    [InlineData("192.0.2.1")]
    [InlineData("198.51.100.1")]
    [InlineData("203.0.113.1")]
    [InlineData("::1")]
    [InlineData("fc00::1")]
    [InlineData("fe80::1")]
    [InlineData("2001:db8::1")]
    public void Non_public_addresses_are_rejected(string value) => CallbackEndpointValidator.IsPublic(IPAddress.Parse(value)).ShouldBeFalse();

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    [InlineData("2606:4700:4700::1111")]
    public void Public_addresses_are_allowed(string value) => CallbackEndpointValidator.IsPublic(IPAddress.Parse(value)).ShouldBeTrue();

    [Fact]
    public async Task Non_https_callback_is_rejected_before_dns()
    {
        var validator = new CallbackEndpointValidator();
        await Should.ThrowAsync<CallbackEndpointException>(async () => await validator.ValidateAsync(new Uri("http://example.com/hook")));
    }

    [Fact]
    public async Task Embedded_credentials_are_rejected_before_dns()
    {
        var validator = new CallbackEndpointValidator();
        await Should.ThrowAsync<CallbackEndpointException>(async () => await validator.ValidateAsync(new Uri("https://user@example.com/hook")));
    }
}
