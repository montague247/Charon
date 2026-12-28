#!/usr/bin/env bash
#  _____ _                           
# /  __ \ |                          
# | /  \/ |__   __ _ _ __ ___  _ __  
# | |   | '_ \ / _` | '__/ _ \| '_ \ 
# | \__/\ | | | (_| | | | (_) | | | |
#  \____/_| |_|\__,_|_|  \___/|_| |_|
#
# Copyright (c) Dirk Helbig. All rights reserved.
#

# Stop script on NZEC
set -e
# Stop script if unbound variable found (use ${var:-} if intentional)
set -u
# By default cmd1 | cmd2 returns exit code of cmd2 regardless of cmd1 success
# This is causing it to fail
set -o pipefail

scriptdir=$(cd "$(dirname "$0")" && pwd)
cd "$scriptdir"

usage() {
    cat <<EOF
Usage: $(basename "$0") [options] [new-version]

Prepares and pushes a new SemVer release for Charon (global or per-project):
  1. Verifies a clean Git working tree and syncs tags from origin
  2. Displays the current version (global version.json or project override) and prompts for the new version
  3. Updates version.json (or <Project>.csproj <ProjectVersion> / frontend package manifests) and commits it
  4. Creates an annotated Git tag (v<version> or <Project>/v<version>) and pushes branch + tag to origin

Options:
  -p, --project <name>  Release a specific project (e.g. Charon.Core or frontend)
  -y, --yes             Skip confirmation prompt
  -h, --help            Show this help message
EOF
}

auto_confirm=false
project_name=""
input_version=""

while [[ $# -gt 0 ]]; do
    case "$1" in
        -p|--project)
            if [[ $# -lt 2 ]]; then
                echo "Error: Option '$1' requires a project name." >&2
                exit 1
            fi
            project_name="$2"
            shift 2
            ;;
        -y|--yes)
            auto_confirm=true
            shift
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        -*)
            echo "Error: Unknown option '$1'" >&2
            usage >&2
            exit 1
            ;;
        *)
            if [[ -n "$input_version" ]]; then
                echo "Error: Unexpected argument '$1'" >&2
                usage >&2
                exit 1
            fi
            input_version="$1"
            shift
            ;;
    esac
done

for cmd in git python3; do
    if ! command -v "$cmd" >/dev/null 2>&1; then
        echo "Error: Required command '$cmd' is not installed." >&2
        exit 1
    fi
done

if ! git rev-parse --git-dir >/dev/null 2>&1; then
    echo "Error: Must be run inside a Git repository." >&2
    exit 1
fi

if [[ ! -f version.json ]]; then
    echo "Error: version.json not found in $scriptdir." >&2
    exit 1
fi

if [[ -n "$project_name" ]]; then
    if [[ "$project_name" == "frontend" ]]; then
        if [[ ! -f frontend/package.json ]]; then
            echo "Error: 'frontend/package.json' not found." >&2
            exit 1
        fi
    elif [[ ! -f "src/${project_name}/${project_name}.csproj" ]]; then
        echo "Error: Project 'src/${project_name}/${project_name}.csproj' not found." >&2
        exit 1
    fi
fi

if [[ -n "$(git status --porcelain)" ]]; then
    echo "Error: Git working tree is not clean. Please commit or stash your changes first." >&2
    git status --short >&2
    exit 1
fi

current_branch="$(git branch --show-current)"
if [[ -z "$current_branch" ]]; then
    echo "Error: Detached HEAD is not supported. Please checkout a branch (e.g. main)." >&2
    exit 1
fi

if [[ "$current_branch" != "main" ]]; then
    echo "Warning: You are on branch '$current_branch' (recommended release branch is 'main')."
    if [[ "$auto_confirm" != true ]]; then
        read -r -p "Continue on '$current_branch'? [y/N] " branch_reply
        if [[ ! "$branch_reply" =~ ^[Yy]$ ]]; then
            echo "Aborted."
            exit 1
        fi
    fi
fi

echo "Fetching latest tags from origin..."
git fetch origin --tags

global_version="$(python3 -c "import json; print(json.load(open('version.json'))['version'])")"
short_sha="$(git rev-parse --short=10 HEAD)"

if [[ "$project_name" == "frontend" ]]; then
    proj_version_json="frontend/version.json"
    if [[ -f "$proj_version_json" ]]; then
        version_source="project_json"
        current_version="$(python3 -c "import json; print(json.load(open('$proj_version_json'))['version'])")"
    else
        version_source="global"
        current_version="$global_version"
    fi
    tag_prefix="frontend/v"
    latest_tag="$(git tag -l "frontend/v*" --sort=-v:refname | head -n 1 || true)"
elif [[ -n "$project_name" ]]; then
    csproj_path="src/${project_name}/${project_name}.csproj"
    proj_version_json="src/${project_name}/version.json"
    read -r version_source current_version < <(python3 - "$csproj_path" "$proj_version_json" "$global_version" <<'PY'
import json
import os
import sys
import xml.etree.ElementTree as ET

csproj_path, proj_version_json, global_version = sys.argv[1], sys.argv[2], sys.argv[3]

tree = ET.parse(csproj_path)
pv = tree.findtext(".//ProjectVersion")
if pv and pv.strip():
    print(f"csproj {pv.strip()}")
    sys.exit(0)

if os.path.isfile(proj_version_json):
    with open(proj_version_json, "r", encoding="utf-8") as f:
        ver = json.load(f).get("version", "").strip()
    if ver:
        print(f"project_json {ver}")
        sys.exit(0)

print(f"global {global_version}")
PY
)
    tag_prefix="${project_name}/v"
    latest_tag="$(git tag -l "${project_name}/v*" --sort=-v:refname | head -n 1 || true)"
else
    version_source="global"
    current_version="$global_version"
    tag_prefix="v"
    latest_tag="$(git tag -l 'v*' --sort=-v:refname | head -n 1 || true)"
fi

echo ""
echo "Current branch:  $current_branch ($short_sha)"
if [[ -n "$project_name" ]]; then
    echo "Target project:  $project_name"
    case "$version_source" in
        csproj)       echo "Current version: $current_version (from $csproj_path <ProjectVersion>)" ;;
        project_json) echo "Current version: $current_version (from $proj_version_json)" ;;
        global)       echo "Current version: $current_version (inherited from global version.json)" ;;
    esac
else
    echo "Target scope:    global repository"
    echo "Current version: $current_version (from version.json)"
fi
if [[ -n "$latest_tag" ]]; then
    echo "Latest Git tag:  $latest_tag"
else
    echo "Latest Git tag:  none"
fi
echo ""

suggested_version="$current_version"
if git rev-parse -q --verify "refs/tags/${tag_prefix}${current_version}" >/dev/null 2>&1 && [[ "$current_version" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)$ ]]; then
    major="${BASH_REMATCH[1]}"
    minor="${BASH_REMATCH[2]}"
    patch="${BASH_REMATCH[3]}"
    suggested_version="${major}.${minor}.$((patch + 1))"
    echo "Suggested next versions:"
    echo "  Patch: $suggested_version"
    echo "  Minor: ${major}.$((minor + 1)).0"
    echo "  Major: $((major + 1)).0.0"
    echo ""
fi

if [[ -n "$input_version" ]]; then
    new_version="$input_version"
else
    read -r -p "Enter new version (without 'v' prefix) [$suggested_version]: " new_version
    if [[ -z "$new_version" ]]; then
        new_version="$suggested_version"
    fi
fi

# Strip accidental leading 'v'
new_version="${new_version#v}"

semver_regex='^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-((0|[1-9][0-9]*|[0-9]*[a-zA-Z-][0-9a-zA-Z-]*)(\.(0|[1-9][0-9]*|[0-9]*[a-zA-Z-][0-9a-zA-Z-]*))*))?$'
if [[ ! "$new_version" =~ $semver_regex ]]; then
    echo "Error: '$new_version' is not a valid SemVer 2.0 version (expected MAJOR.MINOR.PATCH[-PRERELEASE], e.g. 1.0.1 or 1.1.0-rc.1)." >&2
    exit 1
fi

tag_name="${tag_prefix}${new_version}"

if git rev-parse -q --verify "refs/tags/${tag_name}" >/dev/null 2>&1; then
    echo "Error: Git tag '${tag_name}' already exists locally." >&2
    exit 1
fi

if [[ -n "$(git ls-remote --tags origin "refs/tags/${tag_name}")" ]]; then
    echo "Error: Git tag '${tag_name}' already exists on origin." >&2
    exit 1
fi

needs_version_update=false
if [[ "$new_version" != "$current_version" ]]; then
    needs_version_update=true
fi

sync_frontend_manifests=false
if [[ "$project_name" == "frontend" && "$needs_version_update" == true ]]; then
    sync_frontend_manifests=true
elif [[ -z "$project_name" && ! -f frontend/version.json && "$needs_version_update" == true ]]; then
    sync_frontend_manifests=true
fi

echo ""
echo "Release plan:"
if [[ "$needs_version_update" == false ]]; then
    echo "  - version file: keep $current_version"
elif [[ -n "$project_name" && "$version_source" == "csproj" ]]; then
    echo "  - $csproj_path: <ProjectVersion>$current_version</ProjectVersion> -> <ProjectVersion>$new_version</ProjectVersion> (commit to '$current_branch')"
elif [[ -n "$project_name" ]]; then
    echo "  - $proj_version_json: $current_version -> $new_version (commit to '$current_branch')"
else
    echo "  - version.json: $current_version -> $new_version (commit to '$current_branch')"
fi
if [[ "$sync_frontend_manifests" == true ]]; then
    echo "  - frontend:     sync frontend/package.json and package-lock.json -> $new_version"
fi
echo "  - Git tag:      $tag_name"
echo "  - Push:         origin '$current_branch' and tag '$tag_name'"
echo ""

if [[ "$auto_confirm" != true ]]; then
    read -r -p "Proceed with release ${tag_name}? [y/N] " confirm_reply
    if [[ ! "$confirm_reply" =~ ^[Yy]$ ]]; then
        echo "Aborted."
        exit 1
    fi
fi

update_frontend_manifests() {
    python3 - "$1" <<'PY'
import json
import os
import sys

new_version = sys.argv[1]

pkg_path = "frontend/package.json"
if os.path.isfile(pkg_path):
    with open(pkg_path, "r", encoding="utf-8") as f:
        pkg = json.load(f)
    pkg["version"] = new_version
    with open(pkg_path, "w", encoding="utf-8") as f:
        json.dump(pkg, f, indent=2)
        f.write("\n")

lock_path = "frontend/package-lock.json"
if os.path.isfile(lock_path):
    with open(lock_path, "r", encoding="utf-8") as f:
        lock = json.load(f)
    lock["version"] = new_version
    if isinstance(lock.get("packages"), dict) and "" in lock["packages"]:
        lock["packages"][""]["version"] = new_version
    with open(lock_path, "w", encoding="utf-8") as f:
        json.dump(lock, f, indent=2)
        f.write("\n")
PY
}

if [[ "$needs_version_update" == true ]]; then
    if [[ -n "$project_name" && "$version_source" == "csproj" ]]; then
        python3 - "$csproj_path" "$new_version" <<'PY'
import re
import sys

csproj_path, new_version = sys.argv[1], sys.argv[2]
with open(csproj_path, "r", encoding="utf-8") as f:
    content = f.read()

updated, count = re.subn(
    r"(<ProjectVersion>)(.*?)(</ProjectVersion>)",
    rf"\g<1>{new_version}\g<3>",
    content,
    count=1,
)
if count != 1:
    raise SystemExit(f"Could not update <ProjectVersion> in {csproj_path}")

with open(csproj_path, "w", encoding="utf-8") as f:
    f.write(updated)
PY
        git add "$csproj_path"
        git commit -m "chore(release): bump ${project_name} version to ${new_version}"
    elif [[ -n "$project_name" ]]; then
        python3 - "$proj_version_json" "$new_version" <<'PY'
import json
import os
import sys

path, new_version = sys.argv[1], sys.argv[2]
if os.path.isfile(path):
    with open(path, "r", encoding="utf-8") as f:
        data = json.load(f)
else:
    data = {"inherit": True}

data["version"] = new_version

with open(path, "w", encoding="utf-8") as f:
    json.dump(data, f, indent=2)
    f.write("\n")
PY
        git add "$proj_version_json"
        if [[ "$sync_frontend_manifests" == true ]]; then
            update_frontend_manifests "$new_version"
            git add frontend/package.json frontend/package-lock.json
        fi
        git commit -m "chore(release): bump ${project_name} version to ${new_version}"
    else
        python3 - "$new_version" <<'PY'
import json
import sys

new_version = sys.argv[1]
with open("version.json", "r", encoding="utf-8") as f:
    data = json.load(f)

data["version"] = new_version

with open("version.json", "w", encoding="utf-8") as f:
    json.dump(data, f, indent=2)
    f.write("\n")
PY
        git add version.json
        if [[ "$sync_frontend_manifests" == true ]]; then
            update_frontend_manifests "$new_version"
            git add frontend/package.json frontend/package-lock.json
        fi
        git commit -m "chore(release): bump version to ${new_version}"
    fi
fi

git push origin "$current_branch"
git tag -a "$tag_name" -m "Release ${tag_name}"
git push origin "$tag_name"

final_sha="$(git rev-parse --short=10 HEAD)"
echo ""
echo "Release ${tag_name} (${new_version}+build.0.${final_sha}) pushed successfully!"
echo "GitHub Actions release workflow: https://github.com/montague247/Charon/actions/workflows/release.yml"
