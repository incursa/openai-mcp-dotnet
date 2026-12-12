# Package release process

Use a successful CI run's `nuget-packages` and `pack-evidence` artifacts to evaluate the Apache-2.0 packages. The build checks the three package IDs, embedded icon, package-specific README and absolute links, package notices, repository commit and dependency metadata, then builds clean .NET 8 and .NET 10 consumers. [Package consumption](private-installation.md)

## Trusted publishing setup

Complete the [publication review](open-source-release/publication-readiness-report.md) and obtain owner approval for repository visibility and the release version. Configure the `public-nuget-publish` GitHub environment to require a reviewer and restrict deployments to `main`. [GitHub environment protection](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments)

When the repository is public and ready to release, create a NuGet.org Trusted Publishing policy with package owner `Incursa`, provider GitHub Actions, repository owner `incursa`, repository `openai-mcp-dotnet`, workflow `nuget-release.yml`, and environment `public-nuget-publish`. Grant **Push new packages and package versions** for these exact IDs under the existing Incursa prefix reservation. [NuGet trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)

- `Incursa.Mcp.Extensions.Events`
- `Incursa.Mcp.Extensions.Events.AspNetCore`
- `Incursa.OpenAI.Mcp.Extensions`

## Release from `main`

Dispatch **Build and publish public packages** from `main` with the approved stable SemVer version. The workflow runs CI and creates the versioned packages and evidence. Publication requires a public repository and approval through `public-nuget-publish`.

Before approving, review the build, test, package and dependency evidence for the run. The publish job checks the package hashes against that evidence and compares any existing public packages with the validated artifacts. It requests a short-lived NuGet.org credential only when packages are missing. An unexpected payload at the requested version fails the release.

The separate `verify` job checks the repository signatures and compares the public payloads with the CI artifacts. It then restores exact versions from NuGet.org into fresh package and HTTP caches and builds .NET 8 and .NET 10 consumers. The job uploads `release-evidence-attempt-<attempt>` with the source SHA, version, feed, CI and public SHA-256 digests, and verification outcomes. The `tag` job runs after verification succeeds and embeds `release.json` in the annotated version tag.

## Recover after publication

If `publish` succeeded and `verify` timed out, wait for propagation and use **Re-run failed jobs** on the original workflow run. This reruns verification and tagging against the same commit and CI artifacts without requesting a publish credential. If only `tag` failed, retry it from the same run after checking the tag failure. A conflicting tag requires maintainer review.

Save the original `nuget-packages` and `pack-evidence` artifacts if recovery might outlast their retention. For an older run without a separate `verify` job, or when GitHub can no longer rerun the jobs, extract those artifacts and run the current verifier with the original version and full source SHA. Use the .NET SDKs configured in CI.

```bash
python3 eng/verify-nuget-release.py wait "$PACKAGE_VERSION" "$SOURCE_SHA" \
  --packages nupkgs --pack-evidence pack-evidence
```

After `artifacts/release-evidence/release.json` reports success, have an authorized maintainer check the existing tag and complete the annotated tag at the recorded source SHA, using the verification manifest in the annotation. Preserve the manifest with the release record. [December 10 release evidence](evidence/nuget-release-1.0.0.md)
