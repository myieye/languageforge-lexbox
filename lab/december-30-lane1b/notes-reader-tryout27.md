# notes-reader-tryout27 (start 18:59 UTC)
Worktree reader-to, branch claude/lab-reader-tryout27.
## My list before reading the diffs
Tasks:
 T1 letters typed (in the field, not saved) are replaced when the open word refreshes after a sync
 T2 letters typed during the asynchronous check before saving go missing (check starts, person types on, refresh puts the old text)
 T3 the colleague's change arrives between check and save (small window), or in another field/writing system of the same word: both must stay
 T4 backend frozen or killed during the check: Next must not go on as if saved; text stays; pressing again saves once
 T5 a refresh for word 1 arrives after the person moved on to word 2 (late answer to the wrong word)
 T6 own save's event comes back and is taken for a colleague's; endless warnings
 T7 word deleted / merged / meaning moved away meanwhile
 T8 the colleague clears the text; same text typed by both; person puts the old text back
 T9 task by sense / example sentence: a new example draft must not be lost by a refresh; recordings (audio ws) and photos in the open word
 T10 two windows of the same person
 T11 a word that someone else filled drops out of the task list and the popup closes/jumps with typed text
Add words:
 A1 photo-only word filled in by B: A's next text must not go onto B's; where does A's text go, and does the photo stay on B's word?
 A2 half: B fills only gloss, A types word form: both must be kept
 A3 check fails (backend frozen/killed): must not create a second word nor overwrite; after restart nothing twice
 A4 bin: only A added -> the word goes entirely (no empty word left). Media too?
 A5 bin: B added a note/meaning/example/custom field/picture/variant/merge -> kept, only A's parts out
 A6 bin when the backend is killed in between: half removed; retry
 A7 undo of the bin
 A8 word deleted or merged by B, then A types
 A9 recording on a card whose word B filled in: goes to the right word
 A10 two windows with the same outbox
Pictures:
 P1 third can't move between equal positions (known); P2 next sync must be 0/0; P3 position overflow/precision; P4 replay determinism if the position is chosen in the change; P5 the other way: FieldWorks reorders
## State 20:02 UTC
- Found by reading + random tests, fixed. Tasks (#167 82f6d0cf7): next meaning stale -> overwrite; refused text saved by Next after the phone locked; Skip draft compared with the newest; stale list. Add words (#373 714fd3b71, #374 bf1829372, #375 6a21bfb79): correction over a colleague's correction; lost answer; typed text for a deleted word vanished silently; draft kept the old id.
- Another helper pushed to #373 to #375 meanwhile (removed word stays removed): merged, not in the lab branch.
- Part B: reproduced 2 of 2 in the real app; fix #251 34536c0de + lab. unlessConnectionLost round saveFile only on the lab branch (file is on #133).
- Mutations add words 8: 7 noticed, "second look after the photo" got its own test. Pictures: 2 of 2 by the written tests, none by the random one.
- Task histories test was too weak at first (old code passed 14/16); reworked, old code fails about half.
## End 20:40 UTC
- Lab head 409788780 (CI run 52835563672 started). PRs: #167 e74292d01, #251 34536c0de, #260 c8c86cc4c; mine in #373 714fd3b71, #374 bf1829372, #375 6a21bfb79 (another helper has built on them since).
- Open: the lab branch lacks the newer commits of #373 to #375 (removed words), they are on claude/lab-add-words-on-everything.
- Open: a change that arrives between the last look and the save is overwritten (one request). Closing it needs a comparison in the backend or in Autosave (#133).
- Open: a recording that is still running when the app stops isn't kept in a word (it is in Add words).
- Task histories: slow (15 to 25 s each) and finds little: 1 of 16 with the old code.
