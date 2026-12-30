# keyboard (R38)
Audit scripts /tmp/run/keyboard/*.cjs, vite 5931 on wt/keyboard-lab (lane3 head d3af3a9ad).
Findings on lane3: every row of the word list is a Tab stop (1,464; the word is unreachable by Tab); ↓ in search does nothing (6 Tabs to first result); short pickers ignore typing; Alt+PageDown goes to first field, so a reviser of glosses presses 17 Tabs per word; save-and-next = Ctrl+Enter, wait, Ctrl+E (pressed too early it is ignored); focus lost to body after deleting a meaning/example; nowhere lists shortcuts.
Works: focus back after Ctrl+E/Esc, component picker, add meaning, pickers >=10, menus typeahead.
Plan: claude/keyboard-only (develop): pickers type-to-filter, save and start another (Ctrl+Enter), focus after delete, shortcuts dialog + docs. claude/keyboard-word-list (on claude/list-state): list one Tab stop, ↓ from search, next word keeps the field.
All fixes pushed: claude/keyboard-only f9cf1322b (develop), claude/keyboard-word-list (list-state). Left: wide tests, merge to lab (wt/keyboard-lab), shortcuts list + docs gain Alt+PgUp/Dn, ↓, Alt+↓ there; real backend; PRs; Devin; CI.
PRs #351 (keyboard-only), #352 (word-list). CI 52692076896 (list), 52692076670 + 52692076673. lab merged locally branch keyboard-lab in wt/keyboard-lab, not pushed yet.
DONE 2026-12-30. #351 claude/keyboard-only eafb65089, #352 claude/keyboard-word-list d7259d332, both in claude/lab-batch25-lane3 at 1633a7d6a (268 Chromium tests green before the last test-only commit; CI on lab not started).
CI: 52701115255 + 52701115273 (#351), 52698190378 (#352, queued; first WebKit run). Run 52695566687 on 55722056e: red in long-select:30 (twice) and add-another:169 (test fixed since), entries-list:441 flaky.
Left: fresh reviewer (NewEntryDialog with drafts in lab); screen reader; input methods on short pickers; letters don't jump in menus (bits-ui 2.16.4, cause not found); gloss is 8 Tabs from the word in the new word dialog, 17-20 in an open word (no "go to field" shortcut); translations of new texts; screenshots of the docs.
Mistake: first start of my FwLiteWeb had analytics on, one Mixpanel request at 06:08:06; stopped after 20 s, restarted with Analytics__Enabled=false.
