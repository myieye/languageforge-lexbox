# Semantic domain tree (step 5 of hierarchies.md)

## Part A: #261, claude/semantic-domain-tree on claude/semantic-domain-search (#174)
Worktree /home/user/wt/domaintree. Viewer only, nothing stored.

- Design (ux-expert): tree with closed levels until something is typed; flat ranked results with the path of parents while searching. Rejected: static indentation (top domains 100 to 330 rows apart), one level at a time, a tree while searching.
- domain-tree.ts: parent from the code (nearest existing ancestor), sort by number. option-tree.ts: generic rows, levels, ancestors. multi-select.svelte: optional `tree` prop. select.svelte (Browse filter): only the path.
- Reusable for parts of speech once they have parents. The option `parent` must not go in circles then, or the options of the circle never show and the path hangs.
- Found on the way: the filter box of long lists never had aria-activedescendant or aria-controls, because bits-ui needs its Viewport for that. Fixed for both selects with trackActiveDescendant.

### What a reviewer should attack
1. keep-highlight.svelte.ts: undoes the highlight reset of bits-ui within one frame. A fast second key press in that frame may be lost. Try it on a slow device.
2. A picked domain is in the list twice (pinned and in the tree), told apart by the prefix "selected:". Highlight, Ctrl+Enter, unpicking either one.
3. Focus and keyboard on a real phone after tapping the arrow; the arrow inside a treeitem with TalkBack and VoiceOver.
4. WebKit: only CI ran it.
5. Search rows are taller. Is the right result still on the first screen?
6. Right-to-left: bits-ui sets dir=ltr on popovers itself. Nothing in the app sets a direction yet.
7. Merge with #235 (order in the backend), #183 and #162 (selects) not tried.
8. aria-selected marks the highlight, not the pick (aria-checked does that). Devin's only finding; bits-ui does this in every picker of the app, so it was left alone.

Speed (dev build, CPU slowed 4 times, busy machine): open 145 to 233 ms, before 154 to 196; first letter 297 to 364 ms, before 260 to 279.
Real backend: tried once with an FW Lite project (the server built from #162's worktree, the viewer from this branch). Picking 9.1 by keyboard survived a reload.

## Part B: new domain under its parent in FieldWorks: not built, it can harm a sync
- Only the sync calls CreateSemanticDomain on FieldWorks (SemanticDomainSync.Add), when FW Lite has a domain that FieldWorks lacks. No screen and no plugin function in FW Lite creates domains, so today nobody would gain.
- LCM's Delete() also deletes the domains below. DeletePartOfSpeech moves them up first (PromoteSubPossibilities), DeleteSemanticDomain doesn't. The sync adds first and deletes last.
- So if FW Lite deletes 77 and adds 77.1, the new domain is created under 77 and deleted with it. Tried with a throwaway prototype and the real FwDataMiniLcmApi: 77.1 is there with today's code and gone with the prototype. By reading, the next sync would then delete it in FW Lite too; that wasn't run.
- Same fault today, from the same code, not run: deleting a domain through the API deletes its standard subdomains in FieldWorks. No screen can do it.
- If it is ever wanted: first PromoteSubPossibilities in DeleteSemanticDomain, with a test; then the nesting. Order inside the parent: FieldWorks shows the stored order, so 1.2 added after 1.3 would come last. The sync doesn't see the place or the order, MiniLcm has neither.

## Independent review (written before reading tests, notes and description)
Risks: (1) branch lost if parent object isn't in options; (2) code-less domain: label starts with a space, does the
highlight match after bits-ui trims; (3) tapping a parent's name picks it, does a code-less user mean "open"; (4) picked
domains in short lists aren't pinned, so hidden in a closed branch; (5) duplicate codes; (6) letters / "01" vs "1";
(7) keys after search+clear; (8) tree role kept when it's a list; (9) RTL arrows; (10) state on reopen; (11) all other
long pickers now get aria-activedescendant/controls; (12) CommandList/Item child snippets in every multi-select.

### Review result (final head 6e765f335)
- Fixed: 0832231 short lists (< 10) stay flat, because they don't pin picked domains and a closed level hid them. 6e765f3 opening a level scrolls the rows below into view; on a phone the lowest visible domain opened out of sight.
- Planted 7: caught 5. Ctrl+Enter on a pinned row now has a test. Removing the renderLimit growth in toggleExpanded still isn't noticed; LoadMoreTrigger covers for it.
- Attack points: 1 keep-highlight: Down/Right bursts 0 to 30 ms apart at 1, 6 and 20 times slowdown lost nothing. 2 fine. 5 right result still first; 4 results fit on a phone or in the popover instead of 6. 7 no conflicts with 183, 162, 235.
- Steps against before: code 2.3.1 or a word: the same. Browsing to 6.5.1.1 House on a phone: 3 arrows and a little scrolling, instead of over a thousand rows.
- Left alone: tapping a parent's name picks it. Reopening starts closed, also when a domain is picked. The spoken path uses commas, and so do some names.
- Not checked: real phone, screen reader, right-to-left layout.
### Deleting a semantic domain (part B above)
#118 already covers it: PromoteSubPossibilities in DeleteSemanticDomain, with 3 FwData and 3 sync tests. Nothing to add.
Reachable today only in theory: the sync passes on a deletion made in FW Lite, but no screen, HTTP route or plugin call deletes a domain (MiniLcmJsInvokable has the method, nothing calls it).
- CI green at 6e765f335 (run 52045621926), 1 flaky in WebKit: long-select "filter box of the filter tells screen readers": ArrowDown right after typing was lost. Guess, unproven: the example words arrive and bits-ui highlights the first result again (#174 behaviour).

### Follow-up: lost arrow key in the Browse filter
Real fault, reproduced in Chromium by holding back the example words: late words made bits-ui highlight the first result again, in both pickers, in Browse even when the results stayed the same. Fixed in #174 (8373578f4, watchLateResults), merged into #261.
CI then failed long-select "loads more options" twice in WebKit: useKeepHighlight restored an old scroll position after a key press. Also on develop. Reproduced with slow frames, fixed in 4e1c4ac8d, merged as 00b7eb859.
Both runs were still going at the end: 52052219384 (#174), 52052431931 (#261).
Not changed: opening a picker before the domain list has loaded shows no filter box, and what is typed is lost.

### One fix with #139
#139 merged into #174 (ee4e4464f) and up into #261 (25f26793b): its logic is in keep-highlight.svelte.ts, its tests unchanged, my own test and version (4e1c4ac8d) gone. CI green on both, no retries; Devin clean on both heads.
Trial merge into claude/everything (5b0c736fe): only select.svelte, semantic-domains.ts and .po conflict; solution in #261's description.
Open: Devin's small finding in #174, "dying"/"tying" guess "dye"/"tye".
By reading, not tried: if the first option of a long list is disabled (claude/everything has disabledReason), the first-item check doesn't recognise the reset, so the highlight isn't kept. Same in #139.
