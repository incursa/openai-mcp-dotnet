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

namespace Incursa.Mcp.Extensions.Events;

/// <summary>Durable persistence contract for event subscriptions.</summary>
public interface IEventSubscriptionStore
{
    /// <summary>Finds a subscription by its canonical identity.</summary>
    ValueTask<EventSubscription?> FindByIdentityAsync(string identity, CancellationToken cancellationToken = default);

    /// <summary>Finds a subscription by its public identifier.</summary>
    ValueTask<EventSubscription?> FindByIdAsync(string id, CancellationToken cancellationToken = default);

    /// <summary>Creates or replaces a subscription.</summary>
    ValueTask<EventSubscription> UpsertAsync(EventSubscription subscription, CancellationToken cancellationToken = default);

    /// <summary>Deletes a subscription only when the principal owns it.</summary>
    ValueTask<bool> DeleteAsync(string id, string principalId, CancellationToken cancellationToken = default);

    /// <summary>Enumerates non-expired, non-suspended subscriptions.</summary>
    IAsyncEnumerable<EventSubscription> ListActiveAsync(DateTimeOffset now, CancellationToken cancellationToken = default);

    /// <summary>Deletes expired subscriptions and returns the count removed.</summary>
    ValueTask<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>Checks subscription and delivery authorization at the time of use.</summary>
public interface IEventAuthorizationService
{
    /// <summary>Determines whether a principal may create the requested subscription.</summary>
    ValueTask<bool> CanSubscribeAsync(string principalId, string eventName, Uri callbackUrl, CancellationToken cancellationToken = default);

    /// <summary>Determines whether a principal may subscribe with the supplied arguments.</summary>
    ValueTask<bool> CanSubscribeAsync(CreateEventSubscriptionRequest request, CancellationToken cancellationToken = default) =>
        CanSubscribeAsync(request.PrincipalId, request.EventName, request.CallbackUrl, cancellationToken);

    /// <summary>Rechecks access immediately before delivery.</summary>
    ValueTask<bool> CanDeliverAsync(EventSubscription subscription, CancellationToken cancellationToken = default);
}

/// <summary>Protects signing secrets before they enter durable storage.</summary>
public interface IEventSecretProtector
{
    /// <summary>Protects a plaintext signing secret.</summary>
    string Protect(string secret);

    /// <summary>Unprotects a signing secret for immediate use.</summary>
    string Unprotect(string protectedSecret);
}

/// <summary>Provides testable UTC time.</summary>
public interface IEventClock
{
    /// <summary>Gets the current UTC time.</summary>
    DateTimeOffset UtcNow { get; }
}

/// <summary>Creates cryptographically random webhook signing secrets.</summary>
public interface IEventSecretGenerator
{
    /// <summary>Creates a new high-entropy secret.</summary>
    string Generate();
}
