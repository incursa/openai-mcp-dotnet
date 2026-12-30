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

using System.Security.Authentication;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

internal sealed class WebhookEventHandlers(
    IReadOnlyDictionary<string, WebhookEventDefinition> catalog,
    Func<ClaimsPrincipal, string?> getPrincipalId)
{
    private const int NotFound = -32023;
    private const int Forbidden = -32024;
    private const int Unsupported = -32026;

    private static readonly JsonElement EmptyArguments = JsonSerializer.Deserialize<JsonElement>("{}");

    private static readonly JsonSerializerOptions CatalogOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public ValueTask<JsonNode?> ListAsync(RequestContext<JsonNode?> context, CancellationToken cancellationToken)
    {
        var parameters = ReadParameters(context);
        if (parameters.TryGetProperty("cursor", out var cursor) && cursor.ValueKind != JsonValueKind.Null)
        {
            throw Invalid("The event catalog has no further pages.");
        }

        var events = catalog.Values.OrderBy(definition => definition.Name, StringComparer.Ordinal).Select(definition => new
        {
            name = definition.Name,
            title = definition.Title,
            description = definition.Description,
            delivery = new[] { "webhook" },
            inputSchema = definition.InputSchema,
            payloadSchema = definition.PayloadSchema,
        });
        return ValueTask.FromResult<JsonNode?>(Complete(context, new() { ["events"] = JsonSerializer.SerializeToNode(events, CatalogOptions) }));
    }

    public async ValueTask<JsonNode?> SubscribeAsync(RequestContext<JsonNode?> context, CancellationToken cancellationToken)
    {
        var principalId = RequirePrincipal(context.User);
        var parameters = ReadParameters(context);
        var (name, arguments, delivery, callbackUrl) = ReadSubscriptionKey(parameters);
        var mode = ReadString(delivery, "mode");
        if (mode != "webhook")
        {
            var error = new McpProtocolException("This event supports webhook delivery.", (McpErrorCode)Unsupported);
            error.Data["feature"] = "deliveryMode";
            error.Data["value"] = mode;
            throw error;
        }

        var signingKey = ReadString(delivery, "secret");
        if (!IsWebhookSigningKey(signingKey))
        {
            throw Invalid("delivery.secret must be a Standard Webhooks symmetric signing key.");
        }

        if (parameters.TryGetProperty("cursor", out var cursor) && cursor.ValueKind is not (JsonValueKind.Null or JsonValueKind.String))
        {
            throw Invalid("cursor must be a string or null.");
        }

        if (parameters.TryGetProperty("maxAgeMs", out var maxAge) && (!TryGetInt64Value(maxAge, out var age) || age < 0))
        {
            throw Invalid("maxAgeMs must be a non-negative integer.");
        }

        var services = context.Services!;
        var options = services.GetRequiredService<IOptions<McpEventOptions>>().Value;
        var ttl = ReadTtl(parameters, options.MaximumSubscriptionTtl);
        var lifecycle = services.GetRequiredService<EventSubscriptionService>();
        var verifier = services.GetRequiredService<CallbackChallengeVerifier>();
        EventSubscription subscription;
        try
        {
            subscription = await lifecycle.CreateVerifiedWebhookAsync(
                new(principalId, callbackUrl, name, arguments, ttl), signingKey, verifier.VerifySubscriptionAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (UnauthorizedAccessException)
        {
            throw new McpProtocolException("The principal cannot subscribe to this event.", (McpErrorCode)Forbidden);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw CallbackError("timeout");
        }
        catch (HttpRequestException exception) when (exception.InnerException is AuthenticationException)
        {
            throw CallbackError("tls_error");
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConnectionError)
        {
            throw CallbackError("connection_refused");
        }
        catch (Exception exception) when (exception is CallbackEndpointException or HttpRequestException or JsonException)
        {
            throw CallbackError("challenge_failed");
        }

        return Complete(context, new()
        {
            ["id"] = subscription.Id,
            ["refreshBefore"] = JsonValue.Create(subscription.ExpiresAt),
            ["cursor"] = null,
        });
    }

    public async ValueTask<JsonNode?> UnsubscribeAsync(RequestContext<JsonNode?> context, CancellationToken cancellationToken)
    {
        var principalId = RequirePrincipal(context.User);
        var (name, arguments, _, callbackUrl) = ReadSubscriptionKey(ReadParameters(context));
        var lifecycle = context.Services!.GetRequiredService<EventSubscriptionService>();
        if (!await lifecycle.CancelWebhookAsync(principalId, callbackUrl, name, arguments, cancellationToken).ConfigureAwait(false))
        {
            throw Missing("subscription");
        }

        return Complete(context, new());
    }

    private string RequirePrincipal(ClaimsPrincipal? user)
    {
        var principalId = user is not null && user.Identities.Any(identity => identity.IsAuthenticated) ? getPrincipalId(user) : null;
        return !string.IsNullOrWhiteSpace(principalId)
            ? principalId
            : throw new McpProtocolException("An authenticated subscription principal is required.", (McpErrorCode)Forbidden);
    }

    private (string Name, JsonElement Arguments, JsonElement Delivery, Uri CallbackUrl) ReadSubscriptionKey(JsonElement parameters)
    {
        var name = ReadString(parameters, "name");
        if (!catalog.TryGetValue(name, out var definition))
        {
            throw Missing("event");
        }

        var arguments = parameters.TryGetProperty("arguments", out var supplied) ? supplied : EmptyArguments;
        if (arguments.ValueKind != JsonValueKind.Object || !definition.ValidateArguments(arguments))
        {
            throw Invalid("arguments must match the event input schema.");
        }

        var delivery = parameters.TryGetProperty("delivery", out var value) && value.ValueKind == JsonValueKind.Object
            ? value
            : throw Invalid("delivery must be an object.");
        if (!Uri.TryCreate(ReadString(delivery, "url"), UriKind.Absolute, out var callbackUrl) ||
            callbackUrl.Scheme != Uri.UriSchemeHttps || callbackUrl.UserInfo.Length != 0 || callbackUrl.Fragment.Length != 0)
        {
            throw Invalid("delivery.url must be an absolute HTTPS URL without credentials or fragments.");
        }

        return (name, arguments, delivery, callbackUrl);
    }

    private static JsonElement ReadParameters(RequestContext<JsonNode?> context) =>
        context.Params switch
        {
            null => EmptyArguments,
            JsonObject parameters => parameters.Deserialize<JsonElement>(),
            _ => throw Invalid("Request parameters must be an object."),
        };

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        value.GetString() is { } text && !string.IsNullOrWhiteSpace(text)
            ? text
            : throw Invalid($"{name} must be a non-empty string.");

    private static TimeSpan ReadTtl(JsonElement parameters, TimeSpan maximum)
    {
        if (!parameters.TryGetProperty("ttlMs", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return maximum;
        }

        if (!TryGetInt64Value(value, out var milliseconds) || milliseconds <= 0)
        {
            throw Invalid("ttlMs must be a positive integer or null.");
        }

        return milliseconds >= maximum.TotalMilliseconds
            ? maximum
            : TimeSpan.FromTicks(milliseconds * TimeSpan.TicksPerMillisecond);
    }

    private static bool TryGetInt64Value(JsonElement value, out long number)
    {
        number = 0;
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out number);
    }

    private static bool IsWebhookSigningKey(string signingKey)
    {
        if (!signingKey.StartsWith("whsec_", StringComparison.Ordinal) || signingKey.Length is < 38 or > 94 ||
            signingKey.Any(char.IsWhiteSpace))
        {
            return false;
        }

        Span<byte> decoded = stackalloc byte[64];
        try
        {
            return Convert.TryFromBase64Chars(signingKey.AsSpan(6), decoded, out var length) && length is >= 24 and <= 64;
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(decoded);
        }
    }

    private static JsonObject Complete(RequestContext<JsonNode?> context, JsonObject result)
    {
        if (context.Server.NegotiatedProtocolVersion == "2026-07-28")
        {
            result["resultType"] = "complete";
        }

        return result;
    }

    private static McpProtocolException Invalid(string message) => new(message, McpErrorCode.InvalidParams);

    private static McpProtocolException Missing(string kind)
    {
        var error = new McpProtocolException("The requested event or subscription was not found.", (McpErrorCode)NotFound);
        error.Data["kind"] = kind;
        return error;
    }

    private static McpProtocolException CallbackError(string reason)
    {
        var error = new McpProtocolException(
            "Callback endpoint verification failed.",
            (McpErrorCode)EventProtocolConstants.CallbackEndpointError(EventCompatibilityProfile.Sep3415Beta));
        error.Data["reason"] = reason;
        return error;
    }
}
