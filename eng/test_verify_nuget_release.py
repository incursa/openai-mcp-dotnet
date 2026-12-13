import hashlib
import importlib.util
import io
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch
from urllib.error import HTTPError
import zipfile


spec = importlib.util.spec_from_file_location("release", Path(__file__).with_name("verify-nuget-release.py"))
release = importlib.util.module_from_spec(spec)
spec.loader.exec_module(release)

VERSION = "1.2.3"
COMMIT = "a" * 40


class VerifyNuGetReleaseTests(unittest.TestCase):
    def setUp(self):
        self.root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.packages = self.root / "nupkgs"
        self.pack_evidence = self.root / "pack-evidence"
        self.release_evidence = self.root / "release-evidence"
        self.output = self.root / "github-output"
        self.packages.mkdir()
        self.pack_evidence.mkdir()
        self.files = {}
        self.feed = {}
        checksums = []
        for package_id in release.PACKAGE_IDS:
            package = self.packages / f"{package_id}.{VERSION}.nupkg"
            package.write_bytes(self.make_zip())
            self.files[package_id] = package
            self.feed[package.name.lower()] = self.make_zip(signed=True)
            checksums.append(f"{hashlib.sha256(package.read_bytes()).hexdigest()}  {package.name}\n")
        (self.pack_evidence / "SHA256SUMS").write_text("".join(checksums))
        (self.pack_evidence / "commit.txt").write_text(COMMIT + "\n")
        self.enterContext(patch.dict(release.os.environ, {
            "RUNNER_TEMP": str(self.root),
            "GITHUB_OUTPUT": str(self.output),
        }))
        self.enterContext(patch.object(release, "urlopen", side_effect=self.fetch))
        self.sleep = self.enterContext(patch.object(release.time, "sleep"))
        self.run_command = self.enterContext(patch.object(release.subprocess, "run"))

    @staticmethod
    def make_zip(content="release", signed=False):
        result = io.BytesIO()
        with zipfile.ZipFile(result, "w") as archive:
            archive.writestr("lib/net8.0/library.dll", content)
            if signed:
                archive.writestr(".signature.p7s", "fixture signature")
        return result.getvalue()

    def fetch(self, url, timeout):
        name = url.rsplit("/", 1)[-1]
        if name not in self.feed:
            raise HTTPError(url, 404, "Not Found", None, None)
        return io.BytesIO(self.feed[name])

    def invoke(self, mode):
        release.main([mode, VERSION, COMMIT, "--packages", str(self.packages),
                      "--pack-evidence", str(self.pack_evidence), "--release-evidence", str(self.release_evidence)])

    def report(self):
        return json.loads((self.release_evidence / "release.json").read_text())

    def test_public_verification_records_provenance(self):
        self.invoke("wait")
        report = self.report()
        self.assertEqual((report["source_sha"], report["version"], report["feed"]),
                         (COMMIT, VERSION, release.NUGET_ORG))
        self.assertEqual(report["outcome"], "passed")
        self.assertEqual(report["clean_consumers"], "passed")
        self.assertEqual(set(report["packages"]), set(self.files))
        for package_id, record in report["packages"].items():
            package = self.files[package_id]
            self.assertEqual(record["ci_sha256"], hashlib.sha256(package.read_bytes()).hexdigest())
            self.assertEqual(record["public_sha256"], hashlib.sha256(self.feed[package.name.lower()]).hexdigest())
            self.assertEqual((record["availability"], record["signature"], record["payload"]),
                             ("available", "passed", "passed"))
        signature_checks = self.run_command.call_args_list[:-1]
        self.assertEqual(len(signature_checks), len(self.files))
        for call in signature_checks:
            self.assertEqual(call.args[0][:3], ["dotnet", "nuget", "verify"])
            self.assertIn("--all", call.args[0])
        self.assertIn("--public-feed", self.run_command.call_args.args[0])
        self.assertFalse((self.root / "nuget-packages-to-push").exists())
        self.assertFalse(self.output.exists())

    def test_propagation_timeout_can_be_retried(self):
        package_id, package = next(iter(self.files.items()))
        name = package.name.lower()
        contents = self.feed.pop(name)
        with self.assertRaisesRegex(ValueError, "have not appeared"):
            self.invoke("wait")
        self.assertGreater(self.sleep.call_count, 0)
        report = self.report()
        self.assertEqual(report["outcome"], "failed")
        self.assertEqual(report["clean_consumers"], "unchecked")
        self.assertEqual(report["packages"][package_id]["availability"], "missing")
        self.assertEqual(self.run_command.call_count, len(self.files) - 1)

        self.feed[name] = contents
        self.invoke("wait")
        self.assertEqual(self.report()["outcome"], "passed")
        self.assertFalse(self.output.exists())

    def test_package_can_appear_during_polling(self):
        package = next(iter(self.files.values()))
        name = package.name.lower()
        contents = self.feed.pop(name)
        self.sleep.side_effect = lambda _: self.feed.update({name: contents})
        self.invoke("wait")
        self.sleep.assert_called_once_with(10)
        self.assertEqual(self.report()["outcome"], "passed")

    def test_only_an_entirely_new_batch_can_be_qualified(self):
        for name in list(self.feed):
            with self.subTest(existing=len(self.feed)):
                with self.assertRaisesRegex(ValueError, "unused across all package IDs"):
                    self.invoke("check")
                self.assertFalse(self.output.exists())
            del self.feed[name]

        self.invoke("check")
        key, value = self.output.read_text().strip().split("=", 1)
        self.assertEqual(key, "qualified")
        self.assertEqual(json.loads(value), {
            path.name: hashlib.sha256(path.read_bytes()).hexdigest() for path in self.files.values()
        })
        self.assertFalse((self.root / "nuget-packages-to-push").exists())

    def test_different_public_payload_blocks_publication(self):
        package = next(iter(self.files.values()))
        self.feed[package.name.lower()] = self.make_zip("different", signed=True)
        with self.assertRaisesRegex(ValueError, "different payload"):
            self.invoke("check")
        self.assertFalse(self.output.exists())

    def test_signature_failure_is_recorded(self):
        self.run_command.side_effect = subprocess.CalledProcessError(1, "dotnet")
        with self.assertRaises(subprocess.CalledProcessError):
            self.invoke("wait")
        report = self.report()
        self.assertEqual(report["outcome"], "failed")
        self.assertEqual(report["packages"][release.PACKAGE_IDS[0]]["signature"], "failed")
        self.assertEqual(report["clean_consumers"], "unchecked")

    def test_consumer_failure_is_recorded(self):
        self.run_command.side_effect = [None] * len(self.files) + [subprocess.CalledProcessError(1, "python3")]
        with self.assertRaises(subprocess.CalledProcessError):
            self.invoke("wait")
        self.assertEqual(self.report()["outcome"], "failed")
        self.assertEqual(self.report()["clean_consumers"], "failed")
