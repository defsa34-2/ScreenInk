"""Collect review material for the pinned upstream Oxipng release, not a legal certification."""
import json
import pathlib
import re
import shutil
import subprocess
import sys

upstream = pathlib.Path(sys.argv[1]).resolve()
destination = pathlib.Path(sys.argv[2]).resolve()
destination.mkdir(parents=True, exist_ok=True)
metadata = json.loads(subprocess.check_output([
    "cargo", "metadata", "--locked", "--format-version", "1",
    "--filter-platform", "i686-pc-windows-msvc",
    "--manifest-path", str(upstream / "Cargo.toml")
], cwd=upstream))
packages = {p["id"]: p for p in metadata["packages"]}
nodes = {n["id"]: n for n in metadata["resolve"]["nodes"]}
root = metadata["resolve"]["root"]
assert packages[root]["name"] == "oxipng" and packages[root]["version"] == "10.2.1"
seen = set()
def visit(identifier):
    if identifier in seen:
        return
    seen.add(identifier)
    for dep in nodes[identifier]["deps"]:
        if any(kind["kind"] != "dev" for kind in dep["dep_kinds"]):
            visit(dep["pkg"])
visit(root)

# Keep source attribution files in their original relative locations,
# including notices for bundled native code (e.g. libdeflate).
inventory = []
for identifier in sorted(seen, key=lambda identifier: (packages[identifier]["name"], packages[identifier]["version"])):
    package = packages[identifier]
    source = pathlib.Path(package["manifest_path"]).parent
    name = package["name"] + "-" + package["version"]
    files = []
    for path in source.rglob("*"):
        if not path.is_file() or path.is_symlink():
            continue
        relative = path.relative_to(source)
        if not re.match(r"(?i)^(licen[cs]e|copying|copyright|notice|unlicense|authors|patents|third[-_ ]party)([._ -]|$)", path.name):
            continue
        target = destination / "crates" / name / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, target)
        files.append(relative.as_posix())
    if package.get("license_file"):
        path = source / package["license_file"]
        if path.is_file():
            target = destination / "crates" / name / path.name
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(path, target)
            files.append(path.name)
    inventory.append({"package": name, "license_expression": package.get("license"),
                      "repository": package.get("repository"), "source": package.get("source"),
                      "notice_files": sorted(set(files)),
                      "review_required": not bool(files)})

(destination / "inventory.json").write_text(json.dumps(inventory, indent=2), encoding="utf-8")
(destination / "REVIEW-REQUIRED.txt").write_text(
    "Generated from Oxipng v10.2.1 Cargo.lock, default features, i686-pc-windows-msvc.\n"
    "Includes build dependencies conservatively. Not an assertion of the binary's exact contents.\n"
    "Review SPDX choices, missing notice files, source/header notices, bundled native code,\n"
    "and exact Rust standard-library/runtime notices from the upstream binary's compiler.\n"
    "Do not include Oxipng in a public package until this review is complete.\n",
    encoding="utf-8")
print(f"Collected notices for {len(inventory)} packages; manual review required.")
