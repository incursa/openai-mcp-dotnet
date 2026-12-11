# NuGet release 1.0.0

The three packages declare source commit `9bb146a17bfff0b0f3dff39229a5f140f58f2d43`, which matches the PR merge commit and the release run's source. [PR #9](https://github.com/incursa/openai-mcp-dotnet/pull/9), [December 10 release run](https://github.com/incursa/openai-mcp-dotnet/actions/runs/48507078676)

All three pushes succeeded on December 10, 2026 at 13:46 UTC. The run verified two packages before failing because `Incursa.Mcp.Extensions.Events` had not appeared within its polling window. GitHub skipped the tag job. The local and public tag listings were empty during recovery review, so `v1.0.0` remains outstanding. [Publish job log](https://github.com/incursa/openai-mcp-dotnet/actions/runs/48507078676/job/149016272389)

All three IDs list `1.0.0` as their sole version on [NuGet.org](https://api.nuget.org/v3/index.json). The CI artifacts matched their recorded SHA-256 digests. Each public copy passed `dotnet nuget verify --all` with the NuGet.org repository certificate fingerprint `1F4B311D9ACC115C8DC8018B5A49E00FCE6DA8E2855F9F014CA6F34570BC482D`. Each public payload matched its CI artifact. The .NET 8 and .NET 10 consumers restored the exact versions from NuGet.org in fresh caches, matched the restored package bytes against the verified public downloads, and built successfully.

| Package | CI artifact SHA-256 | Signed public SHA-256 |
| --- | --- | --- |
| `Incursa.Mcp.Extensions.Events` | `e497bedd958d759c5ce1d2f6ef5be8e37522aa188b2b45bb6c60bb5944a1a0b8` | `05a782f7a25a7fde91fcfc1d34a64e3c3d3a35a671052bf6330c5abff9db3523` |
| `Incursa.Mcp.Extensions.Events.AspNetCore` | `6e17750bd73ee7981603315c8eeba0328dc69c1205286ab82d115764246e2eed` | `fee164db5b1eb36f1b817690c4f20f01f5318b8d2e3582bb1f7278eed81942ef` |
| `Incursa.OpenAI.Mcp.Extensions` | `8002849408ed79d030c5c2678266174c939ca105409e5e607ae5525864ed6377` | `0bd1c340cc19a63e78cb8372bf3e61edf1bd016e1d1d6a9e18294352686efdba` |
