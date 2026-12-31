"""Run only local dispatch checks. No Actions identity or signing service is needed."""
import hashlib
import os
from pathlib import Path
import subprocess
from textwrap import dedent
import unittest

ROOT = Path(__file__).resolve().parents[1]
WORKFLOW = (ROOT / ".github/workflows/nuget-release.yml").read_text(encoding="utf-8")
BASH = "bash" if os.name != "nt" else str(Path(os.environ["ProgramFiles"]) / "Git/bin/bash.exe")


def invoke(script, **overrides):
    inputs = dict(GITHUB_STEP_SUMMARY="/dev/null", GITHUB_EVENT_NAME="workflow_dispatch", GITHUB_REPOSITORY_ID="1483686281",
                  GITHUB_REF="refs/heads/main", GITHUB_RUN_ATTEMPT="1", PROTECTED="true", PRIVATE="false",
                  GITHUB_REPOSITORY="incursa/openai-mcp-dotnet", DEFAULT_BRANCH="main", FORK="false",
                  GITHUB_WORKFLOW_REF="incursa/openai-mcp-dotnet/.github/workflows/nuget-release.yml@refs/heads/main",
                  GITHUB_WORKFLOW_SHA="a" * 40, GITHUB_SHA="a" * 40, PACKAGE_VERSION="1.0.1",
                  SIGN_ONLY="false", PROMOTION="false", SIGNED_ONLY="true")
    return subprocess.run([BASH, "--noprofile", "--norc", "-c", dedent(script)],
                          env={**os.environ, **inputs, **overrides}, cwd=ROOT, capture_output=True).returncode


class ReleaseBoundaryTests(unittest.TestCase):
    def test_dispatch_requires_a_fresh_protected_public_source(self):
        script = WORKFLOW.split("        run: |", 1)[1].split("      - name: Check the version")[0]
        self.assertEqual(invoke(script, PACKAGE_VERSION="1.0.2", SIGNED_ONLY="false"), 0)
        self.assertEqual(invoke(script, PROMOTION="true"), 0)
        for key, value in (("GITHUB_EVENT_NAME", "push"), ("GITHUB_REPOSITORY_ID", "1"),
                           ("GITHUB_REPOSITORY", "other/repo"), ("DEFAULT_BRANCH", "other"),
                           ("GITHUB_WORKFLOW_SHA", "b" * 40), ("GITHUB_WORKFLOW_REF", "other"),
                           ("GITHUB_REF", "refs/heads/topic"), ("GITHUB_REF", "refs/tags/main"),
                           ("GITHUB_RUN_ATTEMPT", "2"), ("FORK", "true"),
                           ("PROTECTED", "false"), ("PRIVATE", "true")):
            with self.subTest(key=key, value=value):
                self.assertNotEqual(invoke(script, PROMOTION="true", **{key: value}), 0)

    def test_only_the_reviewed_public_promotion_is_eligible(self):
        script = WORKFLOW.split("        run: |", 1)[1].split("      - name: Check the version")[0]
        for version in ("", "1.0.0", "1.0.2", "v1.0.1", "1.0.1-preview", "1.0.1 ", "1.0.1+build"):
            with self.subTest(version=version):
                self.assertNotEqual(invoke(script, PROMOTION="true", PACKAGE_VERSION=version), 0)
        for flag in ("", "false", "True"):
            self.assertNotEqual(invoke(script, PROMOTION="true", SIGNED_ONLY=flag), 0)
        for sign_only, promotion in (("true", "true"), ("true", "false"), ("", "true"), ("false", "")):
            self.assertNotEqual(invoke(script, SIGN_ONLY=sign_only, PROMOTION=promotion), 0)

    def test_automatic_promotion_requires_exact_revision_and_workflow_identity(self):
        script = WORKFLOW.split("        run: |", 1)[1].split("      - name: Check the version")[0]
        request = dict(PROMOTION="true", PACKAGE_VERSION="3.2.1", GITHUB_ACTOR="github-actions[bot]",
                       EXPECTED_COMMIT="a" * 40)
        self.assertEqual(invoke(script, **request), 0)
        for invalid in (dict(GITHUB_ACTOR="other"), dict(EXPECTED_COMMIT="b" * 40), dict(EXPECTED_COMMIT="")):
            self.assertNotEqual(invoke(script, **(request | invalid)), 0)

    def test_handoff_requires_matching_public_readback_and_review(self):
        handoff, approval = WORKFLOW.split("      - name: Record operator handoff", 1)[1].split(
            "  request-signed-promotion:", 1)
        script = handoff.split("        run: |", 1)[1].split("          {", 1)[0]
        expected = dict(PROMOTION="true", MODE="request-signed-promotion", DESTINATION="public",
                        BINDING="588fa26f7adbc61ec4b560cb2b893be1a195af480b8ef95ea3780ea9190c3a79",
                        REQUESTED_VERSION="1.0.1", VERSION="1.0.1", ARTIFACT_ID="123", DIGEST="a" * 64)
        self.assertEqual(invoke(script, **expected), 0)
        for change in (dict(DESTINATION="sign-only"), dict(MODE="sign-only"), dict(BINDING="0" * 64),
                       dict(VERSION="1.0.2", REQUESTED_VERSION="1.0.2"), dict(REQUESTED_VERSION="1.0.2"),
                       dict(SIGN_ONLY="true", PROMOTION="false", MODE="sign-only", DESTINATION="sign-only")):
            with self.subTest(change=change):
                self.assertNotEqual(invoke(script, **(expected | change)), 0)
        confirm = approval.split("        run: |", 1)[1]
        self.assertEqual(invoke(confirm), 0)
        self.assertNotEqual(invoke(confirm, GITHUB_RUN_ATTEMPT="2"), 0)
        self.assertNotEqual(invoke(confirm, SIGNED_ONLY="false"), 0)

    def test_checks_are_pinned_before_construction_and_readback_precedes_request(self):
        construct = WORKFLOW.split("  construct-nuget:", 1)[1]
        checks, execution = construct.split("run: python3 -I .github/signing/prepare-nuget.py")
        self.assertIn("ref: ${{ github.sha }}", checks)
        self.assertIn("persist-credentials: false", checks)
        self.assertIn("QUALIFIED: ${{ needs.qualify-signing.outputs.qualified }}", checks)
        self.assertIn("sha256sum --check --strict", checks)
        pins = checks.split("        run: |", 1)[1].split("      - name: Bind", 1)[0]
        self.assertEqual(invoke(pins), 0)
        self.assertNotEqual(invoke(pins.replace("  .github/signing/producer_guard.py", "  missing.py")), 0)
        for name in ("producer_guard.py", "producer_batch_guard.py", "producer-profile.json"):
            path = ".github/signing/" + name
            self.assertIn(hashlib.sha256((ROOT / path).read_bytes()).hexdigest() + "  " + path, checks)
        steps = ["uses: actions/upload-artifact@", "uses: actions/attest@",
                 "SOURCE_ARTIFACT: ${{ steps.request.outputs.artifact-id }}",
                 "SOURCE_DIGEST: ${{ steps.request.outputs.artifact-digest }}",
                 "python3 -I -B .github/signing/producer_batch_guard.py candidate",
                 "DESTINATION: ${{ steps.verified.outputs.destination }}", "GITHUB_STEP_SUMMARY",
                 "  request-signed-promotion:"]
        positions = [execution.index(step) for step in steps]
        self.assertEqual(positions, sorted(positions))

    def test_no_package_only_or_unsigned_release(self):
        for forbidden in ("NuGet/login@", "nuget push", "git push", "contents: write", "continue-on-error:"):
            self.assertNotIn(forbidden, WORKFLOW)
        qualify = WORKFLOW.split("  qualify-signing:", 1)[1].split("  construct-nuget:", 1)[0]
        self.assertIn("verify-nuget-release.py check", qualify)
        self.assertNotIn("exit 1", qualify)
        construct, approval = WORKFLOW.split("  construct-nuget:", 1)[1].split("  request-signed-promotion:", 1)
        for stage in (qualify, construct, approval):
            self.assertIn("inputs.request_signed_promotion && !inputs.sign_only", stage)
            self.assertIn("inputs.package_version == '1.0.1'", stage)
        for stage in (qualify, construct):
            self.assertIn("vars.SIGNED_RELEASES_ONLY == 'true'", stage)
            self.assertIn("github.run_attempt == '1'", stage)
        self.assertIn("needs: [validate, qualify-signing]", construct)
        self.assertIn("needs.qualify-signing.result == 'success'", construct)
        self.assertIn("uses: actions/attest@", construct)
        self.assertIn("needs: construct-nuget", approval)
        self.assertIn("permissions: {}", approval)
        self.assertNotIn("environment:", approval)
