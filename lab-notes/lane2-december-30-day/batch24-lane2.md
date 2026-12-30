# Batch 24, lane 2: claude/lab-batch24-lane2 at d925d69c8

Base: claude/lab-batch24-lane3 (all of it at 588c99780). In: #336 83c85f8b2, #308 0e0dc02d7, #319 1398feb4e, #331 2eb459906,
#311/#312/#315/#317 at 58b69c53a (switched off by default), #321 02ef142a8, #332 2288a4fcc.
Not in, on purpose: the 5 newer commits of #288 (e193f969e). History of lab-batch23 and lab-two-devices-e2e: checked, none is in.
CI, started once: Fork FwLite 52672816070, Fork API 52672819064 (queued). Lane 3's own runs are on an older commit.

## Pairs that clash, and what the second one must change
| Pair | What the second must change |
|---|---|
| #331, #218 | Row for a new dictionary is a `HomeRow`; the old dev-only create row and CreateProjectDialog go |
| #331, sync dot of SyncStatusDot | Keep the shared dot (grey for no server); "Only on this device" in sidebar label and method list |
| #331, list that says what is hidden | `emptyDictionary` and a slot for the button in EntriesListEmptyState |
| #331, tests that build CombinedProjectsService by hand | One more argument (LanguageCatalog) in DeleteProjectTests, UnreachableServerTests |
| #331, standard capitals of language codes | ProjectTemplate keeps `WithStandardCapitals()` and takes the name |
| #311, CrdtCommits sync index | Server migration's designer and snapshot must have IX_CrdtCommits_Sync |
| #321, all CRDT migrations | Recreated last: 20261230022843; LexBox and FwLite have no pending changes |
| #321, list by gloss (#301) | NOT shown by git. SenseRowFilterMapProvider passes on 3 new maps; CRDT and FieldWorks gloss rows search and filter custom texts. New shared test ListByGloss_FindsTheMeaningsThatHaveTheText. gloss-sort.test names the longer button |
| #321, #192 | Nothing: it compares whole search records, so custom texts count. CustomFieldIndexUpkeepTests proves it |
| #321, rule against used ids | Its random test restores with AllowExistingIds / SubmitCreateSense |
| #321, other filters | public.yaml generated again |
| #319, #243 (moving a meaning) | NOT shown by git, loses data: combining meanings of two words moved one first, outside the protection, and other words in texts lost their info. LexEntryMerge.HoldInfoOfWords now spans move and merge |
| #319, empty info of new meanings | GrammaticalInfoInMergesTests runs with no info and with empty info (14 cases, was 7). With empty info, or an equal unused one, the comparison with FieldWorks' own merge is narrower |
| #319, custom texts of merged words | HasBecomePartOf can't be static |
| #332, #329/#327/#331 | Labels follow the standard; the allomorph button is "Add allomorph" like its dialog; asserts on "USB Drive" would have become empty |
| #332, #308 | parts.number is a text |
| #336, newer Back handling | Closing an entry opened by a plugin made a new host, so its waiting request never got an answer. PluginSandbox keeps the id in a $derived. Real bug, worth moving to #336 |

The message of 5bd3b5080 names #273 for the list by gloss and #292 for empty info loosely: read #301 and 3ac32a4fe.

## Faults for others
- Whole-project check (9aa94414a doesn't know #308): MeaningWithSubsenses_MovedToAnotherWord and _Deleted are red with
  "FwLite Sense.ParentSenseId x1". The subsense becomes a normal meaning, so the parent is cleared: looks right. The check needs that line.
- Not checked: moving a meaning by itself (#243, no merge) may delete info that only words in texts name, by the same mechanism.
- Whole-project check finished: 60 tests, 58 passed, the 2 above red. RandomEditTests (with seed 3) not run. Full Playwright, WebKit/Firefox, integration and kind tests not run here.
