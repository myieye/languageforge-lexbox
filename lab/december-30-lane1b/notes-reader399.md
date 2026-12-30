# notes-reader399 (start 22:24 UTC). Worktree reader399 was missing; made from de8f150ff, branch claude/lab-reader399
## My risks, written before reading the code
Refuses too much
 1. Stored text is normalised (NFD) but `before` came as NFC, or the other way: refused forever.
 2. Empty string against missing text; empty rich text; whitespace trimmed on store: refused forever.
 3. Step 2 of typing starts from a text whose step 1 is on its way: refuses the person's own text.
 4. Own save returns late / two windows / undo: own older text counts as somebody else's.
 5. Audio ids, rich text spans that differ in form but not in text (split runs, ws, direction).
 6. Lists compared by order or by whole object: a moved sense, a new example of somebody else refuses my gloss.
 7. Endless refuse, reload, refuse when the reload yields the same text as was sent.
Refuses too little
 8. A field missing in the comparison: custom fields, pictures, components, publications, literal meaning, part of speech, domains, variants, translations.
 9. Text cleared by the other person (now missing) or my deletion of a text that they changed.
10. Deleted sense/example/entry of the other person: is my text silently lost, or is theirs restored?
11. Several writing systems: only the first compared; or the refused one takes the others with it.
12. Formatting only changes; text the same, spans changed.
13. Look and save not one transaction (CRDT without #356; FwData: in one unit of work?).
14. New meaning whose id exists by now; order.
What the person sees
15. Message says "not saved" when it was saved; text offered can't be copied; hidden or read-only field; offered text lost on close.
16. Old backend without the method; old viewer against new.
17. Delete: a comparison which ignores what the other added (sense, example, picture, component, comment).
## 22:52 Found and proven with a failing test, fixed on the lab branch
1. Formatting-only edit replaced a newer text of somebody else (both backends).
2. Deleting a meaning/example within an edit took away what somebody else had added to it (both backends).
3. A text stored composed (NFC) was refused for ever: endless loop in autosave and add words. Compared normalised now, and all three loops give up when nothing changed since.
4. The comment of a variant link wasn't compared (combined branch only).
5. Cancel in the edit dialog: its undo went over their newer text, while the own save ran or while it loaded.
6. (made by fix 2) a meaning with a photo added in the dialog couldn't be deleted there: fixed.
CI 52850111064: two .NET tests red (validation wrapper: onlyIfStill; normalization: signature) fixed; WebKit restore-version "slow history" red twice: its slow answer came after 3 s, answers now when told.
## 23:04 Planted bugs: 10 (4 C#, 6 viewer); the author's tests missed 4 (notify wrapper drops the condition; writing systems share a key; what was seen isn't normalised; the edit dialog saves without it). Tests added: all caught now.
Real app (scratchpad r399, two clients + server stand-in): CRDT task, add words, edit dialog incl. copy button, deletion of a meaning that got an example; FieldWorks project with two windows and a frozen backend: task, add words, API of deletion. Sync 0/4, 0/0; same on both. Not closed (documented): sync stored after the own save, later one wins.
## 23:36 Pushed: #399 38fa1300b, #167 d7f1f8465, #185 6fda5885e, #390 24c431b7c, #365 base 89b840431, #365 de9bab27d, #373 93bba10bb, #374 08feffa05, #375 acae966d8. Lab claude/lab-reader399 55aec3b6c (from de8f150ff). CI 52863240760 started, unread.
- WebKit fix of restore-version.test.ts, the variant comment and HasChanged are only on the lab branch.
- Open: message of a refused deletion gives no reason; comments don't stop a deletion; frozen backend in CRDT: own save stored before the sync wins by time (seen twice, known limit).
- Worktrees: reader399, r399-ui (Playwright), r399-pr (detached). Scratchpad r399: scripts of the real app.
