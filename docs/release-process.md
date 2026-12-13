# Package release process

Use a successful CI run's `nuget-packages` and `pack-evidence` artifacts to evaluate the Apache-2.0 packages. The build checks the three package IDs, embedded icon, package-specific README and absolute links, package notices, repository commit and dependency metadata, then builds clean .NET 8 and .NET 10 consumers. [Package consumption](private-installation.md)

## Qualify a proposed version

Use **Qualify public NuGet packages** on protected public main. Start a fresh dispatch with the approved stable version and leave both signing inputs off. A successful run qualifies unsigned inputs only. The producer cannot publish or create tags. Ordinary pull requests and pushes use CI without release authority.

The release set consists of these three libraries at one version.

- `Incursa.Mcp.Extensions.Events`
- `Incursa.Mcp.Extensions.Events.AspNetCore`
- `Incursa.OpenAI.Mcp.Extensions`

CI compares the complete archive inventory with the expected files. It checks each DLL and XML file against the corresponding Release output for `net8.0` and `net10.0`, plus the icon, license, notices and package documentation against the checkout. Review `assembly-inputs.json` alongside `commit.txt` and `SHA256SUMS` in `pack-evidence`. The input hashes identify all six assemblies and their enclosing packages. Each clean consumer must select and restore the corresponding compile asset byte for byte.

## Signing and approval boundary

Signing and promotion requests fail before candidate construction. Neither an environment variable nor owner approval can substitute for a reviewed multi-package signing contract. A package-only signature leaves the embedded assemblies unsigned. Never submit a CI archive or its inventory directly to a signing queue or feed.

A live handoff requires central authorization for this repository, workflow and package set. It must bind the attested archive to the originating run, attempt, revision and reviewed assembly paths. All six managed libraries must be signed and verified before author signing the rebuilt packages. Require independent verification of the final member and package signatures, timestamps, signer identities and permitted byte changes. Recheck consumers against the final hashes. Unsigned input hashes cannot serve as final release evidence.

Keep sign-only qualification separate from promotion. Promotion requires an explicit owner review of the attested request in `public-nuget-publish` and separate approval and verification of the signed outputs by the central publisher. Missing verification, partial batches and ambiguous approval must stop promotion.

## Recover a historical repository-signed release

The following readback procedure compares original package payloads with repository-signed copies. Use it only for historical releases that did not transform embedded assemblies.

Save the original `nuget-packages` and `pack-evidence` artifacts if recovery might outlast their retention. For an older run without a separate `verify` job, or when GitHub can no longer rerun the jobs, extract those artifacts and run the current verifier with the original version and full source SHA. Use the .NET SDKs configured in CI.

```bash
python3 eng/verify-nuget-release.py wait "$PACKAGE_VERSION" "$SOURCE_SHA" \
  --packages nupkgs --pack-evidence pack-evidence
```

After `artifacts/release-evidence/release.json` reports success, have an authorized maintainer check the existing tag and complete the annotated tag at the recorded source SHA, using the verification manifest in the annotation. Preserve the manifest with the release record. [December 10 release evidence](evidence/nuget-release-1.0.0.md)
