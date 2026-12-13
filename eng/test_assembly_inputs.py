"""Exercise unsigned library inventory and restore checks without signing or network access."""
import copy
from pathlib import Path
import runpy
import tempfile
import unittest
from zipfile import ZipFile

CHECK = runpy.run_path(str(Path(__file__).with_name("check-package-consumer.py")))
IDS = sorted(CHECK["PACKAGE_IDS"])
VERSION = "1.2.3"


class AssemblyInputsTests(unittest.TestCase):
    def setUp(self):
        scratch = tempfile.TemporaryDirectory()
        self.addCleanup(scratch.cleanup)
        self.root = Path(scratch.name)
        self.batch = self.root / "nupkgs"
        self.batch.mkdir()
        self.packages = {identity: {"version": VERSION} for identity in IDS}
        for identity in IDS:
            self.pack(identity)

    def pack(self, identity, change=None):
        project = self.root / "src" / identity
        sources = {"LICENSE": self.root / "LICENSE", "NOTICE.md": self.root / "NOTICE.md",
                   "icon.png": self.root / "NuGet/icon.png", "README.md": project / "README.md"}
        for framework in ("net8.0", "net10.0"):
            for extension in ("dll", "xml"):
                name = f"{identity}.{extension}"
                sources[f"lib/{framework}/{name}"] = project / "bin/Release" / framework / name
        files = {"[Content_Types].xml": b"types", "_rels/.rels": b"relations",
                 "package/services/metadata/core-properties/nuget.psmdcp": b"properties",
                 f"{identity}.nuspec": (f"<package><metadata><id>{identity}</id><version>{VERSION}</version>"
                                        "<authors>Incursa</authors></metadata></package>").encode()}
        for name, source in sources.items():
            source.parent.mkdir(exist_ok=True, parents=True)
            files[name] = name.encode()
            source.write_bytes(files[name])
        if change:
            change(files)
        with ZipFile(self.batch / f"{identity}.{VERSION}.nupkg", "w") as archive:
            for name, data in files.items():
                archive.writestr(name, data)

    def verify(self):
        return CHECK["check_build_outputs"](self.batch, self.packages, VERSION, self.root)

    def test_all_six_inputs(self):
        result = self.verify()
        self.assertEqual([row["project"] for row in result], [f"src/{i}/{i}.csproj" for i in IDS])
        self.assertEqual(len({digest for row in result for digest in row["assemblies"].values()}), 6)

    def test_invalid_inventory_or_swapped_content(self):
        identity = IDS[0]
        member = f"lib/net8.0/{identity}.dll"
        for change in (
            lambda files: files.pop(member),
            lambda files: files.update({member: files[member.replace("net8", "net10")]}),
            lambda files: files.update({member.upper(): files[member]}),
            lambda files: files.update({"tools/extra.dll": b"extra"}),
            lambda files: files.update({".signature.p7s": b"package only"}),
            lambda files: files.update({"README.md": b"changed"}),
            lambda files: files.update({identity + ".nuspec": files[identity + ".nuspec"].replace(b"Incursa</", b"Other</")}),
        ):
            with self.subTest(change=change):
                self.pack(identity, change)
                with self.assertRaises(ValueError):
                    self.verify()

    def test_wrong_version_partial_or_extra_batch(self):
        with self.assertRaises(ValueError):
            CHECK["check_build_outputs"](self.batch, self.packages, "2.0.0", self.root)
        self.packages[IDS[0]]["version"] = "2.0.0"
        with self.assertRaises(ValueError):
            self.verify()
        self.packages[IDS[0]]["version"] = VERSION
        extra = self.batch / "extra.zip"
        extra.touch()
        with self.assertRaises(ValueError):
            self.verify()
        extra.unlink()
        next(self.batch.iterdir()).unlink()
        with self.assertRaises(ValueError):
            self.verify()

    def test_restored_dll_and_selected_asset_must_match_archive(self):
        identity = IDS[0]
        key = f"{identity}/{VERSION}"
        member = f"lib/net8.0/{identity}.dll"
        assets = {"targets": {"net8.0": {key: {"compile": {member: {}}}}}, "libraries": {key: {"path": "restored"}}}
        restored = self.root / "restored" / member
        restored.parent.mkdir(parents=True)
        restored.write_bytes(member.encode())
        args = (self.root, self.batch / f"{identity}.{VERSION}.nupkg", identity, VERSION, "net8.0")
        check = CHECK["check_compile_asset"]
        check(assets, *args)
        wrong = copy.deepcopy(assets)
        wrong["targets"]["net8.0"][key]["compile"] = {"ref/net8.0/other.dll": {}}
        with self.assertRaises(ValueError):
            check(wrong, *args)
        restored.write_bytes(b"changed")
        with self.assertRaises(ValueError):
            check(assets, *args)
