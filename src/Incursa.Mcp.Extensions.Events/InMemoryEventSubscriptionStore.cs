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

using System.Collections.Concurrent;

namespace Incursa.Mcp.Extensions.Events;

/// <summary>Thread-safe reference store for tests and single-process development.</summary>
public sealed class InMemoryEventSubscriptionStore : IEventSubscriptionStore
{
    private readonly ConcurrentDictionary<string, EventSubscription> subscriptions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> identities = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public ValueTask<EventSubscription?> FindByIdentityAsync(string identity, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(identities.TryGetValue(identity, out var id) && subscriptions.TryGetValue(id, out var item) ? item : null);
    }

    /// <inheritdoc />
    public ValueTask<EventSubscription?> FindByIdAsync(string id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(subscriptions.TryGetValue(id, out var item) ? item : null);
    }

    /// <inheritdoc />
    public ValueTask<EventSubscription> UpsertAsync(EventSubscription subscription, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (identities.TryGetValue(subscription.Identity, out var existingId) && existingId != subscription.Id)
        {
            subscriptions.TryRemove(existingId, out _);
        }

        subscriptions[subscription.Id] = subscription;
        identities[subscription.Identity] = subscription.Id;
        return ValueTask.FromResult(subscription);
    }

    /// <inheritdoc />
    public ValueTask<bool> DeleteAsync(string id, string principalId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!subscriptions.TryGetValue(id, out var item) || !StringComparer.Ordinal.Equals(item.PrincipalId, principalId))
        {
            return ValueTask.FromResult(false);
        }

        var removed = subscriptions.TryRemove(id, out _);
        identities.TryRemove(item.Identity, out _);
        return ValueTask.FromResult(removed);
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<EventSubscription> ListActiveAsync(
        DateTimeOffset now,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var item in subscriptions.Values.Where(item => !item.Suspended && item.ExpiresAt > now).OrderBy(item => item.Id, StringComparer.Ordinal))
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
        var count = 0;
        foreach (var item in subscriptions.Values.Where(item => item.ExpiresAt <= now))
        {
            if (subscriptions.TryRemove(item.Id, out _))
            {
                identities.TryRemove(item.Identity, out _);
                count++;
            }
        }

        return ValueTask.FromResult(count);
    }
}
