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
