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
    inputs = dict(GITHUB_EVENT_NAME="workflow_dispatch", GITHUB_REPOSITORY_ID="1483686281",
                  GITHUB_REF="refs/heads/main", GITHUB_RUN_ATTEMPT="1", PROTECTED="true", PRIVATE="false",
                  SIGN_ONLY="false", PROMOTION="false", SIGNED_ONLY="true")
    return subprocess.run([BASH, "--noprofile", "--norc", "-c", dedent(script)],
                          env={**os.environ, **inputs, **overrides}, cwd=ROOT, capture_output=True).returncode


class ReleaseBoundaryTests(unittest.TestCase):
    def test_dispatch_requires_a_fresh_protected_public_source(self):
        script = WORKFLOW.split("        run: |", 1)[1].split("      - name: Check the version")[0]
        self.assertEqual(invoke(script), 0)
        for key, value in (("GITHUB_EVENT_NAME", "push"), ("GITHUB_REPOSITORY_ID", "1"),
                           ("GITHUB_REF", "refs/heads/topic"), ("GITHUB_RUN_ATTEMPT", "2"),
                           ("PROTECTED", "false"), ("PRIVATE", "true")):
            with self.subTest(key=key):
                self.assertNotEqual(invoke(script, **{key: value}), 0)
        self.assertNotEqual(invoke(script, SIGN_ONLY="true", PROMOTION="true"), 0)
        for mode in ("SIGN_ONLY", "PROMOTION"):
            self.assertEqual(invoke(script, **{mode: "true"}), 0)
            for flag in ("", "false"):
                self.assertNotEqual(invoke(script, SIGNED_ONLY=flag, **{mode: "true"}), 0)

    def test_checks_are_pinned_before_construction_and_readback_precedes_approval(self):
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
                 "  approve-signed-promotion:"]
        positions = [execution.index(step) for step in steps]
        self.assertEqual(positions, sorted(positions))

    def test_no_package_only_or_unsigned_release(self):
        for forbidden in ("NuGet/login@", "nuget push", "git push", "contents: write", "continue-on-error:"):
            self.assertNotIn(forbidden, WORKFLOW)
        qualify = WORKFLOW.split("  qualify-signing:", 1)[1].split("  construct-nuget:", 1)[0]
        self.assertIn("verify-nuget-release.py check", qualify)
        barrier = qualify.split("      - name: Reject requests", 1)[1].split("        run: |", 1)[1]
        self.assertIn("exit 1", barrier)
        self.assertEqual(invoke(barrier), 1)
        construct, approval = WORKFLOW.split("  construct-nuget:", 1)[1].split("  approve-signed-promotion:", 1)
        self.assertIn("needs: [validate, qualify-signing]", construct)
        self.assertIn("needs.qualify-signing.result == 'success'", construct)
        self.assertIn("uses: actions/attest@", construct)
        self.assertIn("needs: construct-nuget", approval)
        self.assertIn("inputs.request_signed_promotion && !inputs.sign_only", approval)
        self.assertIn("environment: public-nuget-publish", approval)
