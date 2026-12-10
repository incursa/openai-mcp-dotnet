# Proposed package release process

Use a local build or a successful CI run's `nuget-packages` and `pack-evidence` artifacts to evaluate the Apache-2.0 packages. This proposal covers an approval-gated dry run for reviewing a release candidate. [Package consumption](private-installation.md)

## Manual dry run

1. Before enabling a workflow, ask repository administrators to verify that the repository supports required environment reviewers and configure a protected GitHub Environment named `private-package-release`. Require a designated reviewer, prevent self-review and administrator bypass, and restrict the workflow to the protected default branch. Verify the job waits for an independent reviewer before any build steps run. [GitHub environment protection](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments).
2. Add a workflow triggered only by `workflow_dispatch`. Accept the full candidate commit SHA and a boolean `dry_run` input that defaults to `true`. Require the SHA to be reachable from the protected default branch and fail if `dry_run` is false. Have the job reference the protected environment, give it read-only repository permissions, and keep feed credentials out of the environment.
3. At the approved commit, run the same credential check, Release build and tests, and pack commands as CI. Verify the resulting packages with `python3 eng/check-package-consumer.py --packages nupkgs --evidence artifacts/pack-evidence --expected-commit "$CANDIDATE_SHA"`. Use the normal run-scoped prerelease version for the dry run.
4. Attach the packages, build log, TRX reports, package SHA256 manifest, source commit, and declared and resolved dependencies to the workflow run. Record the run ID, attempt, and exact version in the review. Confirm both consumer builds passed and review package identity, license expression, packaged license, notice and readme, and dependency changes before accepting the candidate.

## Publication approval

The proposed dry run ends with GitHub Actions artifact upload. Publication to NuGet.org or a private feed requires explicit approval of the destination, version, permissions, and provenance checks. Review and promote the exact approved package bytes. [Publication readiness](open-source-release/publication-readiness-report.md)
