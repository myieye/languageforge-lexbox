#!/usr/bin/env bash
# Usage: build.sh <lexbox checkout> ; prints the folder with UpgradeFixture.dll
set -euo pipefail
here=$(dirname "$(realpath "$0")"); target="$1/backend/UpgradeFixture"
mkdir -p "$target"; cp "$here"/tool/* "$target/"
cd "$target"; dotnet build -m:2 -v:q -clp:ErrorsOnly >&2
ls -d "$target"/bin/Debug/net*
