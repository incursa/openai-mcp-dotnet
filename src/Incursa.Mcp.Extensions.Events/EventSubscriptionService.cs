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

namespace Incursa.Mcp.Extensions.Events;

/// <summary>Applies authorization, TTL limits, and idempotent identity rules to subscriptions.</summary>
public sealed class EventSubscriptionService
{
    private static readonly TimeSpan SigningKeyGracePeriod = TimeSpan.FromMinutes(5);
    private readonly IEventSubscriptionStore store;
    private readonly IEventAuthorizationService authorization;
    private readonly IEventSecretProtector secretProtector;
    private readonly IEventSecretGenerator secretGenerator;
    private readonly IEventClock clock;
    private readonly TimeSpan maximumTtl;

    /// <summary>Initializes a new instance of the <see cref="EventSubscriptionService"/> class with a bounded maximum TTL.</summary>
    public EventSubscriptionService(
        IEventSubscriptionStore store,
        IEventAuthorizationService authorization,
        IEventSecretProtector secretProtector,
        IEventSecretGenerator secretGenerator,
        IEventClock clock,
        TimeSpan maximumTtl)
    {
        this.store = store;
        this.authorization = authorization;
        this.secretProtector = secretProtector;
        this.secretGenerator = secretGenerator;
        this.clock = clock;
        this.maximumTtl = maximumTtl > TimeSpan.Zero ? maximumTtl : throw new ArgumentOutOfRangeException(nameof(maximumTtl));
    }

    /// <summary>Creates or refreshes the canonical subscription after authorization.</summary>
    public ValueTask<EventSubscription> CreateOrRefreshAsync(CreateEventSubscriptionRequest request, CancellationToken cancellationToken = default) =>
        CreateOrRefreshCoreAsync(request, null, null, cancellationToken);

    /// <summary>Verifies a client-supplied signing key and callback before creating or refreshing a webhook subscription.</summary>
    public ValueTask<EventSubscription> CreateVerifiedWebhookAsync(
        CreateEventSubscriptionRequest request,
        string signingKey,
        Func<EventSubscription, string, CancellationToken, ValueTask> verifyCallback,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(signingKey);
        ArgumentNullException.ThrowIfNull(verifyCallback);
        return CreateOrRefreshCoreAsync(request, signingKey, verifyCallback, cancellationToken);
    }

    private async ValueTask<EventSubscription> CreateOrRefreshCoreAsync(
        CreateEventSubscriptionRequest request,
        string? signingKey,
        Func<EventSubscription, string, CancellationToken, ValueTask>? verifyCallback,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.RequestedTtl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Subscription TTL must be positive.");
        }

        if (!await authorization.CanSubscribeAsync(request, cancellationToken).ConfigureAwait(false))
        {
            throw new UnauthorizedAccessException("The principal is not authorized to create this event subscription.");
        }

        var now = clock.UtcNow;
        var ttl = request.RequestedTtl > maximumTtl ? maximumTtl : request.RequestedTtl;
        var identity = CanonicalSubscriptionIdentity.Create(request.PrincipalId, request.CallbackUrl, request.EventName, request.Arguments);
        var existing = await store.FindByIdentityAsync(identity, cancellationToken).ConfigureAwait(false);
        if (verifyCallback is not null)
        {
            // The verification POST carries the same routing handle as later deliveries.
            var candidate = new EventSubscription(
                existing?.Id ?? $"sub_{identity}",
                identity,
                request.PrincipalId,
                request.CallbackUrl,
                request.EventName,
                request.Arguments.Clone(),
                now,
                now,
                string.Empty);
            await verifyCallback(candidate, signingKey!, cancellationToken).ConfigureAwait(false);
            now = clock.UtcNow;
            var previous = await store.FindByIdentityAsync(identity, cancellationToken).ConfigureAwait(false);
            var active = previous?.WebhookActivationId is not null && previous.ExpiresAt > now ? previous : null;
            var refreshed = candidate with
            {
                CreatedAt = active?.CreatedAt ?? now,
                ExpiresAt = now.Add(ttl),
                ProtectedSecret = secretProtector.Protect(signingKey!),
                WebhookActivationId = active?.WebhookActivationId ?? Guid.NewGuid(),
            };
            if (active is not null)
            {
                var rotated = !StringComparer.Ordinal.Equals(secretProtector.Unprotect(active.ProtectedSecret), signingKey);
                refreshed = refreshed with
                {
                    PreviousProtectedSecret = rotated ? active.ProtectedSecret : active.PreviousProtectedSecret,
                    PreviousSecretExpiresAt = rotated ? now.Add(SigningKeyGracePeriod) : active.PreviousSecretExpiresAt,
                };
            }

            return await store.UpsertAsync(refreshed, cancellationToken).ConfigureAwait(false);
        }

        if (existing?.WebhookActivationId is not null)
        {
            throw new InvalidOperationException("Verified webhook subscriptions require verified refresh.");
        }

        var subscription = existing is null
            ? new EventSubscription(
                Id: $"sub_{Guid.NewGuid():N}",
                Identity: identity,
                PrincipalId: request.PrincipalId,
                CallbackUrl: request.CallbackUrl,
                EventName: request.EventName,
                Arguments: request.Arguments.Clone(),
                CreatedAt: now,
                ExpiresAt: now.Add(ttl),
                ProtectedSecret: secretProtector.Protect(secretGenerator.Generate()))
            : existing with { ExpiresAt = now.Add(ttl), Suspended = false };

        return await store.UpsertAsync(subscription, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Cancels a subscription owned by the requesting principal.</summary>
    public ValueTask<bool> CancelAsync(CancelEventSubscriptionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return store.DeleteAsync(request.SubscriptionId, request.PrincipalId, cancellationToken);
    }

    /// <summary>Cancels a webhook subscription using its authenticated owner's canonical subscription key.</summary>
    public async ValueTask<bool> CancelWebhookAsync(
        string principalId,
        Uri callbackUrl,
        string eventName,
        JsonElement arguments,
        CancellationToken cancellationToken = default)
    {
        var identity = CanonicalSubscriptionIdentity.Create(principalId, callbackUrl, eventName, arguments);
        var subscription = await store.FindByIdentityAsync(identity, cancellationToken).ConfigureAwait(false);
        return subscription is not null && subscription.ExpiresAt > clock.UtcNow &&
            await CancelAsync(new(principalId, subscription.Id), cancellationToken).ConfigureAwait(false);
    }
}
