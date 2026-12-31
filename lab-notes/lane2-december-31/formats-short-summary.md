Hi! We ran your trial and our stored formats through the same tests.

**The result is mostly "both".** What FW Lite shows or edits stays in our format. Your typed entities (`Details`, `EntryReference`, `ReversalIndex`) are the way to add everything else for liblcm, beside it. We tried a small version of that: nothing stored has to change, and older apps keep syncing.

**Why ours for that part:** it stops circles when two devices make one, links follow a merge, and deleting a field gives the same result in any order. `FieldWorksData` keeps only one of two edits to an object, so it doesn't fit values.

**Next from your side:** entry references first, then the reversal index. We'd also love your read-back check after a save.

**When the branches are joined:**

- Leave out your copies of text values, field definitions and reversal entries.
- Both use the name `ReversalEntry` and model versions 3 to 5. Whichever isn't released first gets new ones.
- Use our ids for custom fields.
- Change items of list fields one at a time, so that two people's additions both stay.
- When links and a reference disagree, follow decision 4 in ADR 0005.
