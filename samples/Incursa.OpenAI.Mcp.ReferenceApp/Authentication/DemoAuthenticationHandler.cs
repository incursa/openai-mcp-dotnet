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
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Incursa.OpenAI.Mcp.ReferenceApp.Authentication;

internal sealed class DemoAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var peer = Context.Connection.RemoteIpAddress;
        if (peer is null || !IPAddress.IsLoopback(peer.IsIPv4MappedToIPv6 ? peer.MapToIPv4() : peer))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        string? user = Request.Headers[DemoAuthenticationDefaults.UserHeader].FirstOrDefault();
        string? tenant = Request.Headers[DemoAuthenticationDefaults.TenantHeader].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(tenant))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        string scopes = Request.Headers[DemoAuthenticationDefaults.ScopesHeader].FirstOrDefault()
            ?? "reference.read";
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, user),
            new(ClaimTypes.Name, user),
            new("tenant_id", tenant),
        ];
        claims.AddRange(scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(scope => new Claim("scope", scope)));

        ClaimsIdentity identity = new(claims, Scheme.Name);
        AuthenticationTicket ticket = new(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
