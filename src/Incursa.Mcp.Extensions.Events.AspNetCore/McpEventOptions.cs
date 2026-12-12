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

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Security and reliability limits for webhook subscriptions and delivery.</summary>
public sealed class McpEventOptions
{
    public const string SectionName = "McpEvents";

    public TimeSpan MaximumSubscriptionTtl { get; set; } = TimeSpan.FromDays(30);
    public TimeSpan CallbackTimeout { get; set; } = TimeSpan.FromSeconds(15);
    public TimeSpan ChallengeTtl { get; set; } = TimeSpan.FromMinutes(2);
    public int MaximumPayloadBytes { get; set; } = 256 * 1024;
    public int MaximumConcurrentDeliveries { get; set; } = 8;
    public int MaximumDeliveryAttempts { get; set; } = 10;
    public TimeSpan MaximumDeliveryAge { get; set; } = TimeSpan.FromHours(24);
}
