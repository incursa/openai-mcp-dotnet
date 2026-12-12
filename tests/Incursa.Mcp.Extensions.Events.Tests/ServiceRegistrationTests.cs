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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class ServiceRegistrationTests
{
    [Fact]
    public void Services_resolve_with_secure_defaults()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMcpEventWebhooks();
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<EventSubscriptionService>().ShouldNotBeNull();
        provider.GetRequiredService<IEventWebhookDeliveryClient>().ShouldNotBeNull();
        provider.GetRequiredService<ICallbackEndpointValidator>().ShouldNotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Invalid_limits_identify_the_setting(bool builder)
    {
        foreach (var property in typeof(McpEventOptions).GetProperties())
        {
            object[] invalid = property.PropertyType == typeof(int)
                ? [0, -1]
                : [TimeSpan.Zero, TimeSpan.FromTicks(-1), TimeSpan.MaxValue];
            foreach (var value in invalid)
            {
                var error = Should.Throw<OptionsValidationException>(() => Resolve(builder, options => property.SetValue(options, value)));
                error.Failures.ShouldContain(property.Name);
            }
        }

        foreach (var timeout in new[] { TimeSpan.FromTicks(1), TimeSpan.FromMilliseconds(int.MaxValue).Add(TimeSpan.FromTicks(1)) })
        {
            Should.Throw<OptionsValidationException>(() => Resolve(builder, options => options.CallbackTimeout = timeout));
        }

        Resolve(builder, _ => { }).MaximumDeliveryAttempts.ShouldBe(10);
        foreach (var milliseconds in new[] { 1, int.MaxValue })
        {
            Resolve(builder, options =>
            {
                options.CallbackTimeout = TimeSpan.FromMilliseconds(milliseconds);
                options.MaximumDeliveryAttempts = 1;
                options.MaximumPayloadBytes = 1;
            }).CallbackTimeout.ShouldBe(TimeSpan.FromMilliseconds(milliseconds));
        }
    }

    private static McpEventOptions Resolve(bool builder, Action<McpEventOptions> configure)
    {
        var services = new ServiceCollection();
        if (builder)
        {
            var schema = JsonSerializer.SerializeToElement(new { });
            services.AddMcpServer().WithMcpEventWebhooks([new("test", "Test", schema, schema, _ => true)], _ => "owner", configure);
        }
        else
        {
            services.AddMcpEventWebhooks(configure);
        }

        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<McpEventOptions>>().Value;
    }

    [Fact]
    public void Retry_delay_honors_bounded_retry_after()
    {
        EventWebhookDeliveryClient.GetRetryDelay(1, TimeSpan.FromMinutes(3)).ShouldBe(TimeSpan.FromMinutes(3));
        EventWebhookDeliveryClient.GetRetryDelay(1, TimeSpan.FromDays(1)).ShouldBe(TimeSpan.FromHours(1));
    }
}
