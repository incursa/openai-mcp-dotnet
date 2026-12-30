"""Regression tests for direct dependencies, independent of transitive resolution."""
from copy import deepcopy
from pathlib import Path
import runpy
import unittest

CHECK = runpy.run_path(str(Path(__file__).with_name("check-package-consumer.py")))


class PackageTests(unittest.TestCase):
    def test_dependency_drift(self):
        package_id = "Incursa.Mcp.Extensions.Events.AspNetCore"
        events = {"id": "Incursa.Mcp.Extensions.Events", "version": "1.2.3"}
        package = {
            "version": "1.2.3",
            "packageDependencies": {
                "net8.0": [events, {"id": "ModelContextProtocol", "version": "2.4.1"},
                           {"id": "System.Text.Json", "version": "10.0.16"}],
                "net10.0": [events, {"id": "ModelContextProtocol", "version": "2.5.0"}],
            },
            "frameworkReferences": {target: ["Microsoft.AspNetCore.App"] for target in CHECK["FRAMEWORKS"]},
        }
        check = CHECK["check_direct_dependencies"]
        check(package_id, package)
        for mutate in (
            lambda p: p["packageDependencies"]["net8.0"].pop(),
            lambda p: p["packageDependencies"]["net10.0"][1].update(version="2.4.1"),
            lambda p: p["packageDependencies"]["net10.0"].append({"id": "Unexpected", "version": "1"}),
            lambda p: p["frameworkReferences"].pop("net8.0"),
            lambda p: p["packageDependencies"].pop("net10.0"),
        ):
            changed = deepcopy(package)
            mutate(changed)
            with self.assertRaises(ValueError):
                check(package_id, changed)
