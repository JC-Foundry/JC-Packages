import json
import os
from unittest.mock import patch
import subprocess
import tempfile
import unittest
from pathlib import Path

from dependabot_patch import git, main, plan, read, write_commit


class PatchTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.addCleanup(os.chdir, os.getcwd())
        os.chdir(tmp.name)
        subprocess.run(["git", "init", "-q", "-b", "master"], check=True)
        git("config", "user.name", "Test")
        git("config", "user.email", "test@example.org")
        self.central = Path("Directory.Packages.props")
        self.central.write_text('<Project><ItemGroup><PackageVersion Include="Dep" Version="1.0.0"/></ItemGroup></Project>')
        for name, ref in [("A", "Dep"), ("B", "Other"), ("C", "Other")]:
            Path(name).mkdir()
            Path(name, name + ".csproj").write_bytes(
                f'\ufeff<Project><PropertyGroup><PackageId>{name}</PackageId>\r\n'
                f'<Version>8.1.9</Version></PropertyGroup><ItemGroup>'
                f'<PackageReference Include="{ref}"/></ItemGroup></Project>'.encode())
        self.commit()
        git("switch", "-qc", "deps")
        self.central.write_text(self.central.read_text().replace("1.0.0", "1.1.0"))
        self.b = Path("B/B.csproj")
        self.b.write_bytes(self.b.read_bytes().replace(b"Other", b"Dep"))
        self.commit()

    def commit(self):
        git("add", ".")
        git("commit", "-qm", "fixture")

    def test_workflow_run(self):
        branch = "dependabot/nuget/example"
        repo = "JC-Foundry/JC-Packages"
        head = git("rev-parse", "deps").decode().strip()
        pr = {"state": "open", "user": {"id": 49699333, "login": "dependabot[bot]"},
              "base": {"ref": "master"}, "head": {"repo": {"full_name": repo}, "sha": head, "ref": branch}}
        git("remote", "add", "origin", ".")
        git("branch", branch, head)
        git("switch", "-q", "master")
        original = subprocess.check_output

        def api(args, **kwargs):
            if args[0] == "gh":
                return json.dumps([pr]).encode()
            return original(args, **kwargs)

        def dispatch(args, **kwargs):
            if args[0] == "gh":
                calls.append(args)
                return
            return run(args, **kwargs)

        calls = []
        run = subprocess.run
        with patch.dict(os.environ, PR_NUMBER="", RUN_BRANCH=branch, RUN_SHA="stale",
                        RUNNER_TEMP=os.getcwd()), patch.object(subprocess, "check_output", api), patch.object(
                            subprocess, "run", dispatch):
            main()
            self.assertFalse(calls)
            os.environ["RUN_SHA"] = head
            pr["user"]["id"] = 1
            with self.assertRaisesRegex(ValueError, "Dependabot"):
                main()
            pr["user"]["id"] = 49699333
            main()
            result = git("rev-parse", branch).decode().strip()
            self.assertNotEqual(head, result)
            self.assertEqual(calls[0][-1], f"sha={result}")
            self.assertEqual(plan("master", result), {})

    def test_grouped_and_repeat(self):
        edits = plan("master", "deps")
        self.assertEqual(set(edits), {"A/A.csproj", "B/B.csproj"})
        for path, data in edits.items():
            self.assertEqual(data, read("deps", path).replace(b"8.1.9", b"8.1.10"))
        head = write_commit("deps", edits)
        self.assertEqual(plan("master", head), {})
        self.assertEqual(write_commit(head, {}), head)

    def test_manual_bump(self):
        self.b.write_bytes(self.b.read_bytes().replace(b"8.1.9", b"8.2.0"))
        self.commit()
        self.assertEqual(set(plan("master", "deps")), {"A/A.csproj"})

    def test_stale(self):
        git("switch", "-q", "master")
        self.b.write_bytes(self.b.read_bytes().replace(b"8.1.9", b"8.1.10"))
        self.commit()
        with self.assertRaisesRegex(ValueError, "Update"):
            plan("master", "deps")

    def test_unexpected_file(self):
        Path("extra.sh").touch()
        self.commit()
        with self.assertRaisesRegex(ValueError, "Unexpected"):
            plan("master", "deps")


if __name__ == "__main__":
    unittest.main()
