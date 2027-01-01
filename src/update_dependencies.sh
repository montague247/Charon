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

echo "Update tool..."

case ":$PATH:" in
    *":$HOME/.dotnet/tools:"*) ;;
    *) export PATH="$HOME/.dotnet/tools:$PATH" ;;
esac

if dotnet tool update --global dotnet-outdated-tool; then
	echo "Successfully updated"
else
	dotnet tool install --global dotnet-outdated-tool
fi

echo "Upgrade outdated packages..."

if ls ./*.sln >/dev/null 2>&1; then
    dotnet outdated -u
elif ls ./*.slnx >/dev/null 2>&1; then
    found_project=0
    while IFS= read -r -d '' project_file; do
        found_project=1
        dotnet outdated -u "$project_file"
    done < <(find . -type f \( -name '*.csproj' -o -name '*.fsproj' -o -name '*.vbproj' \) -not -path '*/bin/*' -not -path '*/obj/*' -print0)

    if [ "$found_project" -eq 0 ]; then
        echo "No .NET project files found."
    fi
else
    dotnet outdated -u
fi

echo "Finished"
