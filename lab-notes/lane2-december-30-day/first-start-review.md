# First start (#346), independent review, started Dec 30 04:40 UTC
## Risk list, written before reading tests, description, or first-start.md
R1 Released versions before AppLastUrl (Mar 12, 2026) + FieldWorks-only user (no crdt project): counted as new -> asked. Those versions wrote localStorage `currentView` (Feb 2025 - Apr 2026) on every project open.
R2 Two windows: window A holds `ask:n` in memory, B answers; A's next opening writes `ask:n-1` over the answer -> answer lost, views change by themselves after restart. Same for close and "existing".
R3 Load fails or storage is full/unwritable: asked again at every start?
R4 AppLastUrl written before the check on the very first start (order of calls).
R5 Own choice still loading -> card or start view flashes / counts an opening.
R6 Custom view (own, deleted, still loading) with an answer stored.
R7 Paratext: card shown, or an opening counted.
R8 Choice in the menu in one project changes the view of another project already worked in.
R9 Choice from a picker that isn't persisted (activity preview) answers the question.
R10 Card pushes the list late (slow localProjects), or on coming back from a word.
R11 320 px, long language, focus after closing, screen reader names.
R12 Unknown stored value from a later version.
R13 Home text shown when the example button or Lexbox isn't there.
R14 Manager's default view against answer: order.
Traced: AppLastUrl first released code Mar 12 2026 (#2190); custom views Apr 7 2026 (#2215) moved view from localStorage `currentView` to project storage. Default-view heads unchanged since the trial.
R1 and R2 are real by reading. Fix: also count localStorage currentView; re-read before each write, first answer stands.

## Results (05:10 UTC)
Heads: claude/first-start aa631eae2 (095f032db, aa631eae2 are mine); trial branch: see its log (d64076f60 is the real change).
Planted 18 bugs in 74d214428. Author's tests caught 16; survivors: Paratext guard, own-choice-still-loading guard. Both have component tests now (start-view-card.svelte.test.ts).
Faults fixed, each with a test that failed first:
1. Version before Mar 12 2026 + only FieldWorks projects -> asked. Uses localStorage `currentView` (written Feb 2025 - Apr 2026 at every project opening).
2. Two windows: stale `ask:n` overwrote the answer; views changed at next start. First answer stands now.
3. 320 px phone with keyboard: card covered every search result. Hidden while searching.
4. (Devin) A pick in Paratext, or in a 4th opening in one session, changed other projects. Counts only while the question shows.
Trial branch: a deleted/unknown manager default gave Lite to somebody who answered Classic -> `defaultOrAnswer`, `comparableDefault(views, id)`.
Left: several windows can show the card more than 3 times (Devin 2). Pre-March-2026 FieldWorks-only user with lost browser storage is asked once (web host with changing port included).
Lite pressed on the card where no default is set isn't kept as own choice in the trial, so a later manager default wins; Classic is kept. Same rule as #334; a decision, not a bug.
Card timing with preferences slowed by 400 ms: appears 40 ms after the list frame, before the rows. #316: 15 conflicting files, not tried.
Storybook locally: VITEST_CHROMIUM_ONLY=true plus a temporary playwright({launchOptions: {executablePath}}) in vitest.config.ts; 7 stories pass, story fails without the home line.
Extra worktrees of mine: /home/user/wt/fsr-edit, /home/user/wt/fsr-lab (can be removed).
