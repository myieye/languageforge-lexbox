# Notes: four screens (Dec 26, done 21:05 UTC)

| PR | Fault | Additive |
| --- | --- | --- |
| #177 | ad1686ce5 | 33f59ce8f |
| #144 | d673b18af | b1cd77bd4 |
| #156 | cba12d9e5 | 23195f69c |
| #162 | 2319a7587 | 3913a7844 |

## What a reviewer should attack
- #177: the row says "Variant of" when its FIRST meaning shows nothing, even if a second one has text (the row only ever previews the first). VariantOfLine uses the headword stored on the link, no homograph number. The badge is gone from the heading (list keeps it). DictionaryEntry now shares mainEntries().
- #144: EntryView re-reads getDeletedEntry on every sync event while the open word is deleted, with mutate() instead of refetch(), so the button keeps its focus. The message after deleting: never expires, covers "New" on a phone until closed; many deletions pile up. Not shown when a word is deleted from its own menu and then closed. In a synced project it doesn't carry the "may be gone" note. FieldWorks path (getEntry before the delete, createEntry later) only tested with a fake.
- #156: the dot is counted only on sync events. Changes that come in by folder or Wi-Fi sync are not counted in the sidebar until the next Lexbox sync event. "Unknown count" is grey, not green. After a failed sync the button doesn't wait for the server's count any more. "Tried at" goes when the status turns to Success.
- #162: a second count (no filter at all) runs only for an empty result whose first count is zero; not measured on a FieldWorks project. The line "Filters are on" can blink for a moment at each letter typed. ActiveFilters must list the same filters as hasUserFilters(): a new filter needs a chip (custom fields on claude/everything have none). Removing the last chip leaves focus on the page body. The place is a polite live region, so opening any listed word reads it out.

## Merging into claude/everything (tried with merge-tree, not resolved)
- #156 merges cleanly. Its new sync-dialog tests look for "Sync now".
- #177: catalogs, EntryRow.svelte (there sensePreview is an object: keep `!sensePreview && isVariant(entry)`, print `sensePreview?.value`). #195's tests need the new button names.
- #144: ShadcnProjectView, notifications.ts (take theirs: displayAction already returns a dismiss function), EntryMenu (keep deleteWarning AND the notice).
- #162: catalogs, BrowseView (ActiveFilters after UnreadCommentBar), EntryView header, MissingSelect (same as theirs plus `export`).

## Not done, with reasons
- #156 classic result: its message already stays until it is closed (AppNotification.promise is infinite by default), so the doc's "passing message" is wrong. #107 rewrites the same view.
- #144: message when a deleted open word is closed.
- #162: per-filter hidden counts, "All done", skipped words.
- Not tested: WebKit, screen reader, real phone, real FieldWorks project, real sync, docs site build.

# Follow-up, Dec 26, 22:07 to 22:45 UTC
- #144 58e767266: one notice at a time (`restore/open-notice.ts`, one per open project). It looks again after every change of entries, so another window and a sync count too. Real app, two windows: works. Devin: 1 finding, a choice (older deletion in a FieldWorks project).
- #162 beaf43329, test split in 8dc173730: the morph type filter offers only used types. No new API: getMorphTypes already brings the counts (25,000 words, CRDT: 4 to 8 ms, 37 ms cold). Unused types of a wholly selected group are hidden while another in it is used, otherwise the Lite default would list all seven. Devin: 3 findings, not changed, see #162. Not tried in the real app.
- Attack: after "all but Affixes", the first clitic of a project arrives unselected. ActiveFilters and MorphTypeSelect must both use offeredMorphTypes().
- Merged up, no conflicts, tests passed locally: #195 7998f1cf0, #231 5d3994e45, #166 9efaeb84b, #107 261aa3ca7, #191 764c4c455. Skipped: #252, #253 (lab). Worktrees /home/user/wt/195, 231, 166, 107, 191.
- claude/everything: `open-notices.ts` is now `open-notice.ts`; ShadcnProjectView calls watchOpenNotice().
- CI (23:15 UTC): green on #144, #195, #231, #107. #162 beaf43329 green, but its long test needed a second try in WebKit and failed twice on #191, so it was split; new runs for #162 and #191 not finished. #166: only the known entries-list.test.ts:441 in WebKit failed, job started again (52019232071).
