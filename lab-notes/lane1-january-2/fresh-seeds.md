# Random long tests with new seeds (January 2)

CI always uses the same seeds. This branch runs the tests that take a range with seeds from 20000 on: Fork FwLite 53345635398.
Never merge it. Only the commit for `CopiedDataRandomHistoryTests` is worth taking over.

| Test | Result |
| --- | --- |
| `CopiedDataRandomHistoryTests`, seed 20000 | A fault of the test. The order of the meanings in a search record isn't fixed, and the comparison allowed for that only within a line, but definitions are on lines of their own. Cured here; 20000 to 20039 pass |
| `OldLinkHistoryTests`, 11 of 600 (20023, 20063, 20105, 20163, 20258, 20391, 20405, 20408, 20423, 20493, 20560) | The known difference "keeps a link whose sense had left the deleted entry", as in 4 of the first 600 |
| `OldLinkHistoryTests`, seed 20366 | A third kind, not accepted by anybody yet. See below |

**Seed 20366.** The old app refused a link to a meaning because it would have closed a loop. A replay accepts it, and it stays. At the end
there is no loop, and no other link is missing. The likely reason, from reading the history: the loop went through an older row (
4516) that named the entry its meaning had left. Somebody had added the same link again under the new entry (5df7). The old app kept both
rows until the next sync; a replay keeps only the new one, so there is no loop at that moment. The app refuses such a link before it is
written, so it takes two people who add links at the same time. Nothing is lost: one link that somebody asked for appears, in FieldWorks too.
The test's list of known differences is unchanged.

## The other jobs

Green: random plans (20000 to 20499), merges after a stopped sync, links and forms, restores. Three jobs were red, with five histories.
Each one fails again here with its seed, except 20008, which was only read. None is a new loss in the code of #149.

| Test and seed | What happens | Kind |
| --- | --- | --- |
| `RandomRestoreInTreesTests` 20008 (with an older app, and merges) | The step looks up n11 in the second project, where Ben doesn't have it yet, because the killed syncs stopped at another point there | The test, by its stack trace. Not cured |
| `RandomRestoreWithOldAppTests` 20060 | A word is deleted on one device while FieldWorks had moved its meaning to another word. The app of December 23 shows the meaning without its examples. Lexbox, FieldWorks and the new apps have them, and so has a fresh download in that same old app, so only what it keeps ready is out of date | The released app. Release 1 rebuilds each project once, which should cure it; the update itself wasn't tried with this history |
| `RandomCustomFieldSyncTests` 20108 (3 times out of 3) | FieldWorks deletes a field, makes it again and types fr:t0. During that merge somebody in FW Lite deletes the word and restores it, with the older text en:zero. fr:t0 stays, the model expects en:zero | No newly typed text is gone. Probably restoring doesn't write a text that hasn't changed; that wasn't traced, nor whether FieldWorks has the same at the end |
| `RandomMergeTests` 20011 | A meaning is deleted in FW Lite, a second device adds an example to it, and a FLEx user edits it. FLEx brings it back without the example | Known limit, in the simulator's README. The oracle excuses it for texts, not for something new in it |
| `RandomMergeTests` 20014 | One FW Lite user moves a meaning, another deletes it, and a FLEx user edits it. Chorus had left it in both words; the delete takes the original, and the copy without the edit stays | Two known limits together. `DoubledSenses` doesn't recognise the copy when the original is gone |

No list of known differences or failures was changed. The oracle's two gaps, 20366 and 20108 need somebody's decision first.
