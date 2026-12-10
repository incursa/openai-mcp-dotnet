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
