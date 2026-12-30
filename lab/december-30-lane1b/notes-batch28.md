# notes-batch28 (start 19:53 UTC). Worktree reader-vl, branch claude/lab-batch28, logs /tmp/run/b28
== 20:03 merged all six + #389 tests; res in added-words (unsaved stays), more-than-added (sent). Playwright from detached worktree b28ui, port 5281, config pw.b28.config.ts
- 20:10 pushed merges; newest finds27 dcad6dd8f in. Custom-field timeouts: Vite reloads the page when a .NET build in the same worktree writes the generated types (rto-vite.log shows page reload; b28p's types written 19:49:52, the failures began then). Users can't meet it. To prove by touching a type while the test runs.
- 20:17: head 2cd6bd123. One of my checkouts failed on an index lock while I had a planted mistake in more-than-added.ts, so 0192149a6 has it; 2cd6bd123 puts it right.
- [combined] parts: removed word that stays (bin that survives a closed app x unsaved parts x `sent`), label "Download picture", test of a moved meaning that fills the variant's reference again.
- #373 (714fd3b71) lacks `sent` in hasMoreThanAdded: own text whose answer was lost counts as somebody else's there. Belongs to the reader's helper.
- The eslint error was in tests/ui/merge-words.test.ts:684, not error-toast-actions. The svelte-check warning went with the reader's commit 66f6e793c.
- Sync tests 105 passed, 1 skipped.
- 20:26: #349 2c9573694 merged (two more fixes), pushed. Running: pw-a (290 tests, first state), LcmCrdt l1, SyncChecks s1, build Testing; vitest.
- 20:31 head dca50ada8 pushed (all sources in, #260's c8c86cc4c has the same content). pw-a: 288 of 290; sense-pictures:753 (label, corrected since), unsaved-audio:213 (30 s limit, busy machine) rerun in pw-b. l1 257/257, s1 14/14, x1 105+1 skipped. Left out: claude/hold-opens-only-the-menu 4ac276ea7 (new, not in the job). Fork FwLite 52825395836 to cancel.
- 20:48 FOUND in tasks (drafts.test.ts:182, 6 of 8 on the busy machine): new meaning, 'a' saved by pagehide, 'b' typed, Escape: only 'a' saved. SubjectPopup. Tracing in wt b28dbg, port 5291.
- 21:03 DONE. Final fd62cb825. CI: FwLite 52839012083, API 52839016426, everything 52839020777. Loss in tasks fixed (popup), also on #167 dfce1c201. Vite reload proved. Left out: #391, #385's new commit 384cf7c9d, claude/hold-opens-only-the-menu 4ac276ea7. #185 lacks #167's last 3 commits.
