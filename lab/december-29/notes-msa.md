# msa notes; start 12:41 UTC Dec 29
- PR 430 builds locally (~2 min): net8.0 dll in scratch, copied over the test bin (new.sh). Fix gennorm2 post-build steps switched off in the scratch clone.
- Claims checked: #111's old code with 430: a text link naming only the info is cleared (confirmed by an existing test). CanDeleteIfSenseDeleted cures that, but two senses of the other entry then get two infos. So: own check, one step per entry.
- Not found true for today: UseMsaOfOwnEntry loses nothing today, only makes duplicates when a rule needs the original.
- 13:05 pushed: 111, 171, 243, 287, 292, 117 (merges up). Next: lab-msa-in-merge
- 13:15 lab-msa-in-merge pushed; 8 of 12 cases failed before (12 of 12 with 430), pass now with both. MergeSyncTests+RareCases 181 green.
- 13:20 lab-msa-on-everything pushed; 343 FwData tests green on both liblcms. Running sync tests
- 13:33 done. On lab-msa-on-everything: 385 sync tests with today's liblcm and with 430; whole FwDataMiniLcmBridge.Tests (1827) with 430 only.
- Scripts in /tmp/run/keep: liblcm-build.sh, new.sh, both.sh (paths point to the session scratchpad).
- Open: FieldWorks' own merge of entries joins two infos that differ only in stratum (EqualsMsa); same as FLEx, left. When 430 is released: detour in MoveSense and spare copy can go.
