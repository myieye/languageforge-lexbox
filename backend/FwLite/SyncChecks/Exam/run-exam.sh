#!/usr/bin/env bash
# Puts a past bug back in a scratch copy of this commit, and passes only if the checks then report it.
#
#   ./run-exam.sh 2252.patch     one bug
#   ./run-exam.sh                all of them
#
# Each patch starts with these lines, which git ignores:
#   Test: a dotnet test filter for the scenario that must fail
#   Finding: a finding it must report, as printed without the count
#   Project: the test project with the scenario, relative to SyncChecks, if it isn't SyncChecks.csproj
set -euo pipefail
cd "$(dirname "$0")"

# So that a patch can name any commit
export SYNC_CHECKS_FULL_HISTORY=1

header() { sed -n "s/^$1: //p" "$2" | head -1; }

if [ $# -eq 0 ]; then set -- *.patch; fi
repo=$(git rev-parse --show-toplevel)
scratch=$(mktemp -d)
trap 'git -C "$repo" worktree remove --force "$scratch/repo" 2>/dev/null || true; rm -rf "$scratch"' EXIT
git worktree add --quiet --detach "$scratch/repo" HEAD

failed=0
for patch in "$@"; do
  test=$(header Test "$patch")
  test=${test//,/%2C} # MSBuild reads a comma as the start of another property
  finding=$(header Finding "$patch")
  project=$(header Project "$patch")
  project=$scratch/repo/backend/FwLite/SyncChecks/${project:-SyncChecks.csproj}
  if [ -z "$test" ] || [ -z "$finding" ]; then echo "FAIL $patch: it needs a Test and a Finding line"; failed=1; continue; fi

  git -C "$scratch/repo" reset --quiet --hard
  if ! git -C "$scratch/repo" apply "$PWD/$patch"; then
    echo "FAIL $patch: it no longer applies. Update it to put the bug back in today's code."; failed=1; continue
  fi
  if ! dotnet build "$project" -p:BuildAndroid=false > "$scratch/build.log" 2>&1; then
    grep -m5 'error' "$scratch/build.log" || true
    echo "FAIL $patch: the code no longer builds with it"; failed=1; continue
  fi
  if dotnet test "$project" --no-build --filter "$test" --logger 'console;verbosity=detailed' > "$scratch/test.log" 2>&1; then
    echo "FAIL $patch: the checks passed with the bug in place"; failed=1
  elif grep -qF "New: $finding" "$scratch/test.log"; then
    echo "pass $patch: reported $finding"
  else
    grep -E '^ *New: ' "$scratch/test.log" || tail -5 "$scratch/test.log"
    echo "FAIL $patch: the checks failed, but not with '$finding'"; failed=1
  fi
done
exit $failed
