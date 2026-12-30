# Job 1: "plugin writes require user approval"
- Cause of flake: full Chromium (local config, /opt/pw-browsers/chromium) sends a click to the host's IFRAME element for <15ms after body pointer-events is restored; the plugin never gets it. Forced: raw click at 0/5 ms: 0/8 arrive, 30ms+: 8/8. Headless shell: 0 of 40 fail. Product not at fault for this. First click can also beat the plugin's click listener (1 of 12).
- Checking separately: two writes at once + double click / deny.
- NB first 8 diag runs used chrome-headless-shell.real (past the machine's browser wrapper) by mistake; local demo only; corrected.
- Two writes at once: deny/escape ask for the 2nd properly. Double click on "Add entry" APPROVES THE 2ND, NEVER SHOWN (real fault, on develop). Fix on claude/plugin-write-approval (worktree plugconsent, from develop): approve buttons wait 500 ms per request. Scripts /tmp/run/lr (pw.sh labels:5497, pw2.sh plugconsent:5498; vite.pid, vite2.pid).
- Done: PR 336 (claude/plugin-write-approval, 1b4f950a8, on develop, draft): helper clickInPlugin + 500 ms hold on approve buttons. Red 3/3, green 20/20. Forced race: raw 0/10, helper 10/10. Devin clean (1 note by design). Its fix is NOT in PR 332 or everything, so the flake stays there until merged in.
  Two sandbox tests (submit a form, leave its frame) fail locally in full Chromium on develop too; not investigated.
# Job 2: PR 332, head 2288a4fcc
- 6 commits: "Delete project", docs "Lexbox server", story button scope (CI failure), lint 's/'m, direction test (8 cases), blank only meaning in complex-form dialog (Devin's finding).
- 385 carried translations: same English apart from capitals/dots, placeholders ok. No speaker.
- Local: all changed Playwright files (Chromium) and 3 story files pass.
- OPEN: CI 52652047935 (old head) partly queued; only failure = the story, fixed. New run 52656833489 waits behind it. PR 336 runs 52655376498, 52655376483 queued.
- Devin API answers are compressed: curl --compressed, findings in .lifeguard_result.bugs/.withheld_bugs/.analyses.
