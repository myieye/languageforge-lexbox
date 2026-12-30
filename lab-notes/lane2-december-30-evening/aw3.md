# aw3 (started 14:02)
Own risk list before notes: R1 "unchecked" not on the device -> next start adds twice silently (open case). R2 topic for a known word is sent fire-and-forget after the word was forgotten -> topic lost on failure. R3 resume() of a draft before adoption -> new copy without photo, and forget() deletes the stored photo. R4 connection lost during the search -> saved unchecked after reconnect, silent duplicate. R5 put back while unchecked -> unchecked add. R6 first Enter, stalled, closed -> topic gone. R7 two windows: one gets the draft, the other the stored word.
Plan: StoredWord.unchecked persisted, search moves into AddedWords, one place says "already in the dictionary".
Worktree /home/user/wt/aw3, vite 5311, /tmp/run/aw3-pw.sh
14:35: fixed on local branches aw3/316 (61591291e), aw3/355 (93c071135), aw3/349 (a378a2c1d), aw3/373 (c510dab1c), aw3/374, aw3/375 (4048d5652); batch in worktree aw3-batch. Not pushed yet. Histories: 16/16 green new code; old code fails history 16 "there twice for nothing" (open case found by the random test).
Pushed: #316 7a8516a20, #355 aaa22cd02, #349 57c0f063d, #373 fdfdd41e6, #374 4a2af84cb, #375 f81d93ccc, batch26-lane2 472efdadd.
Verdict on the design: keep it. Owner rule: text belongs to the field's draft until complete, then to the stored word (session lock); the store now also says "unchecked"; the search lives in AddedWords. Not much smaller (TypedWord -35 lines, AddedWords +45).
Ran: Chromium 373 30, 374 35, 375 60, batch 72; WebKit on #349: 8 histories, 16 page tests (1 worker; with 2 workers on the loaded machine two timed out). 8 plants caught. Old code fails history 16.
Open: two windows splitting word and draft of a closed one while the backend stalls (read, not tried); only the last known word is told; fresh seeds 9200+ not run; no phone, no real .NET app.
Test config: tests/ui/aw3.config.ts (ignored), /tmp/run/aw3-pw.sh. Worktrees left: aw3, aw3-batch.
