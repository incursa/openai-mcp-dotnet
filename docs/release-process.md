# Package release process

Use a successful CI run's `nuget-packages` and `pack-evidence` artifacts to evaluate the Apache-2.0 packages. The build checks the three package IDs, package notices, repository commit and dependency metadata, then builds clean .NET 8 and .NET 10 consumers. [Package consumption](private-installation.md)

## Trusted publishing setup

Complete the [publication review](open-source-release/publication-readiness-report.md) and obtain owner approval for repository visibility and the release version. Configure the `public-nuget-publish` GitHub environment to require a reviewer and restrict deployments to `main`. [GitHub environment protection](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments)

When the repository is public and ready to release, create a NuGet.org Trusted Publishing policy with package owner `Incursa`, provider GitHub Actions, repository owner `incursa`, repository `openai-mcp-dotnet`, workflow `nuget-release.yml`, and environment `public-nuget-publish`. Grant **Push new packages and package versions** for these exact IDs under the existing Incursa prefix reservation. [NuGet trusted publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing)

- `Incursa.Mcp.Extensions.Events`
- `Incursa.Mcp.Extensions.Events.AspNetCore`
- `Incursa.OpenAI.Mcp.Extensions`

## Release from `main`

Dispatch **Build and publish public packages** from `main` with the approved stable SemVer version. The workflow runs CI and creates the versioned packages and evidence. Publication requires a public repository and approval through `public-nuget-publish`.

Before approving, review the build, test, package and dependency evidence for the run. The publish job checks the package hashes against that evidence and requests a short-lived NuGet.org credential. It verifies signatures and package contents from the feed before tagging the source commit. A rerun verifies any packages already on the feed and uploads only the missing packages. An unexpected payload at the requested version fails the release.
