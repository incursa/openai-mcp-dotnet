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

using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Performs a short-lived signed challenge against a validated callback.</summary>
public sealed class CallbackChallengeVerifier : IDisposable
{
    private readonly ICallbackEndpointValidator validator;
    private readonly StandardWebhookSigner signer;
    private readonly IEventClock clock;
    private readonly McpEventOptions options;
    private readonly MemoryCache verifiedCallbacks = new(new MemoryCacheOptions { SizeLimit = 4096 });
    private readonly SemaphoreSlim[] verificationGates = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1)).ToArray();

    public CallbackChallengeVerifier(ICallbackEndpointValidator validator, StandardWebhookSigner signer, IEventClock clock, IOptions<McpEventOptions> options)
    {
        this.validator = validator;
        this.signer = signer;
        this.clock = clock;
        this.options = options.Value;
    }

    public ValueTask<bool> VerifyAsync(Uri callbackUrl, string secret, CancellationToken cancellationToken = default) =>
        VerifyCoreAsync(callbackUrl, secret, null, cancellationToken);

    internal async ValueTask VerifySubscriptionAsync(
        EventSubscription subscription, string signingKey, CancellationToken cancellationToken)
    {
        var key = (subscription.PrincipalId, subscription.CallbackUrl.AbsoluteUri);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(options.CallbackTimeout);

        // Bound the number of gates while coalescing concurrent verifies of the same callback.
        var gate = verificationGates[(uint)key.GetHashCode() % verificationGates.Length];
        await gate.WaitAsync(timeout.Token).ConfigureAwait(false);
        try
        {
            if (verifiedCallbacks.TryGetValue(key, out _))
            {
                await validator.ValidateAsync(subscription.CallbackUrl, timeout.Token).ConfigureAwait(false);
                return;
            }

            if (!await VerifyCoreAsync(subscription.CallbackUrl, signingKey, subscription.Id, timeout.Token).ConfigureAwait(false))
            {
                throw new CallbackEndpointException("Callback challenge failed.");
            }

            verifiedCallbacks.Set(key, true, new MemoryCacheEntryOptions
            {
                Size = 1,
                AbsoluteExpirationRelativeToNow = options.MaximumSubscriptionTtl,
            });
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        verifiedCallbacks.Dispose();
        foreach (var gate in verificationGates)
        {
            gate.Dispose();
        }
    }

    private async ValueTask<bool> VerifyCoreAsync(
        Uri callbackUrl, string signingKey, string? subscriptionId, CancellationToken cancellationToken)
    {
        var endpoint = await validator.ValidateAsync(callbackUrl, cancellationToken).ConfigureAwait(false);
        var challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var expiresAt = clock.UtcNow.Add(options.ChallengeTtl);
        var id = subscriptionId is null ? $"challenge_{Guid.NewGuid():N}" : $"msg_verification_{Guid.NewGuid():N}";
        var body = JsonSerializer.SerializeToUtf8Bytes(new { type = subscriptionId is null ? "challenge" : "verification", challenge, expiresAt });
        var headers = signer.Sign(id, clock.UtcNow, body, signingKey);

        using var client = PinnedWebhookHttpClient.Create(endpoint, options.CallbackTimeout);
        client.MaxResponseContentBufferSize = 4096;
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Uri) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.TryAddWithoutValidation("webhook-id", headers.Id);
        request.Headers.TryAddWithoutValidation("webhook-timestamp", headers.Timestamp);
        request.Headers.TryAddWithoutValidation("webhook-signature", headers.Signature);
        if (subscriptionId is not null)
        {
            request.Headers.Add(EventProtocolConstants.SubscriptionIdHeader, subscriptionId);
        }

        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || clock.UtcNow >= expiresAt)
        {
            return false;
        }

        using var responseBody = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
        return responseBody.RootElement.ValueKind == JsonValueKind.Object &&
               responseBody.RootElement.TryGetProperty("challenge", out var returned) && returned.ValueKind == JsonValueKind.String &&
               CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(challenge), System.Text.Encoding.UTF8.GetBytes(returned.GetString() ?? string.Empty));
    }
}
