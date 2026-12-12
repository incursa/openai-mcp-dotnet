"""Guard the dependency manifest used by the loopback qualification."""
import contextlib
import io
from pathlib import Path
import runpy
import shutil
import tempfile
import unittest
import xml.etree.ElementTree as ET

REFERENCE = runpy.run_path(str(Path(__file__).with_name("check-reference-app.py")))


class ReferenceTests(unittest.TestCase):
    def test_incomplete_plugin_is_rejected(self):
        with tempfile.TemporaryDirectory() as scratch:
            output = Path(scratch)
            plugin = output / "plugin"
            shutil.copytree(REFERENCE["SAMPLE"] / "plugin", plugin)
            check = REFERENCE["check_plugin"]
            check(output)
            for name in ("onboarding", "reference-projects"):
                with self.subTest(name=name):
                    skill = plugin / "skills" / name / "SKILL.md"
                    content = skill.read_bytes()
                    skill.unlink()
                    with self.assertRaises(FileNotFoundError):
                        check(output)
                    skill.write_bytes(b"")
                    with self.assertRaises(RuntimeError):
                        check(output)
                    skill.write_bytes(content)

    def test_exact_packages_required(self):
        libraries = {f"{node.get('Include')}/{node.get('Version')[1:-1]}": {"type": "package"}
                     for node in ET.parse(REFERENCE["ROOT"] / "Directory.Packages.props").iter("PackageVersion")
                     if node.get("Include") in REFERENCE["RELEASED"]}
        check = REFERENCE["check_packages"]
        with contextlib.redirect_stdout(io.StringIO()):
            check(libraries)
            with self.assertRaises(RuntimeError):
                check({**libraries, "Other.Library/1.0.0": {"type": "project"}})
            for name in libraries:
                missing = libraries.copy()
                del missing[name]
                with self.assertRaises(RuntimeError):
                    check(missing)
                with self.assertRaises(RuntimeError):
                    check({**missing, name.partition("/")[0] + "/0.0.0": {"type": "package"}})
                with self.assertRaises(RuntimeError):
                    check({**libraries, name: {"type": "project"}})
