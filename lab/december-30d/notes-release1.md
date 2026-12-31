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
- **Killed:** the real app, 64 times in 53 updates (5,043 words: 25 moments from 0.3 to 13.5 s, 6 times twice or three times in a row; 30 words: 18 moments and 4 times twice). Before, between and in the migrations (two kills left the lock of a migration; the next start then takes 5 s longer), all through the rebuild, and after it. Always the same rows as before.
- **A full disk** (tmpfs): with 2, 7 and 15 MB free the rebuild fails, the app opens the project with the old data and says nothing, and the next start with room rebuilds it. Words and notes written in between are kept, also after a kill. Without any room the project doesn't open; the person sees "database or disk is full" in a long technical message, and once there is room it opens without a restart. Nothing lost in 6 of 6.
- **Two at once:** two windows of one app wait together. A second process waits up to about 30 s: with 5,000 words both open, 5 of 5; with 15,000 words it gives up after 32 s ("database is locked"), and trying again works.
- **The old app is still running** while release 1 rebuilds the project: with develop's app, edits of both before, during and after are all there. With December 1's app its edits fail from then on, with an error.
- **From December 1's app too:** killed 15 more times in 13 updates, also between its four migrations. Together 79 kills in 66 updates, none different. An update from there straight to the combined app gives the same as with release 1 in between.
- **15,000 words** (busy machine): 43 to 67 s once, then 5 s; at most 458 MB. Meanwhile the list of projects and another project can be used.
- **Teams** (`team3.sh`): 30 words, a phone-like and a second device, a server and a FieldWorks file; each round 50 random edits in Lite and about five in FieldWorks, five rounds each, one part updated after the other, with unsent edits. Server first (three teams, one of them with December 1's app and server) and apps first (two). After each round all three databases have the same rows, whichever versions they run, and the server equals its replay. The first sync after each change of version, with nobody editing, is 0/0 and changes nothing in the .fwdata: nothing is rewritten with other defaults (7 of 7 in the teams whose syncs had worked before; the two teams that were stuck because of #119 got 8/50, or the fault below). The combined server's first sync brings 167 changes to Lite, the custom fields, variants and reversal entries, and none to FieldWorks. Except in the team with the fault, Lite and FieldWorks end equal, apart from the known old headwords in links and orders of lists. The second sync of a round often brings 1 to 16 changes to Lite: FieldWorks' own answers (type "Unspecified Complex Form", a morph type it can't change, submeanings deleted with their parent). Develop does the same.
- **Release 1 to the combined app:** unsent edits kept, 11 kills in 10 updates without a difference, the same tables as from develop directly. A team with both: words, meanings, examples and links equal after each of five rounds. What release 1 stores without being able to read it (custom fields, variants, reversal entries) is all there after its update.
- **The old app again, on a project that release 1 has rebuilt.** Develop's app: works, rebuilds once more, its edits are kept when release 1 opens the project again. **December 1's app opens it too and shows every word, without any warning.** Each change then fails with a long technical message ("no such column: c.Hash") while the text stays in the field, so it looks saved. Its sync fails as well. Nothing is damaged, and release 1 opens the project as before, unsent edits included.

## A fault: one sync error that never goes away
Somebody deletes a meaning in Lite that has submeanings in FieldWorks, and somebody links a word to one of those submeanings, both before the same sync. FieldWorks deletes the submeaning along with its parent, then the link can't be added, and every sync fails ("not found in identity map"). It is on develop too, not new in release 1, but **#118, which cures it, is not in release 1.** In my run a project that was stuck because of #119 for four rounds had got into this state meanwhile, so release 1 didn't free it. With #118 merged in (only the usual "keep both" in `SyncTests.cs`) it syncs, 31/116, 15/0, 0/0, both sides equal; the combined app does too. New test on #118, which fails on develop's code. Without the link, develop and release 1 lose the submeaning silently.

## Not true in groundwork.md
1. "Not to the version of December 1 … it can't open a project any more": FwHeadless can't, but **the app opens it**, as described above. "Nothing is damaged" is true.
2. "Projects that were stuck because of #119 sync again by themselves": 1 of 2 did, see the fault.
3. "During that time a second window can't open the project. After 30 seconds it shows an error": only for a second copy of the program, and only if the rebuild takes longer than 30 s. Another window of the same app just waits.
4. "Failed to reconcile model versions … should hardly ever happen": a nearly full disk on somebody's device is enough. That is no reason to stop the rollout; look for "database or disk is full" beside it.
5. "A full disk" describes only the server. On a device without room for the rebuild the app says nothing and keeps the old data until the next start.

The rest that I could try was right: once only, closing does no harm, memory, either order, back to develop.

## Recording dialog
On develop too. Read-only texts have the same boxes as editable ones; on the white dialog nothing tells them apart. #403 shows them without boxes.

## Not tried
Phones, Windows, Mac, FieldWorks itself, the deployed server (its sync code ran, with a stand-in for Lexbox and no Send/Receive), uploading pictures and recordings, a login.

Scripts: `release1/`; they need the harness of claude/lab-tryout-29-lane3 and `Program.cs.txt`, `Fill.cs.txt` in it.
