# batch: claude/lab-batch24-lane3 (Dec 30)
Base: claude/lab-batch23-b 0be9e8a7f (contains claude/everything 025d501a7). Head c2378681f. CI: Fork FwLite 52663654074, Fork API 52663656992.
In: #164 168a9da2f, #328+#329 1d440b628, #323 ade11f81a, #327 f2c16d57b. Not in: #333, #334.

## For the description of the combined pull request: clashes
Git conflicts, both sides kept
- MiniLcmJsInvokable.cs, IMiniLcmReadApi.cs, IMiniLcmFeatures.ts, IMiniLcmJsInvokable.ts, feature-service.ts, in-memory-demo-api.ts: allomorphs (#328/#329) beside the reviewed mark and the reversal index (#310). A rebuild changes nothing in the TS types.
- docs index.md: all three pages.
- ProjectSidebar.svelte: the menu now asks the list `views` (#327) for the reversal index too, so "Show me" can open it. Whichever of #310 / #327 merges second must add 'reversal' to `views`.
- 8 catalogues: one place each; compared by script with all parents: no text, translation or translator note lost.
Not shown by git
- #329 + the sync checks: EveryWriteTests was red, because AddAllomorph had no comparison with FLEx. Added SameEntryEditTests.Allomorphs_Added (FLEx's own insert, stem and prefix, composed text). Whichever merges second must add it.
- #327 + reviewed mark / #310: two headlines, 'review-words' and 'meaning-index'. 11 new in all. Left out: subsenses (read-only display), allomorphs (only FieldWorks projects in the Classic view).

## Pairs that meet for the first time
- allomorphs x subsenses x reversal index: new Playwright test; also by hand in sena-3
- allomorphs x custom fields: test files of both pass; a FieldWorks view has both, not looked at in one test
- allomorphs x custom views: not one of the view's fields on purpose (#328), so no view lists them; manage-custom-views passes
- allomorphs x reviewed mark: never in one project (Reviews only for CRDT, Allomorphs only for FwData). Checked in both real projects
- allomorphs x notifications/wrappers: MiniLcm.Tests wrapper tests, notify tests
- ws store (#164) x reversal index, custom fields, allomorphs: FwDataMiniLcmBridge tests of all four in one run (parallel classes)
- what's new x reversal index: new Playwright test (Show me only with an index)
- what's new x device language: new Playwright test
- device language x reversal/reviewed/allomorph texts: no code in common; more untranslated texts lower the share, so no language starts by itself yet
## Not from this batch
- event-bus.test.ts: 2 of 1738 failed once in the full run under load 15+ (an event of the previous test arrived late, 5 ms waits); alone 5 of 5 pass. Comes from batch 23 or before.
- One NullReferenceException in ASP.NET's RemoteJSRuntime when a page is left during a call. No code of ours in the stack.
