# notes-tryout34 (start 17:25 UTC)
Harness: scratchpad t34 (symlink /tmp/t34): A 5640 phone, B 5641, C 5642, server 5648, pg 5649, vite 5645, repl 5647. World one: empty start.
Part 1 (speaker, 390 px): 15+ words with photos/sound/typing; reload while typing, browser killed while recording and 150 ms after a photo, backend frozen+killed with a word and a recording: all kept.
- [small/medium] word list, second round: a meaning with only a photo from an earlier visit: saying the word makes a second word, the photo stays 'Photo without a word' beside it (not shown, can't be tapped).

Part 1 end: sync to FieldWorks 0/17 then 0/0, replay same.
Part 2 (editor, desktop, keyboard): 8 words by keyboard, duplicates, 2 merges, third merged, edited and undone from the history: data right.
- [small] the history dialog doesn't refresh after "Undo merge" (list and "No later changes" stay as they were).
- [small] Ctrl+E does nothing on Possible duplicates and other pages without the New word button; keyboard.md doesn't say so. When the button goes, the side menu jumps up under the mouse.
- [small] in the picker for linking words, ↓ in the search box doesn't go to the results as in the main search (Tab does).
Part 2 end 17:49: task Part of speech by keyboard, filter Missing + Alt+PageDown, sort by gloss, custom fields, variant and component links, comment (asked for a name, draft kept), reviewed mark. Sync 0/22, 0/0; .fwdata has only those changes, bold/style runs kept; replay same.
Part 3 17:55: default view, read-only fields, Activity, deleted word+meaning restored after a FieldWorks sync, undo of an overwritten change, older version: right on all sides.
- [known?] restored word after a sync: what only FieldWorks has (relations, bibliography, grammar note, scientific name, date fields) is gone; see FAQ.
- [small] text diff joins a common last letter: 'definition fir|wrong on|e'.
- [small] a deleted word still offers Start a conversation.
Sync dialog (copy with an origin, not logged in): 2 changes not sent, FieldWorks view says they can't be synced yet: right. Not testable without Lexbox: what FieldWorks lacks.
Part 4 round 1 (three offline devices + FieldWorks edits, merges both sides, delete against edits): 6/0, 0/6, 0/0; all sides and replay equal, .fwdata only expected changes. Comments, components, custom fields and a French gloss typed offline followed the merge.
- [known, #407/#143 setting off] a note typed offline into a word that FieldWorks merged meanwhile is gone without a message (word counts as deleted).
Part 4 round 2 (three people typing in the same six words and adding 28 words while 6 sync rounds and FieldWorks edits run): 18+8 texts and 28 words all there, then 0/0, all equal.
- [known] a FieldWorks text synced 5 s before a save that still had the old text is replaced, nobody is told (history has it).
Part 5 starts 18:05.
Part 5 (10,000 words, 95 MB sqlite): open cold 2.3 s + rows 4 s, reload 1.4 s; search 0.25-0.75 s; filter 0.45 s; open word 0.06 s; scroll 0.4-0.5 s; sort by gloss 1 s; Dashboard 0.6, Activity 1.1, Possible duplicates 1.1, Tasks 0.1 s. First download 26 s. Dashboard numbers agree with filters.
- !? hs.sh (first sync + 2 empty ones + send) took 6 min 14 s; try-out 32 had 53 s for the import of 30,000. Measuring.
- Not slower: import of 10,000 words 58/43 s at 7c8ef3323, 48/56 s here; empty sync 25/23 against 26/35 s. The 6 min were the harness's own python compare.
Later (18:26): default view deleted while the phone types (kept, view stays until reopened); restored a word that FieldWorks and another person had edited (both edits there); merge undone after two syncs and more edits (comments, reviewed mark, French gloss, component back): all sides and replay equal, .fwdata right except:
- [known, decided 0dc35382e on #284] the undo of a merge leaves an empty complex form reference on the word that stayed; FieldWorks removes it when somebody visits the word.
- FIXED [false message] text typed in a task for a word that somebody merged meanwhile: "X was deleted while you were changing it". Now "X was merged into Y ...". lab 497396c36 [combined] (words of #399, merge of #298); 2 unit tests, 1 browser test (failed before), 31 browser tests of its neighbours, seen in the real app.
- [small] that task then counts "1 of 10 done" though nothing was saved.
- [by design] a photo or recording for a card whose word was merged elsewhere makes the word again (#373).
- pushed claude/lab-tryout34 208e280ea. Next: French at 390 px.
- French at 390 px: nothing covered or cut on nine pages; many texts still English; in Activity "Tous les auteurs" touches its arrow.
- END. Processes stopped, old worktree removed. Scripts: scratchpad t34 (j*, q*, r*, k*.js, round2.sh).
