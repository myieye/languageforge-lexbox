# tryout27 (17:24-19:10), claude/lab-tryout-27 on 6fdf4b1a1
- #133 had the fault of e706ff27b: fixed ed88ecb63 + test type fix, merged up to #167, #185, #277.
- Open picture dialog closed silently when its meaning was deleted elsewhere: fixed on #167 (027b0317a), up to #185.
- Harness trap: running the sync service on the app's own sqlite while the app edits reverts edits (snapshot is taken after). Use a server copy: scripts/t27/fwsync.sh.
- Add words: bin, then close/reload = word stays in the dictionary (by design in added-words.svelte.ts remove(), "so a closed app keeps it"). Lane works on #373, so not touched.
- Word list: a pasted numbered list keeps "1. water" as meaning.
- Dashboard "Words with a part of speech": counts only words where every meaning has one (develop too).
- Lab merge starts 18:50
- Tasks: Next replaced what somebody else had filled in meanwhile. Found here, fixed at the same time by lane 3 on #167 (6cfba994f); my own test passes on it, mine dropped. Its svelte-check gives one a11y warning (<form> with onkeydown). #185 doesn't have it yet.
- Messages about unsaved text call a word with only a photo or recording "Untitled".
