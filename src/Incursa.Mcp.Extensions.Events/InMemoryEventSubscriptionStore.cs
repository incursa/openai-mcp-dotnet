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

/// <summary>Thread-safe reference store for tests and single-process development.</summary>
public sealed class InMemoryEventSubscriptionStore : IEventSubscriptionStore
{
    private readonly object gate = new();
    private readonly Dictionary<string, EventSubscription> subscriptions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> identities = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public ValueTask<EventSubscription?> FindByIdentityAsync(string identity, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            return ValueTask.FromResult(identities.TryGetValue(identity, out var id) ? subscriptions[id] : null);
        }
    }

    /// <inheritdoc />
    public ValueTask<EventSubscription?> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            return ValueTask.FromResult(subscriptions.GetValueOrDefault(id));
        }
    }

    /// <inheritdoc />
    public ValueTask<EventSubscription> UpsertAsync(EventSubscription subscription, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (identities.TryGetValue(subscription.Identity, out var existingId))
            {
                // A direct refresh can have read the old record just before verification completed.
                if (subscription.WebhookActivationId is null && subscriptions[existingId].WebhookActivationId is not null)
                {
                    throw new InvalidOperationException("Verified webhook subscriptions require verified refresh.");
                }

                if (existingId != subscription.Id)
                {
                    subscriptions.Remove(existingId);
                }
            }

            if (subscriptions.TryGetValue(subscription.Id, out var existing) && existing.Identity != subscription.Identity)
            {
                identities.Remove(existing.Identity);
            }

            subscriptions[subscription.Id] = subscription;
            identities[subscription.Identity] = subscription.Id;
            return ValueTask.FromResult(subscription);
        }
    }

    /// <inheritdoc />
    public ValueTask<bool> DeleteAsync(string id, string principalId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            if (!subscriptions.TryGetValue(id, out var item) || !StringComparer.Ordinal.Equals(item.PrincipalId, principalId))
            {
                return ValueTask.FromResult(false);
            }

            subscriptions.Remove(id);
            identities.Remove(item.Identity);
            return ValueTask.FromResult(true);
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<EventSubscription> ListActiveAsync(
        DateTimeOffset now,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        EventSubscription[] active;
        lock (gate)
        {
            active = subscriptions.Values.Where(item => !item.Suspended && item.ExpiresAt > now)
                .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        }

        foreach (var item in active)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return item;
            await Task.Yield();
        }
    }

    /// <inheritdoc />
    public ValueTask<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (gate)
        {
            var expired = subscriptions.Values.Where(item => item.ExpiresAt <= now).ToArray();
            foreach (var item in expired)
            {
                subscriptions.Remove(item.Id);
                identities.Remove(item.Identity);
            }

            return ValueTask.FromResult(expired.Length);
        }
    }
}
