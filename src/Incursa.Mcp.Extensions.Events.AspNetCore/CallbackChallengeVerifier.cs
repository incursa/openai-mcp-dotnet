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
using Microsoft.Extensions.Options;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Performs a short-lived signed challenge against a validated callback.</summary>
public sealed class CallbackChallengeVerifier
{
    private readonly ICallbackEndpointValidator validator;
    private readonly StandardWebhookSigner signer;
    private readonly IEventClock clock;
    private readonly McpEventOptions options;

    public CallbackChallengeVerifier(ICallbackEndpointValidator validator, StandardWebhookSigner signer, IEventClock clock, IOptions<McpEventOptions> options)
    {
        this.validator = validator;
        this.signer = signer;
        this.clock = clock;
        this.options = options.Value;
    }

    public async ValueTask<bool> VerifyAsync(Uri callbackUrl, string secret, CancellationToken cancellationToken = default)
    {
        var endpoint = await validator.ValidateAsync(callbackUrl, cancellationToken).ConfigureAwait(false);
        var challenge = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var expiresAt = clock.UtcNow.Add(options.ChallengeTtl);
        var id = $"challenge_{Guid.NewGuid():N}";
        var body = JsonSerializer.SerializeToUtf8Bytes(new { type = "challenge", challenge, expiresAt });
        var headers = signer.Sign(id, clock.UtcNow, body, secret);

        using var client = PinnedWebhookHttpClient.Create(endpoint, options.CallbackTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint.Uri) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        request.Headers.TryAddWithoutValidation("webhook-id", headers.Id);
        request.Headers.TryAddWithoutValidation("webhook-timestamp", headers.Timestamp);
        request.Headers.TryAddWithoutValidation("webhook-signature", headers.Signature);
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode || clock.UtcNow > expiresAt)
        {
            return false;
        }

        using var responseBody = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
        return responseBody.RootElement.TryGetProperty("challenge", out var returned) &&
               CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(challenge), System.Text.Encoding.UTF8.GetBytes(returned.GetString() ?? string.Empty));
    }
}
