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
