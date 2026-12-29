#!/bin/bash
# aw-commit.sh message : commit staged, push current branch
export PATH=/root/.dotnet:$PATH
(echo "$1"; cat /tmp/run/keep/aw-trailer) | git commit -qF - > /tmp/run/keep/aw-commit.txt 2>&1 || tail -20 /tmp/run/keep/aw-commit.txt
git push -q -u origin HEAD 2>&1 | grep -iE 'error|reject'; git log -1 --oneline
