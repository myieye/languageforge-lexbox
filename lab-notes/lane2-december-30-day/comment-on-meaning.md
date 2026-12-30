# R61: comment on one meaning or example (claude/comment-on-meaning, on #186 claude/comments-mark-read)
Started December 30, 05:05 UTC. Worktree /home/user/wt/comment-meaning.

## 1. What released apps do (read from the code; the types date from the first comments commit, July 2026)
- Stored and accepted already: CreateCommentThreadChange has SubjectType Entry, Sense and ExampleSentence from its first version. NO new stored type or property is needed.
- Released app with a thread on a meaning: the open word shows nothing. The number above the word list counts it as unread. Selecting that number gives an empty list. The mark can't be cleared there (no "Mark all as read" before #186). No error. Activity shows it with word and meaning. Nothing is lost: after an update the thread and its unread mark are there.
- So: ship this with or after #186, and tell teams to update together. Options if Tim wants more: (a) release reading first and the buttons one release later; (b) store such threads as entry threads with an extra property naming the meaning (older apps show them as word comments, but an app that applies the change before its update keeps them as word comments until its data is rebuilt; needs a model version). Chosen: neither, just the order of release.

## 2. What happens to a thread (its subject is not a Harmony reference, so it always survives)
| Event | Thread |
|---|---|
| meaning or example deleted | stays in the word's comments under "Deleted meaning", counted and filtered as before |
| restored (undelete, same id) | back under its meaning |
| moved to another word | follows, everything is looked up live |
| merged (#288) | #288 already points every thread by subject id to the surviving meaning or word, and back on undo |
| becomes a subsense (#308) | sense id and EntryId stay, so nothing changes |
| word deleted | hidden with the word, and no longer in the count; back when restored |
| FieldWorks sync | comments aren't synced; a meaning deleted in FieldWorks is the first row, a merge there without #288 too |

## 3. Risks, before coding
R1 older apps (above). R2 filter and count disagree (count sees all, filters only word threads). R3 thread of a deleted meaning/example, or an example whose meaning is deleted, not found. R4 restore. R5 move to another word: must leave the old word. R6 deleted word: unread for ever; "mark all" must not silently mark hidden ones. R7 merge #288. R8 FieldWorks sync sees or loses something. R9 filter speed with many words/threads. R10 Commenter has a read-only editor, so no buttons; Viewer must read but not write. R11 FwData projects and dialogs that reuse the editor have no comments. R12 two replies at once / reply and resolve at once. R13 text sent to the wrong meaning: draft, word switched, meaning switched, name question in between. R14 meaning deleted while writing: text lost. R15 phone: buttons overflow, single-conversation view stays in front. R16 numbers change by reordering. R17 number above the list not refreshed when a word is deleted/restored. R18 a view hides meanings/examples: headings must not promise a jump. R19 plugins: exact-match methods keep their meaning. R20 offline comment on a meaning that someone else deleted.

## Result: draft #354, on #186
Old app checked for real: develop's FwLiteWeb, synced through a folder: count goes up, filter shows 0 rows, no way to clear, no error.
Design: one panel per word grouped by subject, button in each header (ux-expert). Not built from its advice: "When this was written: ..." (read the sense at the creation commit; optional), focus back to the button after Cancel, polite announcements.
Real app: two FwLiteWeb copies through a folder. Found there: a deleted meaning lost its name because the panel asked before the delete was saved (fixed, tested).
FieldWorks test: SyncTests.CommentsStayInFwLite_AndOutliveTheSenseThatFieldWorksDeletes.
Mutations: 13 of 13 caught (com-mut.py). One flake of "do not count while their word is deleted" under heavy load on an earlier version; not reproduced.

## For the combined branch
claude/lab-comment-on-meaning-on-everything is the finished merge. Conflicts solved: EntryQueryHelpers/LcmCrdtKernel (drop the four comment queries, keep QueryOnlyThisSense), EntryEditor/EntityListItemActions/EntryView (both sides), demo API (rememberParts before splice), comment-subjects.ts uses senseNumbers (#308), restore test uses EntryRestoreService (#143), .po files: extract, then the "#." contexts from the branch.

## Next
1. Fresh reviewer (risk list above; the SQL in CommentSubjectQueries, CommentDialog's draft and request logic).
2. Read CI run named in the PR/handback. 3. Decision for Tim: how to release with older apps around (PR text, three choices).
4. Optional: example name in Activity; "When this was written"; merge #322.
