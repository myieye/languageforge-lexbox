# reader34, started 16:10 UTC Dec 31

Set-up: worktrees reader34 (lab) and r34-dev (develop a4187395b); /tmp/run/r34: SpeedLab from claude/lab-speed29 + pictures + empty examples; lab-dev, lab-new, app-dev, app-new = Release builds.

## Own risk list, part 1 (before reading code)

1. "Blank" is not the same thing in SQL, LINQ on LCM, TS: tabs, no-break space, zero-width, RichString with several spans each blank, JSON escapes; NFC/NFD; a rich text whose span has only an object
2. Rule by writing system: audio counts as sentence for Senses.ExampleSentences=null but for ExistingSentence[ws]/tasks? a sentence only in a hidden writing system; translations likewise
3. Negations: != null and combos (|, not(), several conditions on one sense); null senses; a word with no meaning at all; word level vs row (gloss rows) level
4. Totals: dashboard, task count, drawer total, list count disagree -> "0 to go" with words left or endless task
5. Saved views/tasks/links made before: the stored filter text changes meaning silently; same view in an older app shows other words; ExistingSentence unknown in an old app -> error, not an empty list
6. Public API clients: exports "words without example" change meaning; docs; SQL translation failing for sort/count combos
7. Speed: correlated EXISTS over JSON on 36,000 examples, FwData walking
8. Task that fills an empty example: concurrency: two people fill the same one; example with only a translation gets a sentence for the wrong text; recording only in the empty example
9. #332: "Search" label vs aria label/tests/docs/i18n/other names left ("Filter")
10. #406: line "can be restored later" shown where it can't (FieldWorks project, no history, read-only, new meaning never saved)
11. #198: "Not synced" hidden for a project that IS on a server but logged out/never synced; "No gloss" for a meaning whose text is in another ws
12. #240: Record again loses the first take; length wrong (Infinity in Chromium webm), seconds rounding
13. #162/#381: label by view not updated on switching the view; name clash

## State 16:45

- #190 1c33d8b23: `hasExampleSentenceFilter` took a sentence of spaces for one (dashboard counted such words as translated); crossword plugin counted empty examples.
- Lab only (multi writing system filters x #190): `SentenceTranslation[en fr]` threw in FieldWorks projects; blank + separator + blank wasn't blank; demo didn't trim. New ExampleFiltersComparisonTests (300 random words x 3, 15 filters, both backends = plain scan) and random-subjects.test.ts (task filter <=> task has a subject, 900 words).
- Saved views store `missing: 'examples'`, not the filter text; tasks are made from code. So an older app shows its own older answer for the same view (fewer words), no error. `ExistingSentence` never leaves the app.
- History list (#380 8d5c9896c, #406 c146c42f2): "No gloss". It said nothing at all on #380 and "Untitled" on #406.
- Merge screens (#298 fef993572): examples with a sentence only. #273/#268 below still count all (the code moved to merge-labels in #298).
- Glosses/definitions of only spaces: left as they are. 0 of 50,305 texts in sena-3 are blank, filter "is empty" is exact by design.
- #144 fc7bdc365: seven... several-deleted-words split: 4 tests per device, one dialog at most; real WebKit 19 of 19, slowest 9.8 s (was 47 s). Planted: never a pile -> 3 fail; never spread -> 6 fail. Merged up: #302 362303a62, #380, #406.
- Data: /tmp/run/r34/base (develop), base-new (upgraded + variants, reversal, custom fields, review marks). 21,887 words. ab.sh = rounds, results out/*.jsonl
- 16:55 took in the newer batch33b (without the whole-project check and lab/mixed-builds-32; those stay on claude/lab-mixed-builds-32, don't bring back)

## 17:12

- NOTE: the first data set (base) has no pictures and no blank examples: SpeedLab was built before my change of the generator. Blank ones are cheaper to test than written ones; pictures not covered by the numbers so far.
- SpeedLab (quiet machine, release, 3 rounds): only the 1-letter search (+150 ms), missing example/translation filters (+85..160 ms) and rename of a part of speech (25 ms -> 2.8 s, known and wanted) slower; 1,000 changes 9.0 -> 3.8 s; delete part of speech 15.7 -> 1.5 s; develop's filter by part of speech 39 s without SQLite statistics.
- On the screen the filters run beside each other: dashboard 1.6 -> 2.4 s, tasks 1.3 -> 1.9, open example task 0.66 -> 1.5 s. Cause: HasPlainText = json_each in json_each. Fix for #190: one json_tree (62 -> 38 ms per 38,000). Worktree s33-190, not yet pushed.

## 17:31

- 3 rounds on the screen done (out/screen-*.jsonl, `python3 scrtab.py`). Worst: open the example task 0.64 -> 1.41 s, dashboard 1.57 -> 2.35, tasks 1.18 -> 1.73 (first use in a process; json_tree fix on #190 pending). List after the first letter: 1.07 -> 1.6 s the first time, warm +0.15; the dictionary check (2 searches) follows after it, so it isn't in the way.
- FINDING #407: TakeAlong(withUndated) read the whole history again after a first download/upload: 28 s / 20 s for 42,000 commits -> 0.65 / 0.47 s. Fix in r33-407 + lab (tests running). 1,000 changes: 30 ms, nothing new: 11 ms.
- base2: smaller history, with pictures and empty examples (gen2.log)

## 17:55

- Pushed: #144 ed916a9f4, #302 891b7e5fc, #380 15b9ed395, #406 1effa6c04, #190 772b2fe00, #298 fef993572, #407 288f81ad3. Lab has all.
- Lab: LcmCrdt filters + late work 357 pass; Chromium 98 (merging, restoring, tasks): 88 at first; 4 timeouts under load pass again, 6 were my notices helper after an edit under a running dev server (fixed, 8 of 8).
- #407 can't be merged into the lab (it is there in another form): cherry-picked.
- Soak 18 min: server 676 MB vs develop 578; page heap after collecting 163 MB (212 rounds) vs 118 (224), both still growing. Cause not looked for.
- after.sh: dev against app-new2 (only json_tree) x3 -> after.log

## FINAL 18:03

Results: lab/speed-34 (README, results). After fix on screen: example task 1.05 s (develop 0.54), dashboard 1.9 (1.4), tasks 1.5 (1.05), missing translations 0.5 (0.5). Still open: that half second (first use of each query), "first key" list +0.2 s cold, +0.15 warm; page heap grows faster than develop's; rename of a part of speech 2.8 s (known).
Not done: a full hour (18 min soak); two devices with a server (sync measured as commits applied, and the step of #407 by itself); pictures only for list, filters, opening; phones; #268/#273 still count empty examples.
No CI started.
