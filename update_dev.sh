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

app_name="${1:-Charon}"

echo "Updating ${app_name} and dependencies..."

PIP=pip3

if [ -n "${BASH_VERSION:-}" ]; then
    script_path="${BASH_SOURCE[0]}"
elif [ -n "${ZSH_VERSION:-}" ]; then
    # Evaluated so bash does not parse zsh-specific parameter flags
    eval 'script_path="${(%):-%x}"'
else
    script_path="$0"
fi

source_dir="$(pwd -P)"
script_dir="$(cd -- "$(dirname -- "$script_path")" >/dev/null 2>&1 && pwd -P)"

lists_dir="$source_dir/lists"

mkdir -p "$lists_dir"

#echo "Update all python packages..."

#for line in $(pip3 list --local --format=freeze); do
#package=${line%%=*}
#$PIP install -U $package
#done

#echo "Update pipx apps..."

#pipx upgrade-all
#pipx list > "$lists_dir/pipx_list.txt"

if ! command -v brew &> /dev/null; then
    echo 'Installing Homebrew...'
    /bin/bash -c "$(curl -fsSL https://raw.githubusercontent.com/Homebrew/install/HEAD/install.sh)"
fi

echo "Update Homebrew..."

brew update
brew upgrade -y --greedy
brew cleanup
brew list > "$lists_dir/brew_list.txt"

echo "Update all brew casks..."

brew list --cask | xargs brew upgrade --cask --greedy
brew list --cask > "$lists_dir/brew_cask_list.txt"

if command -v ollama >/dev/null 2>&1; then
    echo "Ollama is available"
else
    brew install ollama
fi

if [ -d frontend ]; then
    cd frontend || exit 1

    echo "Update frontend dependencies..."

    $script_dir/frontend/update_dependencies.sh

    echo "Updated frontend dependencies."

    cd "$source_dir" || exit 1
fi

if [ -d src ]; then
    cd src || exit 1

    echo "Update source dependencies..."

    $script_dir/src/update_dependencies.sh

    echo "Updated source dependencies."

    cd "$source_dir" || exit 1
fi

echo "Cleanup..."

brew cleanup --prune=0

echo "Finished updating ${app_name} and dependencies."
