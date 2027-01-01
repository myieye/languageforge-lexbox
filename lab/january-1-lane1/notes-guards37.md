# notes-guards37
Branch claude/lab-guards37 from 125981686. Written January 1, 06:12 UTC.
- Point 5: real. 8f60fc5d7 (also on claude/rebuild-first, #257, as 5ab7cf90a, adapted). Without it a note typed in a word merged meanwhile is dated as sent and hidden for good.
- Point 2/7: 83dcd64a5 + split. Mutations tried: a new field and list on Entry and Sense, and removing one line in each of the six places; each was caught.
  Hole: citation form typed in a merged word is lost at the sync with FieldWorks when Lite merged or the repeat setting is on; MergeSync.WithEditedTexts, withCitationForms default false (documented in fwheadless-merge.md:176). With true, 213 merge tests pass.
- Point 4: b62fe0676, run 53097808367 (Fork FwLite, suite long). Old app built from 73da8090a: 6 seeds fine locally.
- 07:25: run 1 (53097808367, b62fe0676) done: 20 green, 9 red, 1 stopped at 60 min. Run 2: 53106485915 on 912208828, queued; should show green for both restores jobs' RestorePart, all pairs, the large project, plans, links.
  Expected red in run 2: "restores with merges, and with a real older app" (seeds 7, 57, 61) and "Random merges in the simulator" (17, 23, 28, 31).
- Seed 12 of the old-app restores was a real loss: 74f7a08e2, LateMoves.cs, belongs to #385, not pushed there.
- Seed 7: what the FAQ says (move arrives after the restore). 57, 61: the place it was moved to is deleted too when the word is restored, so it goes to its old place. Same without OLD_APP.
- 23, 28, 31: a meaning is in two words afterwards (Chorus doubles what one moves while another edits it). 17: not proven, looks like the README's "delete and edit in Lite, later edit in FLEx". All repeat locally for 17 and 23.
