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

using System.Security.Cryptography;
using System.Text;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>Produces Standard Webhooks signatures over exact request bytes.</summary>
public sealed class StandardWebhookSigner
{
    public WebhookSignatureHeaders Sign(string messageId, DateTimeOffset timestamp, ReadOnlySpan<byte> body, params string[] secrets)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
        if (secrets.Length == 0)
        {
            throw new ArgumentException("At least one signing secret is required.", nameof(secrets));
        }

        var timestampValue = timestamp.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        var prefix = Encoding.UTF8.GetBytes($"{messageId}.{timestampValue}.");
        var signed = new byte[prefix.Length + body.Length];
        prefix.CopyTo(signed, 0);
        body.CopyTo(signed.AsSpan(prefix.Length));

        var signatures = secrets.Select(secret => $"v1,{Convert.ToBase64String(HMACSHA256.HashData(GetKey(secret), signed))}");
        return new WebhookSignatureHeaders(messageId, timestampValue, string.Join(' ', signatures));
    }

    private static byte[] GetKey(string secret)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(secret);
        var value = secret.StartsWith("whsec_", StringComparison.Ordinal) ? secret[6..] : secret;
        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException exception)
        {
            throw new ArgumentException("Webhook secrets must be base64, optionally prefixed with whsec_.", nameof(secret), exception);
        }
    }
}

/// <summary>Headers required by the Standard Webhooks specification.</summary>
public sealed record WebhookSignatureHeaders(string Id, string Timestamp, string Signature);
