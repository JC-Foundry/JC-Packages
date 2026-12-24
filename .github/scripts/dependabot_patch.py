"""Plan from Git objects only. Never check out or execute the PR in the writer job."""
import json
import os
import re
import subprocess
from pathlib import Path
from xml.etree import ElementTree as ET

CENTRAL = "Directory.Packages.props"


def git(*args, data=None):
    return subprocess.check_output(["git", *args], input=data)


def read(ref, path):
    return git("show", f"{ref}:{path}")


def dependencies(ref):
    result = {}
    for node in ET.fromstring(read(ref, CENTRAL)).iter("PackageVersion"):
        result.setdefault(node.attrib["Include"].lower(), []).append(node.attrib["Version"])
    return result


def version(project):
    value = project.findtext("PropertyGroup/PackageVersion") or project.findtext("PropertyGroup/Version")
    if not value or not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", value):
        raise ValueError("Expected a stable, explicit package version")
    return tuple(map(int, value.split(".")))


def plan(master, head):
    base = git("merge-base", master, head).decode().strip()
    paths = git("diff", "--name-only", "-z", base, head).decode().split("\0")[:-1]
    if any(p != CENTRAL and not re.fullmatch(r"[\w.-]+/[\w.-]+\.csproj", p) for p in paths):
        raise ValueError("Unexpected files in NuGet PR. Review manually.")
    before, after = dependencies(base), dependencies(head)
    changed = {k for k in before.keys() | after.keys() if before.get(k) != after.get(k)}
    edits = {}
    projects = git("ls-tree", "-r", "--name-only", "-z", head).decode().split("\0")
    for path in sorted(p for p in projects if p.endswith(".csproj")):
        raw = read(head, path)
        project = ET.fromstring(raw)
        if not project.findtext("PropertyGroup/PackageId") or project.findtext("PropertyGroup/IsPackable") == "false":
            continue
        refs = {n.get("Include", "").lower() for n in project.iter("PackageReference")}
        if path not in paths and not refs.intersection(changed):
            continue
        old = version(ET.fromstring(read(base, path)))
        current = version(ET.fromstring(read(master, path)))
        proposed = version(project)
        if current != old:
            raise ValueError(f"{path} changed on master. Update the PR branch first.")
        if proposed > current:
            print(f"{path} already bumped")
            continue
        if proposed < current:
            raise ValueError(f"{path} would downgrade the package")
        major, minor, patch = current
        new = f"{major}.{minor}.{patch + 1}"
        tag = "PackageVersion" if project.findtext("PropertyGroup/PackageVersion") else "Version"
        previous = ".".join(map(str, current))
        needle = f"<{tag}>{previous}</{tag}>".encode()
        if raw.count(needle) != 1:
            raise ValueError(f"Ambiguous version in {path}")
        updated = raw.replace(needle, f"<{tag}>{new}</{tag}>".encode())
        if version(ET.fromstring(updated)) != (major, minor, patch + 1):
            raise ValueError(f"Could not safely edit {path}")
        edits[path] = updated
        print(f"{path}: {previous} -> {new}")
    return edits


def write_commit(head, edits):
    if not edits:
        return head
    git("read-tree", head)
    for path, data in edits.items():
        blob = git("hash-object", "-w", "--stdin", data=data).decode().strip()
        git("update-index", "--cacheinfo", "100644", blob, path)
    tree = git("write-tree").decode().strip()
    return git("-c", "user.name=github-actions[bot]", "-c",
               "user.email=41898282+github-actions[bot]@users.noreply.github.com",
               "commit-tree", tree, "-p", head, "-m",
               "chore: bump affected NuGet package patches").decode().strip()


def main():
    repo = "JC-Foundry/JC-Packages"
    if os.environ.get("PR_NUMBER"):
        number = int(os.environ["PR_NUMBER"])
        pr = json.loads(subprocess.check_output(["gh", "api", f"repos/{repo}/pulls/{number}"]))
    else:
        branch = os.environ["RUN_BRANCH"]
        if not branch.startswith("dependabot/nuget/"):
            raise ValueError("Unexpected source branch")
        pulls = json.loads(subprocess.check_output([
            "gh", "api", "--method", "GET", f"repos/{repo}/pulls",
            "-f", f"head=JC-Foundry:{branch}", "-f", "base=master", "-f", "state=open",
        ]))
        if len(pulls) != 1 or pulls[0]["head"]["ref"] != branch or pulls[0]["head"]["sha"] != os.environ["RUN_SHA"]:
            print("No matching open PR at the checked commit. Skipping stale run.")
            return
        pr = pulls[0]
    head = pr["head"]["sha"]
    branch = pr["head"]["ref"]
    if not (pr["state"] == "open" and pr["user"]["id"] == 49699333
            and pr["user"]["login"] == "dependabot[bot]" and pr["base"]["ref"] == "master"
            and pr["head"]["repo"]["full_name"] == repo and branch.startswith("dependabot/nuget/")):
        raise ValueError("Expected an open, same-repository Dependabot NuGet PR to master")
    git("fetch", "--no-tags", "origin", f"refs/heads/{branch}")
    if git("rev-parse", "FETCH_HEAD").decode().strip() != head:
        raise ValueError("PR changed during preparation")
    workflow = ".github/workflows/validate-nuget.yml"
    if git("diff", "--name-only", "HEAD", head, "--", workflow):
        raise ValueError("Update the PR branch from master to pick up the validation workflow")
    edits = plan("HEAD", head)
    os.environ["GIT_INDEX_FILE"] = str(Path(os.environ["RUNNER_TEMP"]) / "patch.index")
    result = write_commit(head, edits)
    if result != head:
        git("push", "origin", f"{result}:refs/heads/{branch}")
    # Token pushes do not start normal CI. Run in the PR branch context, away from master.
    subprocess.run(["gh", "workflow", "run", "validate-nuget.yml", "--repo", repo,
                    "--ref", branch, "-f", f"sha={result}"], check=True)


if __name__ == "__main__":
    main()
