# review-412 (independent review of #412, started 08:02 UTC)

Worktrees: /root/wt/review412 (detached at the pull request; push with HEAD:claude/screen-reader-names), review412-lab, review412-base (develop). Remove review412-labbase.

## Own risk list (before reading notes)

1. Seen by sighted people: texts, sizes, hover, tooltips, focus rings changed? icons hidden by a parent style?
2. role=grid without cells/rowindex/rowcount/arrow keys; every row a Tab stop; a button with role=row loses "button"
3. aria-label that replaces visible content (label-in-name; hides status, badges, gloss)
4. Live regions: said at keystroke / sync / twice
5. Focus moves: while typing, on sync reload, phone keyboard
6. Label strings: not translated, Lite wording in Classic, wrong ws
7. Doubled: visible label + aria-label + tooltip + icon name
8. Tests changed to suit
9. Speed: ids per field, labels computed per row
10. Lab: lost lines on both sides

## Findings (08:20)

- Sighted: pixel compare of 18 scenes (desktop+phone; list, new word, filters, word, hover, picker, dashboard, tasks, activity) develop vs #412 AND lab before vs after: identical (r412/shots.mjs).
- #412 alone: role=grid promises arrow keys and has none; no row count/index. Arrows live on the word-stepping branch, one Tab stop on #352 (keyboard-word-list). Lab has both; lab lacks count/index.
- Preview texts: cause = Chromium drops a space next to Svelte's comment nodes. Fix = put the space inside the next text (no visible change, collapses)
- Page title: in a project it stays "Dictionaries" (home sets it). Plan: "<project> - FieldWorks Lite", never the word (shared screens, history)

## State 08:52 — #412 pushed d6662c979 (0c940277f + d6662c979); lab merged f58f7f4ef + local work

Fixed on #412: arrow keys in all grids (utils/move-between-rows.ts), aria-rowcount/-rowindex, title = project, preview texts, Resolve outside the trigger, refused from the BUTTON lost the focus, task dialog: no name / no focus in part-of-speech task / word never said, home h1 + main + language button name on a phone + rows as buttons
Lab only (belongs to other branches): resolve → focus on "1 resolved" (CommentPanel, comments branch), What's new links dark (WhatsNewDialog), placeholder of an open picker under the mouse (badge-list), PartHistories/MergePicker keys
Keyboard-only tasks (kb.mjs, task.mjs): add word + 2 meanings + example OK; task to the end OK after fixes; comment OK after fixes. Not said: "meaning added" (focus is on the button)
Speed (r412/speed.mjs, dev build, load 15-20): open 25 meanings develop 2.3/2.4 s, #412 2.6/2.0/2.7 s; lab before 3.1/4.0/3.5 s, after 2.5 s. Scroll 20,000 words: 17 ms a frame everywhere, p95 27-33 ms
Planted 7 faults (plant.sh): 5 noticed; unnamed filter picker and unnamed task dialog were not (axe takes the value for the name; aria-dialog-name isn't a WCAG rule) -> test extended, both noticed now
Test: 7 tests, 22 s a round, 28/28 in 4 rounds at load 17. Lab: 12 tests, about 45 s, because it has 5 more scenes with their own app load
Conflicts of the lab: compared the lines of #412 with those of the lab merge in both directions: nothing lost. OpFilter was named there already
Lab: a word brought back by somebody else no longer takes the focus out of an open dialog (EntryView)

## Keyboard grid

Lab = #352 (one Tab stop) + word stepping (arrows) + row count/index from #412. #412 alone: each row a Tab stop, arrows work. No Home/End/Page keys. listbox would drop the row role that ~100 tests and branches use, and rows hold a play button beside them -> grid kept

## Open

- "Add meaning"/"Add example": afterwards nothing is said, the focus is back on the button
- Buttons with a title equal to their name have the same description ("Add meaning" twice for some readers)
- 60 Tabs from the word to "Add meaning" at the end; no skip links/shortcut known to a reader
- Rows are h2 inside a grid; the context menu's wrapper still has a tabindex (known exception)
- The group name of a task's word is the whole preview: long for words with many meanings
- Tryout scripts t27-t30 look for [role="table"]; must become grid if this lands
- e2e home page object changed, not run

## Heads

#412 46ffa96f8, CI Fork FwLite 52937520942, Fork UI 52937520917 (52934324635 cancelled, older head). Lab claude/lab-review-accessibility f0d1ea53e = + batch32-lane2 03bd5803e

## Final (12:03)

- #412 d4d5bf650 (CI: Fork UI 52941510423, Fork FwLite 52941510433: only WebKit entries-list "adding entry at end" red = flaky on develop too, 4/16 each; failed job started again). Lab 2d980e960, pushed.
- A fault of mine found by CI and fixed in d4d5bf650: the wrong field of a refused new word wasn't focused when the button was clicked
- Whole Chromium suite (1491 tests incl. plugins) on the lab was NOT one unbroken run. a-photo ran before the restart (log lost, failures kept), partly at f0d1ea53e while files changed; picker-z on the final head: 594 passed, 5 failed by load, pass alone. 101 tests of the files that failed or matter again on the final head: 99 passed, 2 failed: language test (time-out, passes with more time), home-screen "stays busy while another one is deleted" (fails 3 of 12 before this work too: Escape right after a dialog opens)
- 5 more tests looked for getByRole('table') (drafts, lost-access, open-in-fieldworks, photo-and-sound): now grid
