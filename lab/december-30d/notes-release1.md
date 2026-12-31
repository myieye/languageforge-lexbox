# Release 1 (claude/lab-groundwork-together, dcd091c4e) tried as people will get it

## What could go wrong for real people (written before any test was read)

The update of a device
1. The first start is killed, by impatience, a flat battery or the phone: half a rebuild, a lock that stays, a search table that doesn't match, a second kill in the repair.
2. Something that only sits on the device is lost, because the rebuild starts from the commits: unsent edits, custom views, comments and threads, what was read, the sign-in, the chosen view, the project's settings, pictures and recordings that weren't uploaded.
3. The rebuild shows other data than before: another order of meanings, a deleted word back, a link gone or back, other defaults (morph type, main publication), a changed or missing reference.
4. A full disk: the project can't be opened any more, or opens half empty; no message, or one that nobody understands.
5. Two windows, or two processes, open the project at once: both rebuild, one waits forever, one shows an empty list, or an edit is made while the other rebuilds.
6. A large project looks as if it hangs, and somebody starts the app again.
7. A project from an older version (December 1, or with years of history) goes through several migrations at once.
8. An edit made just before or straight after the rebuild is missing in it.

New and old side by side
9. The server is new and all apps are old for some days: what does it send that they can't read or store differently? Does the first server sync rewrite words in FieldWorks or on Lexbox?
10. The server is old for one updated app: does it refuse the commits (a new field in them), or drop part of them?
11. A new app's edits reach an old app and lose something there; the old app edits the same word and sends that back.
12. The upgraded device sends everything again, or fetches everything again, or thinks that it's in sync when it isn't.
13. A device offline for weeks with unsent edits is updated last.

Later
14. Release 1 to the later releases, with unsent edits: a second rebuild that fails because the first left something.
15. Somebody starts the old app again (a second install, a shortcut, a portable copy): it must say no or work. It could show an empty project, offer to download it again, or change the database so that the new app can't open it.
16. Somebody goes back, edits in the old app, and updates again: are those edits there?
17. The person who is told "try again" does so while it is still running.

## Log
- Four real builds: December 1 (1f5fcff23, builds from the fork's history), develop (a4187395b), release 1 (dcd091c4e), combined (claude/everything at 61408af01).
- **The update, every row of every table compared** (words, meanings, examples, links, lists, custom views, comments, unread marks, pictures and recordings that nobody uploaded, unsent edits, two people's edits of the same words, links whose end was deleted, deleted and renamed lists): projects of 10, 30 and 5,043 words from develop, 38 from December 1. Only the rebuild's own bookkeeping changes, and the search table gets the order of the meanings right.
- **Killed:** the real app, 64 times in 53 updates (5,043 words: 25 moments from 0.3 to 13.5 s, 6 times twice or three times in a row; 30 words: 18 moments and 4 times twice). Before, between and in the migrations (three kills left the lock of a migration; the next start then takes 5 s longer), all through the rebuild, and after it. Always the same rows as before.
- **A full disk** (tmpfs): with 2, 7 and 15 MB free the rebuild fails, the app opens the project with the old data and says nothing, and the next start with room rebuilds it. Words and notes written in between are kept, also after a kill. Without any room the project doesn't open; the person sees "database or disk is full" in a long technical message, and once there is room it opens without a restart. Nothing lost in 6 of 6.
- **Two at once:** two windows of one app wait together. A second process waits up to about 30 s: with 5,000 words both open, 5 of 5; with 15,000 words it gives up after 32 s ("database is locked"), and trying again works.
- **The old app is still running** while release 1 rebuilds the project: with develop's app, edits of both before, during and after are all there. With December 1's app its edits fail from then on, with an error.
