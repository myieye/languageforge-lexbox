**Added in the thirty-seventh batch** (all from lane 2: what a merge stores, a dictionary with 40,000 words, the texts of the app, an hour of work on two devices, and faults found on the way). **One migration, no model version and no change type:** `20270101050000_AddRowsOfEntrySearchTable` adds a small table to each device's database, filled from the search table, and nothing of it is synced. The next batch still takes model version 11. **What is stored changed:** `Merge:Entry` and `Merge:Sense` have a new member `SeenCommits`, and `Included` names everything that was merged into the two words or meanings, directly or through others. This form is meant to be final for release 2. **Harmony, in the folder here:** the write-ahead log is cleared after an upgrade that rebuilds the snapshots (39b4b458f, #188).

**Test projects made with earlier builds:** make new ones, as said at the top. Here is why this time. Merging was never in a release, so no real project has the older form. Nothing crashes on it, but the rules by which merges, their undo, and deletes of merged words apply changed too, without a model version, so **nothing recalculates by itself:** a device that has such merges keeps its old result, and one that downloads the project now can get another. In the new rules a merge that didn't name what had been merged before doesn't apply (both words are there), or a delete brings a merged word back, and a text that somebody left out can come back beside the other, because nothing says that they had seen it. Projects without merges aren't touched by this.

| Pair | Change |
| --- | --- |
| #288, #298 and #407 | A merge records the commits that its author had seen in the words and meanings it joins. So a text that they left out stays out, and one that arrived too late is kept. Before, that was guessed from the order of arrival |
| #288 | **Fault found here:** a text that arrived between looking at the two words and merging them counted as seen, and was hidden for good |
| #407 | **Fault found here:** after merging A into B and B into C, a text that was left out came back. What is taken along says now which word it is from |
| #288 and #407 | A commit that the author's app couldn't read completely isn't named as seen. Writing a late edit is tried again when it failed, and what a device wrote before its app knew merges is taken along |
| #288, #144, #143 and #407 | Following merges stops at a repeat, in restores, late edits, moves and reversal entries too |
| #288 and links | A link between two words that were merged meanwhile comes back with "Undo merge" |
| #192 and the migration | A save finds the search record of a word by its row. An index inside the search table would have kept a project from opening where SQLite is strict, so it is a table of its own |
| #430, #191 and the history of a word | With 40,000 words: the history of a word 12 ms instead of 262, comparing all words in a sync 0.9 s instead of 6.4, and a save 12 ms instead of 32. The letters beside the list aren't found again after every edit |
| #431 | Three faults that stopped every later sync: a writing system hidden in FieldWorks, a link that was turned around, and a link to a moved meaning |
| #258 and #324 | A Send/Receive that worked isn't taken for failed because of an error on the way. The advice for an unreadable record can be followed |
| #428 | **Fault found here, `develop` has it too:** the log file had every statement with the texts of the dictionary. Not any more, and the calls of the page are logged only in development |
| #429 | History and activity show the new translation, not the example sentence |
| #427 | In WebKit, what a closing window wrote last was lost. It is kept |
| #432 | Messages with Undo or Restore no longer lie over the add buttons of a word, or over New on a phone |
| #379 | A word with only a recording or photo has its name on its page too |
| #331 and #218 | A project that can't be read isn't called "Only on this device" |
| Texts of the app, lexbox.org, emails and the guide | About 130 corrections, comments for translators, and translations back that a rewording had dropped. A sync that can't read a change says so. A sync over Wi-Fi with a full device says so |

**Known limits:** When two people merge the same two words at the same time and one left out their own text, it comes back, visible, with a message. An own edit of the remaining word, with a merge dated on its arrival and the app closed right then, isn't put back. A crash still loses the field with the cursor, where no draft is kept. Reloading the page ends a Wi-Fi session without a word. Opening a FieldWorks project shows grey rows for up to 26 seconds on a busy machine. Those of batch thirty-six still hold.
