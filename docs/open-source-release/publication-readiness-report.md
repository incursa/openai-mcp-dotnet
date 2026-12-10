# Publication readiness

The owner selected Apache License 2.0 and **Incursa** as the copyright holder. The repository and all three library packages carry that decision. Publication remains pending owner approval, review of public history and collaboration metadata, and verification of the integrated release candidate.

## Reviewed commits and evidence

| Commit | Scope |
| --- | --- |
| `ad3b2c2d1ee724795d4eb6e2d6d1d780683a43d1` | PR #1 baseline. Reviewed all 83 tracked files, including all three library project files, test fixtures, sample assets, configuration, and documentation. |
| `e8f7e478b3fd030396ecff19010ef61def11ddc8` | PR #3 qualification notes and evidence reviewed for publication concerns. The evidence covers offline checks. Live ChatGPT and Secure MCP Tunnel remain unverified. |
| `8eb6771919e0f31d0678ba1ed87b1a309a6a1cc4` | Updated PR #1 base, including PR #2 discovery and registration and PR #4 package verification and consumption. Reviewed the changes to 30 paths since the baseline. |
| `953c1aab1c652db68a6c0d6724e140b30980b6e1` | Clean-clone verification of the integrated source, build, three packages, and consumer checks. The tree has 103 tracked files. |
| `275e5e7bcbc4666732673b184419f27040728977` | PR #7 merge. Adds the MCP Events webhook catalog, subscription handlers, and delivery integration tests. |
| `83f70f9aa59b01ae4112b93d9fae7d6bf324962f` | PR #5 merge and fetched base tip. Adds extended form execution for stateless MRTR and legacy stateful sessions and includes the PR #7 merge in its ancestry. |
| `4c5fb2c1d220e55fdd3bf3f1ea6ad72096eada7c` | Release preparation merge of PRs #5 and #7. Reviewed 33 changed paths. The tree has 113 tracked files. |

- Redacted Gitleaks 8.30.1 history and working-directory scans returned no findings. Manual review of the PR #1 files found no real credentials, private deployment endpoints, or customer records. The installation guide describes generic infrastructure. The sample manifest uses loopback, and the sample authentication uses demo request headers. Evidence at `docs/private-installation.md:5`, `samples/Incursa.OpenAI.Mcp.ReferenceApp/plugin/mcp.json:5`, and `samples/Incursa.OpenAI.Mcp.ReferenceApp/Authentication/DemoAuthenticationDefaults.cs:6`.
- The signer tests build keys from deterministic byte ranges and the subscription tests inject a fixed dummy key and a fake protector. Callback validator tests use synthetic rejected addresses and a reserved example domain for user-info rejection. Evidence at `tests/Incursa.Mcp.Extensions.Events.Tests/StandardWebhookSignerTests.cs:12`, `tests/Incursa.Mcp.Extensions.Events.Tests/StandardWebhookSignerTests.cs:26`, `tests/Incursa.Mcp.Extensions.Events.Tests/EventSubscriptionServiceTests.cs:57`, `tests/Incursa.Mcp.Extensions.Events.Tests/EventSubscriptionServiceTests.cs:65`, and `tests/Incursa.Mcp.Extensions.Events.Tests/CallbackEndpointValidatorTests.cs:9` and `:41`. Line references in these two bullets are to the PR #1 baseline.
- The five JSON fixtures reproduce or adapt examples from the pinned OpenAI MCP Extensions specification. The two deep-link fixtures from PR #2 are JSON-equivalent to their upstream examples. The upstream license and per-file changes are recorded in [NOTICE.md](../../NOTICE.md).
- The integrated diff and NuGet configuration passed the repository's credential check, and fresh redacted scans of the history and working directory found no leaks. The added discovery transcript contains synthetic demo data, and the package instructions contain generic feed configuration and credential placeholders.
- PR #2 verifies both legacy `initialize` and modern `server/discover` over Streamable HTTP, along with the reference app's tool and resource catalog, UI resource, and mention search. PR #4 adds isolated consumer builds, package diagnostics and checksums, and prerelease consumption instructions. [Discovery evidence](../evidence/discovery.md) · [Package consumption](../private-installation.md)
- Redacted Gitleaks 8.30.1 scans over all local refs, the commits added since `fc3c1468943a196d8bdf125724e89a85a7899841`, and the release worktree each returned zero findings. The repository credential check also passed. A manual review of the changed files found synthetic test endpoints and demo data, with no credentials, private deployment hosts, internal work-tracking IDs or infrastructure names, customer records, personal email addresses, or machine-specific paths in the integrated changes.
- PRs #5 and #7 add local protocol transcripts and synthetic integration test payloads. The five upstream-derived fixture files are unchanged and remain covered by [NOTICE.md](../../NOTICE.md). The integration evidence covers both supported form flows and webhook subscription, verification, and delivery. [Elicitation evidence](../evidence/elicitation.md) · [Webhook evidence](../evidence/events-webhooks.md) · [Pinned conformance references](../upstream-references.md)
- PR #3 has committed internal task references and operator and checkout details in `docs/live-host-qualification.md`. Its evidence files contain machine-specific paths and loopback addresses. Remove internal references before landing and retain only release-relevant evidence. If the reviewed PR #3 commit or its review metadata will be publicly accessible, the owner must explicitly accept that exposure or select a publication path that keeps it private.

## Build, tests, and packages

Verified the release preparation merge at `4c5fb2c1d220e55fdd3bf3f1ea6ad72096eada7c` on Linux with .NET SDK **11.0.101**. Repository source mapping assigns all package IDs to NuGet.org. The earlier clean-clone restore at `953c1aab1c652db68a6c0d6724e140b30980b6e1` recorded NuGet.org as the source for all 79 archives in its fresh global packages directory.

```sh
dotnet build Incursa.OpenAI.Mcp.slnx -c Release
dotnet build Incursa.OpenAI.Mcp.slnx -c Release --no-incremental
dotnet test Incursa.OpenAI.Mcp.slnx -c Release
package_dir="$(mktemp -d)"
dotnet pack Incursa.OpenAI.Mcp.slnx -c Release --no-build -o "$package_dir"
python3 eng/check-package-consumer.py --packages "$package_dir" \
    --evidence "$package_dir/evidence" --expected-commit "$(git rev-parse HEAD)"
```

Both Release builds completed with zero warnings and errors. All **140 tests passed**, with zero failures or skips.

| Test project | .NET 8 | .NET 10 |
| --- | ---: | ---: |
| `Incursa.OpenAI.Mcp.Extensions.Tests` | 22 | 22 |
| `Incursa.Mcp.Extensions.Events.Tests` | 31 | 31 |
| `Incursa.OpenAI.Mcp.ReferenceApp.Tests` | — | 34 |
| **Total** | **53** | **87** |

Solution-level pack emitted a warning for the intentionally non-packable demo and produced these three packages.

| Package | Version | Package dependency |
| --- | --- | --- |
| `Incursa.Mcp.Extensions.Events` | `1.0.0` | None |
| `Incursa.Mcp.Extensions.Events.AspNetCore` | `1.0.0` | `Incursa.Mcp.Extensions.Events` `1.0.0` and `ModelContextProtocol` `2.4.1`, plus the ASP.NET Core framework reference |
| `Incursa.OpenAI.Mcp.Extensions` | `1.0.0` | `ModelContextProtocol` `2.4.1` |

Each package contains .NET 8 and .NET 10 assemblies, per-package descriptions and tags, a project URL, repository type and commit, an `Apache-2.0` license expression, and the packaged `LICENSE`, `NOTICE.md`, and project-specific `README.md`. The licenses and notices match the repository copies. These are local build versions. Packaging currently uses embedded PDBs and produced zero separate symbol packages.

The package checker verified that all three packages carry the exact merge SHA and their license expression, license, notice, and declared readme. The isolated consumers restored from the local packages and NuGet.org and built with zero warnings using .NET SDKs **8.0.428** and **10.0.405**. NuGet.org access is required for their fresh restores.

### C# file headers

All 56 tracked C# files match the Apache header configured in `stylecop.json`, including the eight files added by PRs #5 and #7. Central package management pins StyleCop.Analyzers, and `.editorconfig` makes SA1633–SA1641 errors. In a temporary clone, removing the header from the new `ElicitationExecution.cs` failed the Release build with SA1633 on both .NET 8 and .NET 10. Restoring the header produced a clean Release build. The editor configuration retains UTF-8 without BOM and LF. The sample and test projects suppress the compiler-wide SA0001 because they intentionally skip XML documentation generation.

## Dependency licenses

The audit covers every `PackageVersion` in `Directory.Packages.props`. PRs #2, #4, #5, and #7 left the package pins unchanged. PR #7 adds a reference to the existing `ModelContextProtocol` pin in the ASP.NET Core Events package. License expressions come from versioned NuGet manifests. The linked source license supplies the license for the package with missing manifest metadata. Compatibility assumes preservation of the applicable dependency license and notices if redistributing dependency binaries. [Upstream licenses and fixture attributions](../../NOTICE.md)

| Package | Version | License | Apache-2.0 distribution |
| --- | --- | --- | --- |
| `Microsoft.AspNetCore.Mvc.Testing` | `10.0.0` | MIT | Compatible |
| `Microsoft.Extensions.Http.Resilience` | `10.0.0` | MIT | Compatible |
| `Microsoft.NET.Test.Sdk` | `18.0.1` | MIT | Compatible |
| `ModelContextProtocol` | `2.4.1` | Apache-2.0 | Compatible |
| `ModelContextProtocol.AspNetCore` | `2.4.1` | Apache-2.0 | Compatible |
| `ModelContextProtocol.Extensions.Apps` | `2.4.1` | Apache-2.0 | Compatible |
| `StandardWebhooks.StandardWebhooks` | `1.4.1` | Apache-2.0 at the [package's source commit](https://github.com/standard-webhooks/standard-webhooks/blob/1b26acab97e04d7350341a632999ef3d45fea966/LICENSE). The package omits a license field and license file. | Compatible based on the source license |
| `Shouldly` | `4.3.0` | BSD-3-Clause | Compatible |
| `StyleCop.Analyzers` | `1.3.180` | MIT | Compatible |
| `xunit.v3` | `3.2.2` | Apache-2.0 | Compatible |
| `xunit.runner.visualstudio` | `3.1.5` | Apache-2.0 | Compatible |

The resilience and Standard Webhooks package pins are currently unused. The StyleCop analyzer is a private build dependency and is absent from the package dependency lists.

## CI workflow

Every action in `ci.yml` is pinned to the commit that its existing `v4` tag resolved to. The GitHub API confirmed that each commit matches the corresponding point release tag.

| Action | Release | Commit SHA |
| --- | --- | --- |
| `actions/checkout` | `v4.4.0` | `11d5960a326750d5838078e36cf38b85af677262` |
| `actions/setup-dotnet` | `v4.3.1` | `67a3573c9a986a3f9c594539f4ab511d57bb3ce9` |
| `actions/upload-artifact` | `v4.6.2` | `ea165f8d65b6e75b540449e92b4886f43607fa02` |

CI retains packages, build/test reports, and pack evidence for 14 days. It runs on pull requests and pushes to `main` with read-only contents permission. The workflow configures the SDK from `global.json`, installs the .NET 8 and 10 SDKs, and invokes the package consumer checker with the checkout SHA to verify package metadata, including the Apache license.

- **Dependency Review** was omitted because it requires the dependency graph and paid GitHub Code Security or GitHub Advanced Security for this private repository. [GitHub Dependency Review requirements](https://docs.github.com/en/code-security/concepts/supply-chain-security/dependency-review)
- **CodeQL code scanning** was omitted because it is disabled here and enabling it for this private repository would require GitHub Code Security and a repository settings change. [GitHub CodeQL private repository requirements](https://docs.github.com/en/code-security/reference/code-scanning/troubleshoot-analysis-errors/private-repository-enablement)

## Publication blockers and owner decisions

- **License and copyright** — Decided by the owner. Apache-2.0 with copyright held by Incursa.
- **Security and conduct contacts** — Choose the security and code-of-conduct contact address or addresses and assign maintainers to receive reports. Enable and verify GitHub private vulnerability reporting before public publication. If GitHub requires public visibility first, enable and verify reporting as part of the owner-controlled visibility change before announcing or publishing packages. The supplied settings audit reports it disabled, and the read-only API recheck could not confirm availability. [GitHub private vulnerability reporting](https://docs.github.com/en/code-security/how-tos/report-and-fix-vulnerabilities/configure-vulnerability-reporting/configure-for-a-repository)
- **Public history and PR metadata** — Decide whether the corporate author email already in history may become public. Remove internal task links from the PR #1 body and review PRs #2 and #3, including comments and links. Both additional PR bodies contain internal links. Review the committed PR #3 material described above. PR body edits affect hosting metadata independently of Git history.
- **CI artifacts** — The supplied audit recorded three `nuget-packages` artifacts. The subsequent read-only check found ten unexpired artifacts, comprising six package artifacts, two build/test artifacts, and two pack-evidence artifacts. Recheck inventory and decide which artifacts to retain or remove after examining their contents and reviewing run logs for public exposure.
- **Repository settings** — The prior read-only check found private visibility, no protection or rulesets for `main`, and secret scanning and push protection disabled. Decide on required reviews and checks, enable scanning and push protection, and review the wiki, Actions logs, and other collaboration surfaces before making them public.
- **Actions and release authorization** — Approve a restricted Actions policy. Approve the release version, publisher ownership and visibility separately. [GitHub Actions guidance](https://docs.github.com/en/actions/reference/security/secure-use)

## Remaining stacked change

PR #3, live-host qualification, is open at `e8f7e478b3fd030396ecff19010ef61def11ddc8`. The GitHub file list and fetched branch diff agree that it changes only six documentation and evidence files and the two sample plugin manifests, `mcp.json` and `plugin.json`. Sanitize its documentation and evidence and review the manifest endpoints before landing it. Live ChatGPT and Secure MCP Tunnel qualification remain unverified.

## Re-check after the remaining changes land

Audit the exact integrated commit and the Git refs, PR text, artifacts, and collaboration surfaces an external reader could access. Repeat redacted secret and internal-reference scans. Inspect generated metadata, manifests, evidence, demo access controls, fixture attribution, and all added or changed direct and transitive dependency licenses. Confirm that the advertised capabilities match the tested profile, and update live-host claims only when the evidence identifies the deployed commit and client.

Repeat clean restore, Release build, test, and pack with the approved SDK and public package sources. Check local candidate package consumption in minimal .NET 8 and .NET 10 projects and inspect the readmes, license files, dependencies, repository commit, and debugger source mapping.

## Recommended release sequence

1. Resolve the owner decisions and complete the integrated re-check. Record the release commit, SDK, tested profiles, package versions and hashes, and live-host status.
2. Verify that the package IDs and release version are available to Incursa on nuget.org. Use package-specific readmes, portable PDBs for `.snupkg`, and Source Link pointing at the approved public commit. Verify that the debugger can fetch source and that symbols, readmes, and license notices render or load as expected. [NuGet library guidance](https://learn.microsoft.com/dotnet/standard/library-guidance/nuget)
3. Once the owner authorizes release, make the approved repository content available, publish the versioned libraries and symbols to nuget.org, and validate installation by package ID and version from an environment with the public NuGet feed only. Publish release notes with the supported protocol and host status. [NuGet publishing guidance](https://learn.microsoft.com/en-us/nuget/nuget-org/publish-a-package)

## Provenance

The existing Incursa work starts with repository setup at `528af5e689ad836c72561295910e19af2b5487af`, followed by the reusable extension libraries at `f9c95afa7b5063ac43620f84a260eb62276da238` and portable host path validation at `ad3b2c2d1ee724795d4eb6e2d6d1d780683a43d1`. PR #1 contains that implementation history. The upstream contracts and adapted fixtures are credited in [NOTICE.md](../../NOTICE.md). Any future hackathon submission should disclose this pre-existing work and identify the commits and changes created specifically for the submission under the event's rules.
