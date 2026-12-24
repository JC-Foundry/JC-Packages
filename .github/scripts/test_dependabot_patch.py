import os
import subprocess
import tempfile
import unittest
from pathlib import Path

from dependabot_patch import git, plan, read, write_commit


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
