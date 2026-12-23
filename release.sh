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

Prepares and pushes a new SemVer release for Charon:
  1. Verifies a clean Git working tree and syncs tags from origin
  2. Displays the current version from version.json and prompts for the new version
  3. Updates version.json (if changed) and commits it to the current branch
  4. Creates an annotated Git tag (v<version>) and pushes branch + tag to origin

Options:
  -y, --yes     Skip confirmation prompt
  -h, --help    Show this help message
EOF
}

auto_confirm=false
input_version=""

while [[ $# -gt 0 ]]; do
    case "$1" in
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

current_version="$(python3 -c "import json; print(json.load(open('version.json'))['version'])")"
latest_tag="$(git tag -l 'v*' --sort=-v:refname | head -n 1 || true)"
short_sha="$(git rev-parse --short=10 HEAD)"

echo ""
echo "Current branch:  $current_branch ($short_sha)"
echo "Current version: $current_version (from version.json)"
if [[ -n "$latest_tag" ]]; then
    echo "Latest Git tag:  $latest_tag"
else
    echo "Latest Git tag:  none"
fi
echo ""

suggested_version="$current_version"
if git rev-parse -q --verify "refs/tags/v${current_version}" >/dev/null 2>&1 && [[ "$current_version" =~ ^([0-9]+)\.([0-9]+)\.([0-9]+)$ ]]; then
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

tag_name="v${new_version}"

if git rev-parse -q --verify "refs/tags/${tag_name}" >/dev/null 2>&1; then
    echo "Error: Git tag '${tag_name}' already exists locally." >&2
    exit 1
fi

if [[ -n "$(git ls-remote --tags origin "refs/tags/${tag_name}")" ]]; then
    echo "Error: Git tag '${tag_name}' already exists on origin." >&2
    exit 1
fi

echo ""
echo "Release plan:"
if [[ "$new_version" == "$current_version" ]]; then
    echo "  - version.json: keep $current_version"
else
    echo "  - version.json: $current_version -> $new_version (commit to '$current_branch')"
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

if [[ "$new_version" != "$current_version" ]]; then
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
    git commit -m "chore(release): bump version to ${new_version}"
fi

git push origin "$current_branch"
git tag -a "$tag_name" -m "Release ${tag_name}"
git push origin "$tag_name"

final_sha="$(git rev-parse --short=10 HEAD)"
echo ""
echo "Release ${tag_name} (${new_version}+${final_sha}) pushed successfully!"
echo "GitHub Actions release workflow: https://github.com/montague247/Charon/actions/workflows/release.yml"
