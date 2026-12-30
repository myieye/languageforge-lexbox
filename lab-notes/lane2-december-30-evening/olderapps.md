# merges-for-older-apps
Wanted (w2 merged into w1 in FieldWorks, combined g2a into g1a):
- every app: w2 gone, its meanings and links at w1; new apps, a new download, an old app updated later and a full replay equal; second sync 0/0
- typed before the merge into w2: in w1 at best, today's loss at worst; typed after seeing it: nobody can type on a word that is gone for others
- moved meaning stays where it was moved; added meaning is in w1
- old user deletes w1 (or the combined meaning) after seeing the merge: all of it is gone, w2 doesn't come back
- old user deletes a link that came along: it is gone for all
- undo in a new app: w2 back for all
Result: #389 (claude/merges-for-older-apps on claude/merge-dynamic), lab branch claude/lab-merges-for-older-apps, README in lab/merges-for-older-apps. B built; A tried in two forms, both wrong (undo; deletes by old apps).
Off = December 1 release in 35 of 35 cases. CI: Fork FwLite 52796680915.
