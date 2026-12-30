# notes-reader-addwords (start 21:03 UTC). Worktree reader-aw, branch claude/lab-reader-addwords from fd62cb825
## 21:10 Design (point 1)
- Tasks: "may I write?": mergeEdit(what the subject was taken from, own, newest known); theirs stays, own is shown to copy. "Is it mine?": shown === taken, not typing.
- Add words: compares a fresh read with a list of own texts (sent, saved, typed). Somebody else's text there -> own becomes a new word/meaning. Read again after the picture.
- Normal editor: before = where typing began (#277), sent as it is; own text WINS over the store (decided in #277, #185 says so on screen, #259 needs the stale before). After a lost connection: theirs wins (mergeEdits).
- updateEntry(before, after) writes only what differs, but never compares `before` with what is stored. So all three lose what arrives between look and store; long when the backend waits.
- Build: updateEntryIfUnchanged(before, after): refused (null) in the same transaction when a text the edit changes is something else by now; then the client loads, merges, tries again. Used by tasks, add words, and autosave's redo. NOT the normal editor's live edits (product decision there).
## 21:25 built, not committed: C# ReplacedValues + UpdateEntry(..., onlyIfUnchanged) + JsInvokable UpdateEntryIfUnchanged; autosave {onlyIfUnchanged}; popup and add words use it.
- Histories of add words: the test waited until nobody could change between look and save. Without that wait and with changes right after a read: old 11 of 400 lose text, new 3 of 1000, all three in check-then-delete. So delete gets the same condition.
- Seven tests of added-words.svelte.test.ts stood there twice (merge leftover), removed.
## 21:30 committed 8eda2754d on claude/lab-reader-addwords (not pushed). FwData 4/4 and MiniLcm 17 pass; vitest entry-editor+add-words 443 pass. Histories add words: 1500 of 1500 without loss, now with changes at every moment.
- Also: EditEntryDialog and the three "typed since" saves of NewEntryDialog use the condition; kept audio stays under its id when it is taken up again (a full device could lose it).
- PR plan: new draft on #133 (condition + autosave), #167 onto it, up to #185; add words on #373 up to #375, #316, #349; audio on audio-in-fields; dialog on typed-while-word-is-saved.
## 21:45 branches: claude/save-names-its-start 0d6c1260b (on #133; 37 LcmCrdt, 14 MiniLcm, 4 FwData pass; not pushed). Worktrees reader-aw-save, reader-aw-167 (raw-167: merged + popup), reader-aw-373 (raw-needs: merged, then up #365 #373 #374 #375). A commit with -n was refused: hook must run.
## 21:58 Pushed: claude/save-names-its-start, add words stack (#365 base, #365, #373, #374, #375), #316/#355/#349 (only `sent`). Local: raw-167 (popup, green in lab), raw-185, raw-audio.
- Tasks histories: 5 of 16 lose text with the old popup, 0 of 16 with the new one. Lab Playwright: 87 + 19 green (drafts, tasks, add-words*), 4 timeouts of a cold server green in the second run.
## 22:08 Real app (two clients, sync, backend stopped for seconds, FieldWorks sync 0/5 then 0/0): task text refused and offered, nothing of the other lost; add words: other word and meaning stay, own meaning beside it, removed word with their note stays and says so. Not closed: a sync that is stored after the own save: later change wins by time, as documented.
- Seven planted bugs: 6 caught, 1 not (refused deletion), test added.
## 22:20 Pushed: #399 new (claude/save-names-its-start on #133), #167 61379ca44, #185 c4ab4a791, #390 8aa8f65d8, #251 8a46f6ce3, #365 base/#365/#373 83614832d/#374/#375 58bc97cfe, #316, #355, #349 f104d3a1f. Lab: claude/lab-reader-addwords af629c99d (from fd62cb825; #185 and #349 are recorded as merged, #390, #251 and #373-375 not: their code is here). CI Fork FwLite 52850111064 running, unread.
- #167's base can't be moved onto #399 (stack), so #167 shows #399's changes too.
- For Tim: should the open word in Browse follow the same rule? Now own text wins there (#277, #185 tells).
## 22:25 DONE. Lab head de8f150ff (one test more than the CI run). Second round of planted bugs in the new word dialog and the kept recording: 5 real ones, 4 caught, test added for the fifth (one more was no real bug). Read, no fault: the pictures' message, what is typed while a word or meaning is saved.
