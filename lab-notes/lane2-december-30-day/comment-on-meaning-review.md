# Review of #354 (comment on meaning), Dec 30, start 06:28 UTC, base b94f5d93a

## Risks, written before tests/description/author's notes
1. SQL: deleted/restored/moved subject, chain example→sense→entry with either deleted; order of last snapshot; json paths; NULL in lists.
2. Filter, total count, word count and "mark all" disagree.
3. Comment on a meaning that isn't saved yet (new, empty) or never gets saved: found nowhere.
4. Comment arrives before the meaning.
5. Moved meaning brings its threads but not its unread marks on an open page (summary refetches only threads).
6. Unread reply in a resolved conversation: button on the meaning opens a new box, mark stays.
7. API wrappers that don't forward the new default interface methods.
8. Speed: subject lookup for every thread, at each page open and each edit.
9. Activity/history names for comments on meanings.
10. Drafts: subject moved/deleted, old stored drafts without `about`.
11. FwData projects: default interface method throws.
12. Old apps: count without filter.
13. UI: noise, tab order, 320px, long text, custom view.

## Result (head 167cefe32, before Devin)
Faults found and fixed, each with a test that failed first (tests/ui/comment-on-meaning.test.ts):
- Unread answer in a resolved conversation: nothing showed where it was, and the button on the meaning opened an empty new box. Now a dot at "N resolved", and the button goes there.
- A meaning moved to the open word brought its conversations but not its unread marks (summary refetched only the threads).
- runed's resource() lets the last answer win: a slow answer about the word before emptied the panel and set the wrong unread mark. signal.throwIfAborted() in summary, dialog and count.
- Focus fell to the page after Send and after Cancel. Now: the new conversation, or the button that opened the box. This also scrolls a new conversation into view.
- Test that failed once: demo countUnreadComments was words x words. 450 ms at normal speed, 2.5 s at CPU x6, hidden after 6.3 to 8.2 s at x15 (test waits 5 s). After: about 8 ms at x6.
- A second way to fail that looks the same: `dotnet build` rewrites generated-types in the worktree, vite reloads all open pages, demo state is gone. Never build .NET in the worktree while Playwright runs against its dev server.

Planted bugs: 9 in the queries (8 noticed; the counter in the last-snapshot order was not, test added, now noticed), 6 in the screens, all noticed.

Speed, 20,000 words, 5,000 conversations, 15,000 comments, 7,500 unread, 667 deleted subjects (ms, warm, file database, busy machine):
count unread 52-98; filter count 24-60; filter page of 100 41-161 (31-35 without filter); word's comments 68-110; word's unread 36-66; mark all 312 once.
Grows with the number of conversations in the project, not of the word: every open and every save asks for the word's comments (the dialog a second time). If a phone is ever slow: load comments by thread id instead of LoadWith, which seems to repeat the filter.

Stored data: no change class, model property of a stored object or migration differs from develop; CreateCommentThreadChange is byte-identical. Old app: count takes all, filter only SubjectType.Entry, no "mark all": the claim is right. Read by code, not run again.

Release: recommend choice 2 (read first, start button one release later behind a flag).

Lab branch: conflict solutions read, all right. New there: test that a comment written after a merge goes to the other meaning.

CI 52694744422 finished red: only entries-list.test.ts:441 in WebKit, the known one (#139). 599 passed, the comment tests in WebKit too.

Known limits left: comments on a word that FLEx merged into another stay hidden with the deleted word; a mouse user of a 320 px panel still sees the grab bar over the title (#322).

## End: #354 at c261d3a32, lab at 8eab49465
Devin on 167cefe32: 2 non-severe. Fixed after it: several drafts plus the box filled a 320 px phone and the list couldn't scroll (test failed first). Left: draft about a meaning that moved to another word is still offered in the old word as "Deleted meaning"; sending works and lands in the new word. A fix needs a way to ask which word a meaning is in now.
CI: Fork FwLite 52702037405 started for c261d3a32, not awaited. A red entries-list:441 in WebKit is the known one.
Lab: 16 EntryCommentTests (before the last UI-only commits) and 28 comment UI tests in Chromium pass.
Worktrees /home/user/wt/comment-meaning and /home/user/wt/comment-lab can go. The dev server on 5391 (pid 2082) is the author's and still runs.
