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
