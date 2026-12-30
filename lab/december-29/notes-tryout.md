# Notes: tryout 22 (started 22:20 UTC Dec 29)
Worktree /home/user/wt/tryout, branch claude/lab-tryout-22. Harness: scratchpad t22 (lab.sh world ui ..., app.sh A 5650 / B 5660, vite 5670, lib.mjs). Tryout dir from claude/lab-tryout-3 with fixes, uncommitted.
## Findings
- add-words: same word+meaning typed again within half a second is added twice (search sees the first without its gloss). Low.
- add-words: card shows "ku" for suffix "-ku". Look.
- add-words: a photo right after a typed word goes to that word (rule); surprising when switching from typing to photos.
- LOSS 1 (add-words): word on the card, its meaning is moved to another word meanwhile (FieldWorks or merge): next photo/meaning is written with a CreateSense on an existing id, which does nothing; card says saved. Fix on claude/lab-add-words-on-everything (#316). Word merged away/deleted: check the same.
- OK: merge with offline edits on both sides + FW edits, undo, sync, all converge; restore version; two tabs; double clicks; back; close while typing; gloss order with edits.
- Restore: custom text that was overwritten has no undo button; dialog says "All fields go back" and "Custom fields stay".
- FIXED in 43b3c9b46 (lab branch; still to push to claude/lab-add-words-on-everything): LOSS 1 incl. merged/deleted word, repeated word, "-ku". Verified in the real app.
- Next: custom field deleted then made again (same id?), merge -> delete field -> undo, dialogs open while word is merged.
- LOOK: comments panel at 1300px: '+ Conversation' button in its header is cut off.
- FW-ONLY after undo of a synced merge: number field of the word that was merged goes 4 -> 0 in FieldWorks (stays on / is lost at the other word), former form stays as an allomorph on the survivor. Check whether documented in #256.
- OK: recordings in custom fields (add in Lite, sync to .fwdata, back), merge/undo with them; field deleted and made again with the same name; 60 meanings, long, RTL, Thai texts.
- LOSS 2: a FieldWorks project opened directly: merging two words that both have a recording in a custom field: LibLCM joins both file names in one text, both recordings gone from the screen ("not-found"), though the page promised to keep one. Same for a chosen text? Look at FwDataMiniLcmApi.MergeEntries.
- docs merge-words.md line "In a FieldWorks project that you open directly, they aren't shown" is out of date since #303.
- FIXED LOSS 2 on lab branch: LexEntryMerge.RemoveSecondRecordings; still to put on claude/merge-dynamic (#288)
- pushed: merge-dynamic 80351eda5, lab-add-words 43b3c9b46
- LOSS 3 (sync, #288): a meaning WITHOUT example or picture is merged into another meaning of the same word in FieldWorks; what Lite added to it offline (custom text, example) is deleted. MergedEntries.Find only looks at examples/pictures. Fixing: the other meaning of the word that got its texts since the last sync.
- FIXED LOSS 3: merge-dynamic 236760bfd; lab branch too. All of #293, #298 still need merge-dynamic merged up.
- #322 claude/comments-panel-narrow (small look). PR texts of #288, #316 updated. Fork FwLite dispatched for both.
- Next probes: kill/concurrency, projects switching, long offline A device with many conflicts on custom fields + restore, affix/variant.
- WORDS: morph type list says "Only possible in FieldWorks Classic" while the view in use is also called "FieldWorks Classic". Custom fields say "Only in FieldWorks".
- OK: restore a meaning's version with a double click, morph type + variant from Classic, fast next/next/close while typing.
- END 23:55. Lab head ce7994062, merge-dynamic 236760bfd, add-words af72bb0dc, #322. Harness kept in /tmp/run/keep/t22. CI started, not read. Not merged up: #293, #298.
