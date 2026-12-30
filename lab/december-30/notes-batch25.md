# batch25: claude/lab-batch25-lane3 (Dec 30)
Commits: 07252381e merge of the default view, 947fefc72 clashes + tests, e747aaa48 version in a test. Others pushed e3d61b366 (allomorphs-add) and cf2204fac (#340/#341, version 10) in between.
MODEL VERSIONS: batch 24 had 7 reviewed mark AND 8 subsenses, so the default view is 9 (task said 8). Now 10 = read-only fields.
## Clashes git doesn't show
- #310 x #334: meaning index route and menu item ignored viewService.ready: Lite's name and an open word's fields before the default. Fixed + test (red without each half).
- #304 x any new version: ReviewMarkTests named "version after subsenses", collides; now newest + 1.
- #327 x #333/#334: headline default-view; "matches highlighted" folded into search-more (11 new in all). The docs-link test now knows explicit anchors {/* #x */}.
- AddViewAssignment's Designer lacked the other tables: made again from the snapshot.
## Pairs
- default view x meaning index / subsenses + reviewed mark in a custom default / French device: new tests in default-view.test.ts
- default view x reviewed mark: ReviewMarkTests.ADefaultView_LeavesTheMarksAlone; activity with both looked at in the real app
- default view x custom fields: opening-view tests, custom-fields.test.ts
- default view x allomorphs: never in one project (no default or custom views in FieldWorks projects, allomorphs only there)
- default view x add-words: the screen doesn't use the view
## Upgrade (real app, sena-3 from develop and from batch 24)
develop: 0 -> 9, one full rebuild; batch 24: 8 -> 9, migration, nothing to rebuild. Second start: no rebuild. Folder sync both ways: same commits, all compared tables equal. LiveSena3Sync green (0 changes). Done at version 9, before #340/#341.
Folder sync into a project code with "_" is refused by the manifest's check (test data only; the app itself can't make such a code).
