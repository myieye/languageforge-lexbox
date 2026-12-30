# notes-lostpeople (start 13:20)

Worktrees: lost (claude/lab-lost-people), lost-list, lost-dev, lost-cf, lost-ro, lost-al, lost-rv. Ports 5931..5937. Scripts in scratchpad/lost.

- 1: claude/photo-and-sound-in-list on claude/add-words (#365). Every word with a photo or recording shows them, written ones too (or the person who knew it by the photo loses it). Dictionary preview: only unwritten ones. Photos: only on this device, rows that stay 150 ms, 3 at once, shrunk to 192px, 200 kept. Long press played the sound at first: fixed.
- 6: claude/lite-words-on-dashboard from develop. 8: claude/add-meaning-in-page from develop (replaces #350's need).
- PRs: #379 photo-and-sound-in-list 7b4ef144c (base #365), #380 history-of-meanings d4ec076c9 (base #302), #381 lite-words-on-dashboard ee0c1d392, #382 add-meaning-in-page f720ddba7 (both develop).
- On existing branches: #341 9bf0707dd (2 and 3), #329 a8d75fc28 (7), #303 82ded8e38 (5: a custom field). Records updated.
- 2: fits the rule "protects what is there"; only the text of a word without any text, looked at when it is opened; recording stays protected; task for it still hidden in such a view.
- Lab claude/lab-lost-people from lab-tryout-25. #379, #380, #303's commit are cherry-picked there, because their bases bring other work (restore late, add-words base) that the lab has in another form. Merging the branches later: take the lab's side in EntryRow, ListItem, HistoryView (shownId in own/rowInfo).
- What's new line only on the lab (#327 has the list).
- Planted: long press guard away, list downloads photos, field locks after the first letter, history of the wrong object: all 4 caught.
- 20,000 words in the demo: median frame 17.5 ms with/without media, 8 photos read in a fling.
- Port 5933 belonged to another helper: Playwright silently tested their code. Used 5963+ then.
- Open: real phone, WebKit, real app; photos of other devices have to be opened once ("Load picture"), no download for a whole list.
- END 14:41. Lab 4fa5bd68d. Lab in Chromium: all touched areas pass. CI by hand 52768390731 (lab), 52768394249 (#379), 52768398450 (#380). Worktree lost kept, others removed, processes stopped.
