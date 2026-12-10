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
using Shouldly;

namespace Incursa.Mcp.Extensions.Events.Tests;

public sealed class StandardWebhookSignerTests
{
    [Fact]
    public void Signature_covers_id_timestamp_and_exact_body()
    {
        var key = Enumerable.Range(0, 32).Select(static value => (byte)value).ToArray();
        var secret = $"whsec_{Convert.ToBase64String(key)}";
        var body = Encoding.UTF8.GetBytes("{\"value\":1}");

        var result = new StandardWebhookSigner().Sign("msg_1", DateTimeOffset.FromUnixTimeSeconds(123), body, secret);
        var expected = Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes("msg_1.123.{\"value\":1}")));

        result.Id.ShouldBe("msg_1");
        result.Timestamp.ShouldBe("123");
        result.Signature.ShouldBe($"v1,{expected}");
    }

    [Fact]
    public void Rotation_emits_both_signatures()
    {
        var secret = $"whsec_{Convert.ToBase64String(new byte[32])}";
        var result = new StandardWebhookSigner().Sign("msg", DateTimeOffset.UnixEpoch, "{}"u8, secret, secret);
        result.Signature.Split(' ').Length.ShouldBe(2);
    }
}
