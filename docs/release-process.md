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

The protected promotion path accepts only the version pinned in `.github/workflows/nuget-release.yml`. Use a fresh dispatch on protected `main` with `package_version` set to that exact version, `request_signed_promotion=true` and `sign_only=false`. The repository must enforce `SIGNED_RELEASES_ONLY=true`. Sign-only dispatches, conflicting modes and reruns are ineligible. Changing the permitted version requires review of the producer workflow and the matching central authorization.

Wait for the required owner review in `public-nuget-publish` and successful completion of the entire run before submitting the attested request for separate central review. The producer never uploads packages to the feed. A package-only signature leaves the embedded assemblies unsigned. Never submit a CI archive or its inventory directly to a signing queue or feed.

Candidate construction requires an unused version across all three package IDs. A partial publication requires separate recovery review. The construction job checks the hashes of both producer guards and the repository ownership record before use. It compares the downloaded packages with the exact hashes from qualification, then uploads and attests one archive. The batch guard reads back the archive by ID and checks its digest, source, workflow, intent, complete package set and assembly paths before the operator receives a handoff. Review any guard update against the approved central source and update both the file hashes and the canonical profile binding when applicable.

To repeat the offline handoff tests on qualified packages, run the following command with their stable version and source commit. The tests use simulated artifact responses and dispatch inputs. They exercise both intents without requesting signatures, attestation or approval.

```bash
python3 -B eng/test_batch_handoff.py nupkgs "$PACKAGE_VERSION" "$SOURCE_SHA"
```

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
