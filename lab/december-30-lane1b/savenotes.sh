#!/bin/bash
# copies the helpers' notes to the notes branch and pushes them
set -eu
D=/home/user/wt/notes/lab/december-30-lane1b; [ -d "$D" ]
cd /tmp/run; cp notes-*.md brief.md "$D"/; for f in b2[789]-section.md b2[789]-rows.md b2[789]-changed.md b3?-section.md b3?-rows.md b3?-changed.md b2?-desc.py rows.py dn q.sh savenotes.sh; do [ -f "$f" ] && cp "$f" "$D"/; done
if grep -n -i -E 'RemoveProjectMember|FinishSignIn|CanDownloadProject|WebRTC|kevin|sara\b' "$D"/notes-*.md; then echo "NAMES OR PRIVATE: not committed"; exit 1; fi
cd "$D"; git add .; git diff --cached --quiet && { echo nothing new; exit 0; }
git commit -q -m "Notes of lane 1's helpers, December 30 and 31

Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_01AM78WCsckZVm3Va2tzq62U"
git push -q -u origin claude/lab-lane1-december-30b; git log -1 --format=%h
