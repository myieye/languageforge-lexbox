- 06:45 started, wt g43 from a057b8927. Task 2: done by lane 1 (83dcd64a5, 3d4a85a31 on claude/lab-guards37), skipped.
- 07:00 task 1 design: room at the end of the word's scroll area as tall as the messages (CSS var/scroll-padding), stays at the end, room kept until scrolled away
- 07:15 task 1 on claude/lab-guard43 (c6d6d7644, a3a6ca9bc): NotificationRoom.svelte, buttons-below-messages.test.ts. Same on claude/messages-beside-buttons from develop.
- Task 4, work folder /tmp/run/g43 (t.sh WT NAME PROJECT FILTER, r.sh NAME). New branches, pushed, drafts to open: claude/logs-without-texts, claude/new-translation-in-activity, claude/large-dictionary-speed, claude/hidden-writing-systems (3 faults that stop a sync), claude/messages-beside-buttons; harmony claude/clear-log-after-upgrade. All red without, green with.
- Local branches g43-NNN = additions to PR NNN, pushed once chain.sh/chain2.sh tests pass: 258, 324, 123, 191, 188, 427. Conflict notes are on #153 already.
- 07:25 drafts opened + unsubscribed: #428 logs, #429 translation, #430 speed, #431 three sync faults, #432 messages, harmony 22. Pushed to #379, #324, #258, #191. #123 test doesn't compile there (needs the migration of links to meanings). Waiting: #188 (p188.log), #427 (u427.log). PR texts of the changed ones still to update (pr2.py).
- 07:40 task 3: ffde53f9c (LateEditsModelVersion), on top of claude/lab-reader42-lane2 87460a7b6, merged into claude/lab-guard43. 91 tests pass.

## Where the homeless fixes are now
New drafts: #428 logs (9b321dcbb, ca05cb037) | #429 translation in Activity (cde8fd996) | #430 compare all words, pages of the list (78ab689e5, 3970ecb84, 89d14e9fb) | #431 hidden writing system, link turned around, link to a moved meaning (fa8db7f5f, def1cad8b, cd76e548f, f2156ed9d, 987f31726, a1484a324) | #432 messages (c6d6d7644, a3a6ca9bc) | Harmony 22 the log after an upgrade (39b4b458f), also on #188
Put on existing ones: #324 1d7f75bcb/184bc1fad | #258 697139587/dc64a6bd5, b447f9410/b6ecc7fd7 | #191 84da3aa31, a3327ff48 | #192 09c4135be, ba0ed07a3, part of cddf0b04d | #379 ffe46ea40 and unwrittenName of 685ca9c05 | #427 f331fd9b5
Had a home already: conflict notes 993623951 = #153 | 44faf7493, 417677034 = #331 | 796ada162 = #118 | 7f59647fc = #412 | 9f6d20bc9 = #331, 96263ddc4 = claude/missed-events | 9fd176e01 = #288 | 46aa4e08c: replaced by #427

## No home, because they join features (commit: what it joins)
- 3b5b00a37 hidden writing systems with audio and retries: #431 + #197/#254 + sync checks (its known failures)
- 8f6c01497 history of a word is fast: #288 (merges) + the review mark (ReviewQueries)
- d205fcc9c stop at a repeat in merges: #288 + restore (#144/#143) + late edits (#407) + reversal entries
- 33235939a: version restore (#380) + skipped edits (#281); its merge part: #288/#298 (MergeOutcomes) + #281. Not put on #298 while reader42 works
- 80bc41fb5 Edit word dialog after a merge: #298 alone, waits for reader42
- fa1cd71b6: #385 + #281 | 174d78cc2, 913212918: #258 + #180 | cfdab233e/0e7f05efa (test): #258 + #180
- 91abf6168, 2652d77e3 reset by an older server: #214 + #275 (SentToFieldWorks)
- 6247d4f06 text about allomorphs: #144 + #328
- 2824f0e26 was split by lane 1 (#426, #202, #284)
- ffde53f9c and the guard tests 83dcd64a5, 3d4a85a31: merges (#288) + late edits (#407) (+ custom fields and subsenses for the guards)
- c1ed19e16 routes of the try-out server: combined branch only
- Tests only: 86ee9b77f (#123 + the links to meanings' migration; doesn't compile on #123), 1ce3f9a33/833af3bd0 (applies to #214, not put there), c187c7037 (release 1), 8884fa0b7 (added writing systems, audio, custom fields), 2f5bc6518 (#389 + custom fields + recordings), c2eea9da2, 44144a396 and the rest of cddf0b04d (queries of several features), d61d6696a (simulator), 064148d11 (replays)
- From the review of all texts: 056a72bae, 7dbca2dd1, dbda3ddb7, see the table in texts39.md; not looked at here
- 07:45 done. CI of the pull requests still queued (runs 531045788xx to 531049280xx). #191, #192, #379, #427 get no CI by themselves and weren't started. Harmony 22: no CI run, 516 tests local. Only worktree left: g43
