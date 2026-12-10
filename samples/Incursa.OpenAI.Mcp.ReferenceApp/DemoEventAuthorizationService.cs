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

using Incursa.Mcp.Extensions.Events;

namespace Incursa.OpenAI.Mcp.ReferenceApp;

/// <summary>Restricts subscriptions to the synthetic event and callers with its scope.</summary>
internal sealed class DemoEventAuthorizationService(IHttpContextAccessor httpContextAccessor) : IEventAuthorizationService
{
    public ValueTask<bool> CanSubscribeAsync(
        string principalId,
        string eventName,
        Uri callbackUrl,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool allowed = !string.IsNullOrWhiteSpace(principalId)
            && eventName == ReferenceEvent.Name
            && httpContextAccessor.HttpContext?.User.HasClaim("scope", "reference.events") == true;
        return ValueTask.FromResult(allowed);
    }

    public ValueTask<bool> CanDeliverAsync(
        EventSubscription subscription,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool allowed = subscription.EventName == ReferenceEvent.Name;
        return ValueTask.FromResult(allowed);
    }
}
