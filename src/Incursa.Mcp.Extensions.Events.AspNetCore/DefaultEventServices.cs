using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Incursa.Mcp.Extensions.Events.AspNetCore;

internal sealed class SystemEventClock : IEventClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

internal sealed class CryptographicEventSecretGenerator : IEventSecretGenerator
{
    public string Generate() => $"whsec_{Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))}";
}

internal sealed class DataProtectionEventSecretProtector(IDataProtectionProvider provider) : IEventSecretProtector
{
    private readonly IDataProtector protector = provider.CreateProtector("Incursa.Mcp.Extensions.Events.WebhookSecrets.v1");

    public string Protect(string secret) => protector.Protect(secret);
    public string Unprotect(string protectedSecret) => protector.Unprotect(protectedSecret);
}

internal sealed class DenyAllEventAuthorizationService : IEventAuthorizationService
{
    public ValueTask<bool> CanSubscribeAsync(string principalId, string eventName, Uri callbackUrl, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
    public ValueTask<bool> CanDeliverAsync(EventSubscription subscription, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
}
