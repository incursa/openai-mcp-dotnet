"""Exercise candidate construction and readback without GitHub or a signing service."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import runpy
import tempfile
import unittest
from unittest.mock import patch
from zipfile import ZipFile

SIGNING = Path(__file__).resolve().parents[1] / ".github/signing"
PROFILE = json.loads((SIGNING / "producer-profile.json").read_bytes())
PREPARE = runpy.run_path(str(SIGNING / "prepare-nuget.py"))
BATCH = runpy.run_path(str(SIGNING / "producer_batch_guard.py"))
REPO = PROFILE["repository"]
REPO_ID = PROFILE["repository_id"]
BINDING = "588fa26f7adbc61ec4b560cb2b893be1a195af480b8ef95ea3780ea9190c3a79"
MANIFEST = "release-manifest.json"


def archive(files):
    result = io.BytesIO()
    with ZipFile(result, "w") as bundle:
        for name, data in files.items():
            bundle.writestr(name, data)
    return result.getvalue()


def sha(data):
    return hashlib.sha256(data).hexdigest()


class BatchTests(unittest.TestCase):
    package_dir = None
    version = "1.2.3"
    commit = "a" * 40

    def packages(self):
        if self.package_dir is not None:
            return {path.name: path.read_bytes() for path in self.package_dir.iterdir()}
        files = {}
        for package in PROFILE["packages"]:
            identity = package["id"]
            spec = (f"<package><metadata><id>{identity}</id>"
                    f"<version>{self.version}</version>"
                    f'<repository type="git" url="https://github.com/{REPO}" commit="{self.commit}"/>'
                    "</metadata></package>")
            files[f"{identity}.{self.version}.nupkg"] = archive({
                f"{identity}.nuspec": spec,
                **{member["path"]: member["framework"] for member in package["members"]},
            })
        return files

    def setUp(self):
        self.files = self.packages()
        self.env = dict(
            GITHUB_REPOSITORY=REPO, GITHUB_REPOSITORY_ID=str(REPO_ID), GITHUB_SHA=self.commit,
            GITHUB_EVENT_NAME="workflow_dispatch", GITHUB_RUN_ATTEMPT="1", GITHUB_RUN_ID="123",
            GITHUB_WORKFLOW_REF=f"{REPO}/{PROFILE['workflow']}@refs/heads/main", GITHUB_WORKFLOW_SHA=self.commit,
            GITHUB_REF="refs/heads/main", GITHUB_REF_PROTECTED="true", SOURCE_ARTIFACT="456",
            SIGNED_ONLY="true", SIGN_ONLY="true", PROMOTION="false", REQUESTED_VERSION=self.version,
            QUALIFIED=json.dumps({name: sha(data) for name, data in self.files.items()}),
            PROFILE="nuget-packages", BUILD_ARTIFACT="nuget-packages",
        )
        self.event = {
            "repository": dict(full_name=REPO, id=REPO_ID, private=False, fork=False, default_branch="main"),
            "inputs": dict(package_version=self.version, sign_only="true", request_signed_promotion="false"),
        }

    def record(self, name, payload):
        return dict(id=456, name=name, expired=False, size_in_bytes=len(payload), digest="sha256:" + sha(payload),
                    workflow_run=dict(id=123, head_sha=self.commit, head_branch="main",
                                      repository_id=REPO_ID, head_repository_id=REPO_ID))

    def prepare(self):
        root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        data = archive(self.files)
        record = self.record("nuget-packages", data)

        def download(command, *, stdout, check):
            self.assertEqual(command, ["gh", "api", f"repos/{REPO}/actions/artifacts/456/zip"])
            stdout.write(data)

        listing = json.dumps(dict(total_count=1, artifacts=[record]))
        with (patch.dict(PREPARE["ENV"], self.env | dict(RUNNER_TEMP=str(root)), clear=True),
              patch("subprocess.check_output", return_value=listing), patch("subprocess.run", download)):
            try:
                PREPARE["main"]()
            except ValueError:
                self.assertFalse((root / "candidate").exists())
                raise
        return {path.name: path.read_bytes() for path in (root / "candidate").iterdir()}

    def readback(self, files, **changes):
        data = archive(files)
        record = self.record("candidate-nuget-123-1", data) | changes
        endpoint = f"repos/{REPO}/actions/artifacts/456"
        responses = {endpoint: json.dumps(record), endpoint + "/zip": data}
        with patch.object(BATCH["guard"], "api", side_effect=responses.__getitem__):
            return BATCH["candidate"](PROFILE, self.event, self.env | dict(SOURCE_DIGEST=sha(data)))

    def test_sign_only_is_not_a_promotion(self):
        files = self.prepare()
        self.assertEqual(self.readback(files), dict(mode="sign-only", destination="sign-only",
                                                    version=self.version, profile=BINDING))
        self.assertEqual(json.loads(files.pop(MANIFEST))["artifactMetadata"], {})
        self.assertEqual(files, self.files)
        self.event["inputs"].update(sign_only="false", request_signed_promotion="true")
        with self.assertRaises(ValueError):
            self.readback(self.prepare())
        self.env.update(SIGN_ONLY="false", PROMOTION="true")
        self.assertEqual(self.readback(self.prepare()), dict(mode="request-signed-promotion", destination="public",
                                                            version=self.version, profile=BINDING))

    def test_unqualified_bytes_or_intent_cannot_enter_the_batch(self):
        for change in (dict(SIGNED_ONLY="false"), dict(PROMOTION="true"), dict(SIGN_ONLY="false"),
                       dict(GITHUB_SHA="0" * 40), dict(GITHUB_REPOSITORY="unrelated/repository"),
                       dict(REQUESTED_VERSION="1.0.0-beta"), dict(QUALIFIED="{}")):
            with self.subTest(change=change), patch.dict(self.env, change), self.assertRaises(ValueError):
                self.prepare()
        self.files[next(iter(self.files))] += b"changed"
        with self.assertRaisesRegex(ValueError, "qualified batch"):
            self.prepare()

    def test_already_signed_inputs_are_rejected_even_with_matching_evidence(self):
        for name, payload in self.files.items():
            with ZipFile(io.BytesIO(payload)) as bundle:
                data = archive({n: bundle.read(n) for n in bundle.namelist()} | {".signature.p7s": b"fixture"})
            hashes = json.loads(self.env["QUALIFIED"]) | {name: sha(data)}
            with (self.subTest(package=name), patch.dict(self.files, {name: data}),
                  patch.dict(self.env, QUALIFIED=json.dumps(hashes)), self.assertRaisesRegex(ValueError, "signed")):
                self.prepare()

    def test_stale_or_unrelated_artifact_fails(self):
        files = self.prepare()
        for change in (dict(expired=True), dict(id=457), dict(name="candidate-nuget-123-2"),
                       dict(digest="sha256:" + "0" * 64), dict(size_in_bytes=1)):
            with self.subTest(change=change), self.assertRaises(ValueError):
                self.readback(files, **change)
        for change in (dict(GITHUB_WORKFLOW_SHA="b" * 40), dict(GITHUB_REF_PROTECTED="false"),
                       dict(GITHUB_RUN_ATTEMPT="2"), dict(SIGNED_ONLY="false")):
            with self.subTest(change=change), patch.dict(self.env, change), self.assertRaises(ValueError):
                self.readback(files)

    def test_modified_ownership_is_not_a_supported_batch(self):
        with self.assertRaisesRegex(ValueError, "ownership"):
            BATCH["candidate"](PROFILE | {"packages": PROFILE["packages"][:-1]}, self.event, self.env)

    def test_incomplete_or_substituted_candidate_fails_even_with_new_zip_digest(self):
        files = self.prepare()
        for name in self.files:
            with self.subTest(missing=name), self.assertRaises(ValueError):
                self.readback({key: value for key, value in files.items() if key != name})
            with self.subTest(replaced=name), self.assertRaises(ValueError):
                self.readback(files | {name: b"other bytes"})

    def test_all_six_members_are_required_even_with_recomputed_package_hashes(self):
        files = self.prepare()
        for package in PROFILE["packages"]:
            name = f"{package['id']}.{self.version}.nupkg"
            with ZipFile(io.BytesIO(files[name])) as bundle:
                for member in package["members"]:
                    data = archive({n: bundle.read(n) for n in bundle.namelist() if n != member["path"]})
                    manifest = json.loads(files[MANIFEST])
                    item, = [i for i in manifest["artifacts"] if i["file"] == name]
                    item["sha256"] = sha(data)
                    with self.subTest(member=member["path"]), self.assertRaisesRegex(ValueError, "assembly"):
                        self.readback(files | {name: data, MANIFEST: json.dumps(manifest)})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("packages", type=Path)
    parser.add_argument("version")
    parser.add_argument("commit")
    args = parser.parse_args()
    BatchTests.package_dir = args.packages
    BatchTests.version = args.version
    BatchTests.commit = args.commit
    unittest.main(argv=[__file__])
