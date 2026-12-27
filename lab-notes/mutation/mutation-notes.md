# Mutation testing of the FieldWorks sync: notes

Worktrees: /home/user/wt/mut (detached at claude/everything ca4b9b5c2, only for measuring), /home/user/wt/muttests (branch claude/sync-mutation-tests from origin/develop).
Tool: Stryker.NET 5.2.0 works, with the default VSTest runner. Tool, scripts and reports: mut/ beside this file.
1. MiniLcm.Tests against MiniLcm/SyncHelpers: 22 min, 413 mutants run, 275 killed, 138 survived, 163 not covered (out-minilcm/reports/mutation-report.json, text: mut/minilcm.txt).
2. Those survivors against FwLiteProjectSync.Tests: mut/run.py starts the mutated MiniLcm.dll with one mutant on (results saved after each: mut/resA.json).
3. LcmCrdt/Changes against LcmCrdt.Tests.Changes: mut/crdt.json, out-crdt.
Pull request: 264 (draft, develop). Branch claude/sync-mutation-tests. 58 planted mutants, each seen red.
"error" in resA/resD.json = the test failed ([FAIL] in the text) and the host crashed because of stopOnFail: that is caught.
4. Sync service: mut/dll/FwLiteProjectSync.dll with ids from out-svc (svc.txt); results resS.json.

## Verdicts

### Gaps closed in pull request 264 (all planted and seen red on develop)
| Mutant | User's loss | Test |
|---|---|---|
| diff of the name of a publication (2599, survived the wide run), complex form type (2134), its main flag (2601); writing system abbreviation and font (2840, 2841), picture file (2579; these three only run with the CRDT entry sync tests) | an edit never reaches the other side | UpdateDiffTests |
| deleted item check when adding/replacing publication (440, 556), domain (189, 681), type (390), part of speech (298 to 300, 779) | a deleted item is back on a word, FieldWorks can't add it, so the sync can stop | ChangesFromTwoDevicesTests |
| replace publication/domain removes the others (551, 675) | publications or domains lost | same |
| remove translation: which one (564, 565); from an older version (566, 568) | wrong translation deleted, or it can't be deleted | same, LegacyTranslationPatchReplayTests |
| add translation again (562); second main publication (767, 768) | translation lost; two main publications make reading publications fail | ChangesFromTwoDevicesTests |
| new sense on a deleted entry (309) | a sense without a word | same |
| move plus edit counted as 1 - 1 = 0 (2465 survived the wide run, 2586, 2410) | FwHeadless sends nothing to FieldWorks | SyncContextTests |
| place of a moved/added writing system (2876, 2877, 2879, 2887, 2889) | another default language | WritingSystemSyncTests |
| only the last of several removes happens (2170; caught in the slow tests, not in MiniLcm.Tests) | deleted things come back | DiffCollectionTests |
| counts of each list in the sync service (98 to 111) | not measured as survivors, tested because of the effect | ListItemSyncTests |

### Gaps in feature branch code, tests proven on the combined branch: mut/feature-gap-tests.patch (applies to claude/everything ca4b9b5c2)
| Mutant | User's loss | Branch, test |
|---|---|---|
| 2280 (and 2282 for variants): RemoveComplexFormsAndComponents skips an entry when ANY link stays | FieldWorks turns a component link around while the word keeps another one: the new link is dropped for good | claude/link-fixes, EntrySyncTests.SyncComplexFormsAndComponents_KeepsALinkThatOnlyLoopsWithARemovedOne_WhenAnotherLinkStays |
| 156: KeepFwDataDefaults, shown.Any to All | with two or more shown languages, a hidden one becomes the default again in FieldWorks | claude/turn-on-audio (197), AudioWritingSystemSyncTests.HiddenDefaultInFieldWorks_DoesNotBecomeTheDefault_WithSeveralOtherLanguages |
| 2856: existing writing system at index 0 | one added first on both sides is created twice, the sync goes wrong | claude/writing-system-retry (200), AddedWritingSystemSyncTests.AddedAsTheFirstOnBothSides_IsOneWritingSystem |

### Survivors that don't need a test
| Mutant | Why |
|---|---|
| 2197 (j-- to j++) | everything before the item is stable by then, so the first look always succeeds |
| 2284, 2241, 2243, 2248, 2250 to 2252, 2257, 2258, 2272, 2273, 2347, 2762 | shortcuts: the result is the same, only slower |
| 2371 to 2378, 2388 to 2396, 2354, 2416, 2745 to 2750, 2835 | guards that can't be reached, and messages |
| 2259 | the link is made new instead of kept; crdt.MoveLinksToTheirSensesEntry usually repaired it before |
| 2294 | the link of a complex form is made new when a client leaves out the id. Could be checked in UpdateEntry_WithoutTheOwnIdInItsLinks by comparing MaybeId (claude/variants-model) |
| 2431, 2433, 2438, 2439, 2442 | old translations with an empty id: the text stays, but the translation is made new. 2439 can throw if no text is the same. Low, claude/everything only |
| 2868, 2875 | one more move or another count of a writing system that both sides added; settles at once |
| 1128 | an empty snapshot file; snapshots are written in one step now |
| 2688 | FieldWorks' domains already come with the code from their abbreviation |
| 287, 290 to 295, 302 to 307, 775 | only run with LcmCrdt.Tests.Changes; creating senses through the API sets these values, so MiniLcmTests should catch them. Not run |

### Not measured
idsE.txt (195: comments, merging, variants, reversal, custom fields), half of idsD.txt (129), idsB.txt (85: reversal, variant types, custom fields in SyncHelpers), most of svc.txt (about 220: UnresolvedMedia, CrdtRepairs, import). Continue with mut/runD2.sh, runS.sh: they skip what resD.json and resS.json already have.
No product bug found.
To continue, copy the bin/Debug/net11.0 of the test projects in wt/mut to mut/ps1, ps2 (FwLiteProjectSync.Tests) and lc1, lc2 (LcmCrdt.Tests) again; I deleted the copies.
