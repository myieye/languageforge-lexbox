# cfloss: undefined custom field, and restoring custom fields
## Branches
- claude/unreadable-fwdata (#324, develop): the loss. liblcm loads an object half when part of it can't be read (LcmInvalidFieldException, XmlSchemaException) and only calls ILcmUI.ReportException. Now that throws and sticks.
- claude/restore-custom-fields (#325, base custom-fields-4-screens, has restore-version merged in).
- claude/long-word-preview (#326, develop).
- claude/morph-type-same-family (#193): the text "Only in FieldWorks".
- claude/lab-cf-loss: all of that on claude/everything 025d501a7.
## Facts
- FLEx Bridge: a text written while someone else deletes the field is kept by the merge; FixFwData (CustomPropertyFixer) removes it, only after a merge (PrepareForPostMergeCommit), not after a plain update.
- liblcm swallows InvalidOperationException itself (unknown elements): still unnoticed.
- Definitions missing in one sync and back in the next: tested on the lab branch; FieldWorks' texts come back.
## Scripts
/tmp/run/cfl-t.sh, cfl-pw.sh, cfl-pr.sh. Worktrees cfloss, cfrestore, unreadable, cfsmall, cfmorph.
## State (Dec 30, 00:50 UTC)
Lab aa315fe0b. CI started, not read: 52648256129 and 52648259233 (lab), 52648263641 (#325), pull request runs of #324, #326, #193.
## Open
- Not tried with the real server or FieldWorks; the FLEx Bridge part is from reading its code.
- On any branch with custom fields but without #324, the loss is still there: #222, #314, #303.
- A changed word writes its custom texts and its other fields as two commits, so they are two lines in the history and undone one by one.
