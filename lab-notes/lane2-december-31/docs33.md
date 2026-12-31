# docs33 (started 13:14 UTC). Worktree /root/wt/docs33, branch claude/lab-docs-on-batch33 from 8966b5c2e

Real app: /tmp/d33 (start.sh, pids; app 5980, vite 5985, repl 5987 via p.sh). Merging in CRDT projects off, as shipped.

## Findings (app)

- (word deleted) message "Traube was deleted / You can also restore it later in Activity." vs (meaning) "Meaning deleted / apple tree": two ways.
- New word: opened "This word may already exist": its buttons cut off at the bottom, must scroll.
- Example project: languages are called "en", "de" where the full name shows (Tasks "en Eng" beside "French fr", Add words "Word de"). TO FIX in ExampleProjectData.
- "Reset" (filters) vs "Clear filters" (list), same action. Box "Filter 7 words" but shortcuts and guide say Search.
- Recorder: "Discard" beside "Cancel"; "Audio saved locally" (jargon). Guide record-audio lacks the last step Save audio. TO ADD
- sena-3 blank examples count as examples (dashboard 1,083 of 1,462, only 125 with text)
- Dashboard: "examples for every meaning" counts words without a meaning as missing (4 / 9), the cards for part of speech and domains leave them out (6 / 8): two totals side by side.
- Meaning without text: "No gloss" (list), "Untitled" (Activity detail).
- "Local only" (home) / "Only on this device" (sidebar, sync) / "Audio saved locally": three ways. TO FIX
- Activity: "Not synced" with a crossed cloud on every row of a project that is on no server.
- After Restore of a meaning in History nothing says it worked (undo says "Change undone").
- merge-words.md last section is wrong as shipped (FieldWorks merges come as moves + delete, #389): TO CORRECT. #407 has no docs passage: write it on #407.
- whats-new entries: 'comments' has no Read more though fw-lite/comments exists (lab only).

## Fixes pushed (13:45 UTC): #332 c4e5fef61 ("on this device"), #384 0bad509c4 (language names, dashboard total), #198 65dd219e7 ((no text)), #406 560e42faf (X was restored). #398: "after the entries" in SearchFilter, running tests, not pushed yet (worktree d33-398)

Not yet merged into claude/lab-docs-on-batch33. Then: docs edits, screenshots, docs-by-feature.md, PR passages (#407 merge, #414 file not arrived, #251 save audio)
13:55 UTC: #398 7b6906b93; guide passages #186 43e16de5e, #197 0142fd049, #127 75696ebed, #407 157954360 (NOT merged into the lab: the label is only visible with merging switched on; #407 also has 53ce5ff18 of someone else). All others merged into claude/lab-docs-on-batch33 (.po: ours + extract). Tests running: /tmp/run/d33/pwlab.log, tlab.log. Left: screenshots, docs-by-feature.md, final check/lint, PR bodies, technical pages.

## FINAL 14:12 UTC, head a60bcc4da

- Lab tree: svelte-check 0, eslint 0 on changed files (tests/ui only on the PR branches), 123 Chromium tests, LcmCrdt 88, docs build, label test.
- #407 NOT merged here (its docs passage needs merging switched on; also has 53ce5ff18 of someone else). When it is: keep merge-words.md's last section from here.
- CI: #332 52977268647, #398 52977271223 (dispatched), #384 52974944497, #198 52975010666 green, #406 on 68f249ff5 52976256985.
- Lists of faults: lab-notes/docs-by-feature.md
