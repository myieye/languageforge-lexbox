# batch19 notes
Worktree /home/user/wt/batch, branch claude/lab-batch19 (from d825d8a65).
- merged both labs. 1516bf582 was no real merge (one parent), so joined with 247dc3cc5 by a commit with the same tree; both 4ec82ced7 and 247dc3cc5 are ancestors.
- EntryRow gloss branch: lang/data-ws, VariantBadge, "Variant of", showsField pos.
- tests written: MiniLcm.Tests/SenseRowFilterMapTests, GlossRowTestsBase (merge, homographs), LcmCrdt GlossRowTests, VersionRestoreTests (custom, merge, audio), comparison filters
- committed+pushed [combined] row/restore commit; next: vitest, playwright set, real app, generated checks
- 12:15 steps 1-7 done. HEAD 840f886a2 pushed as claude/lab-batch19 (NOT claude/everything). vitest 1547 ok, Playwright 245 ok, checks ok, EF no pending, types clean.
- Real app: /tmp/run/b19-app (serve.sh port 5397, vite 5519, try.mjs crdt|fwdata <code>, PHONE=1). FwLiteWeb stops itself when the last window closes. sena-3 = the repo's sena-3-live.verified.sqlite (CRDT). FieldWorks project = a small new one made by a throwaway test.
- #149 text: fetch the body, then `python3 /tmp/run/b19-desc.py old new <head> "<ci text>"`; FIXES and FIXES_TEXT in the script are for the merge fixes.
## Pairs ticked
gloss x merging+undo (GlossRowTests CRDT+FwData, Playwright, app) | x homographs (GlossRowTestsBase) | x custom texts, variants (LcmCrdt GlossRowTests, Playwright, app) | x filters #162/#239/#174 (SenseRowFilterMapTests planted, comparison test, Playwright, app) | x letters #191 (gloss-sort.test.ts, letter-finder) | x comments (LcmCrdt GlossRowTests, Playwright) | x fonts/lang (Playwright, app)
restore x variants, custom texts, merging, merged word, recordings (VersionRestoreTests) | x FieldWorks sync (RestoreVersionSyncTests) | dialog says custom fields stay (Playwright)
Open: merge claude/lab-merge-fixes-on-everything, push everything when told, PATCH #149, rows "In the combined branch" of #301 and #302.
- 402 more CRDT tests ok (random restores, history, stored formats, queries). Servers stopped.
