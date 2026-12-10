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

using System.Net;
using System.Net.Sockets;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

/// <summary>A callback endpoint after scheme, hostname, and destination validation.</summary>
public sealed record ValidatedCallbackEndpoint(Uri Uri, IPAddress Address);

/// <summary>Validates callback destinations immediately before every connection.</summary>
public interface ICallbackEndpointValidator
{
    ValueTask<ValidatedCallbackEndpoint> ValidateAsync(Uri callbackUrl, CancellationToken cancellationToken = default);
}

/// <summary>Rejects non-HTTPS URLs and non-public IPv4/IPv6 destinations.</summary>
public sealed class CallbackEndpointValidator : ICallbackEndpointValidator
{
    public async ValueTask<ValidatedCallbackEndpoint> ValidateAsync(Uri callbackUrl, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(callbackUrl);
        if (!callbackUrl.IsAbsoluteUri || !StringComparer.OrdinalIgnoreCase.Equals(callbackUrl.Scheme, Uri.UriSchemeHttps))
        {
            throw new CallbackEndpointException("Callback URLs must use absolute HTTPS URIs.");
        }

        if (!string.IsNullOrEmpty(callbackUrl.UserInfo) || !string.IsNullOrEmpty(callbackUrl.Fragment))
        {
            throw new CallbackEndpointException("Callback URLs cannot contain credentials or fragments.");
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(callbackUrl.DnsSafeHost, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is SocketException or ArgumentException)
        {
            throw new CallbackEndpointException("Callback hostname resolution failed.", exception);
        }

        if (addresses.Length == 0 || addresses.Any(static address => !IsPublic(address)))
        {
            throw new CallbackEndpointException("Callback hostname resolved to a non-public or prohibited address.");
        }

        return new ValidatedCallbackEndpoint(callbackUrl, addresses[0]);
    }

    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            return IsPublic(address.MapToIPv4());
        }

        var bytes = address.GetAddressBytes();
        if (bytes.Length == 4)
        {
            var first = bytes[0];
            var second = bytes[1];
            return first != 0 && first != 10 && first != 127 && first < 224 &&
                   !(first == 100 && second is >= 64 and <= 127) &&
                   !(first == 169 && second == 254) &&
                   !(first == 172 && second is >= 16 and <= 31) &&
                   !(first == 192 && second is 0 or 168) &&
                   !(first == 192 && second == 0 && bytes[2] == 2) &&
                   !(first == 198 && second is 18 or 19 or 51) &&
                   !(first == 203 && second == 0 && bytes[2] == 113);
        }

        if (bytes.Length != 16 || IPAddress.IPv6Loopback.Equals(address) || IPAddress.IPv6None.Equals(address) || address.IsIPv6LinkLocal || address.IsIPv6Multicast || address.IsIPv6SiteLocal)
        {
            return false;
        }

        if ((bytes[0] & 0xFE) == 0xFC)
        {
            return false;
        }

        // Documentation prefix 2001:db8::/32.
        return !(bytes[0] == 0x20 && bytes[1] == 0x01 && bytes[2] == 0x0d && bytes[3] == 0xb8);
    }
}

/// <summary>Indicates that a callback destination failed security validation.</summary>
public sealed class CallbackEndpointException : Exception
{
    public CallbackEndpointException(string message)
        : base(message)
    {
    }

    public CallbackEndpointException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
