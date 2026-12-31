#!/bin/bash
# copies the helpers' notes to the notes branch and pushes them
set -eu
D=/home/user/wt/notes/lab/december-31-lane1; [ -d "$D" ]
cd /tmp/run; cp notes-*.md brief.md "$D"/; for f in b3[2-9]-section.md b3[2-9]-rows.md b3[2-9]-changed.md b3[2-9]-ci.md rows.py desc.py dn q.sh savenotes.sh; do [ -f "$f" ] && cp "$f" "$D"/; done
if grep -n -i -E 'RemoveProjectMember|FinishSignIn|CanDownloadProject|WebRTC|kevin|sara\b' "$D"/notes-*.md; then echo "NAMES OR PRIVATE: not committed"; exit 1; fi
cd "$D"; git add .; git diff --cached --quiet && { echo nothing new; exit 0; }
git commit -q -m "Notes of lane 1's helpers, December 31

Co-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_01AM78WFMmUVGixY6A3cuKhq"
git push -q -u origin claude/lab-lane1-december-31; git log -1 --format=%h
