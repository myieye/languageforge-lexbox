# Custom field targets (claude/custom-field-targets, base claude/custom-fields-3-sync #222)
Worktree /home/user/wt/cftargets.
- CustomFieldDefinition gains DestinationClass (class name, null when 0) + ListId (guid, null when empty); create+edit change carry both; migration 20261229211016_AddCustomFieldTargets; no new model version (develop has 0-2, custom fields are 4 here, unreleased).
- Red run seen first: 7 LcmCrdt, 3 bridge, 3 sync failures. Logs cft-red-*.log.
- Extra bug found: field remade with name in other accent storage -> sync updated definition forever (name can't be in edit change). Fixed in CustomFieldDefinitionSync.
- Correction to 03-attack.md M2: MiniLcm.Tests CustomFieldModelTests.IdsNeverChange already had a composed/decomposed pair; the attack only ran LcmCrdt.Tests. Added pins in all three projects.
- liblcm can't save objects with Numeric/Float custom fields. File keeps only class,type,name,label,helpString,wsSelector,destclass,listRoot.
- ADRs 0003-0005 in docs/dev/adr.
TODO: green runs, fixtures, planted bugs, sena3, commit, PR, workflow_dispatch.
- IMPORTANT: planted bug M2 ("name not normalised") changes NOTHING: UUIDNext 4.2.4 NewNameBased normalises to NFC itself. That is why no test noticed. A real one (un-normalised names get another id) is planted as run C in cft-plant2.sh.
- Commits bcf8330d4, 715bc93aa pushed; Fork FwLite run 52616429493. PR text draft /tmp/run/cft-pr.md (placeholders @@LOCAL@@, @@PLANT@@).
- Fork FwLite 52616429493 (.NET) red only in FwDataFactorySaveTests.CloseSavedProject_IgnoresErrorsThatAreNotAboutSaving: "writing system 'en' already exists" while making a project: race on the shared writing system store between test classes that create real projects. My 25 new one-project-per-case tests raised the odds; folded into a few tests, then re-dispatch.
- DONE: PR #314 (draft, base claude/custom-fields-3-sync), head 0c215f79d. Fork FwLite rerun 52619474437, result not seen. Fork API not started (its sync worker tests use definitions).
- Local green at the final code: MiniLcm 84, LcmCrdt 391, bridge 24, sync 50 (incl. LiveSena3Sync, FirstSyncOfCustomFields).
- Open: nobody but the author read it; lane 1 merges, then #149 per PR section "When #149 takes this in".
