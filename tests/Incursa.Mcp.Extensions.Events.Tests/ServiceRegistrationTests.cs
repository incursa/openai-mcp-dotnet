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

using Microsoft.Extensions.DependencyInjection;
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

    [Fact]
    public void Retry_delay_honors_bounded_retry_after()
    {
        EventWebhookDeliveryClient.GetRetryDelay(1, TimeSpan.FromMinutes(3)).ShouldBe(TimeSpan.FromMinutes(3));
        EventWebhookDeliveryClient.GetRetryDelay(1, TimeSpan.FromDays(1)).ShouldBe(TimeSpan.FromHours(1));
    }
}
