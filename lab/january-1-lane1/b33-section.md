**Added in the thirty-third batch** (what somebody writes in a word that was merged meanwhile, screen readers and keyboards, photos that are still used, search by allomorphs, and whose edit waits). **Read this first:** the app now writes by itself in one case. If somebody wrote in a word while somebody else merged it, the writer's app puts that text into the other word after the sync, as an ordinary edit, and says so. **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #407 and #298, #417 | **Three places can speak about text in a merged word.** Saved before the merge arrived: the app takes it along and the message says where it is. Only typed: the page of the merged word shows it to copy, and "Undo merge" saves it. The page was closed before that could be read: the next one says it. New test in the browser with both at once: each text is named once |
| #417 and #399 | An edit that is redone after a lost connection and then refused leaves its message to the next page too, also while the page closes. **Fault found here:** that message went with the page. The random histories now also close the page like a browser does, and 360,000 of them lost nothing |
| #167 and #399 | An edit that waits for the connection belongs to the user who made it. **Fault found here:** in an open page, what a second user typed joined the waiting edit of the first |
| #399 and plugins | **Fault found here:** the second change of the same text in one batch of a plugin was refused because of the first. The last one wins again, and somebody else's change between them is still refused |
| #167 and deleted projects | **Fault found here:** closing the window during a deletion could leave unsaved words and recordings for a new copy of the project. The deletion is noted first, and finished by whoever lists the projects next |
| #407 and #167 | Both work in a sync: who is signed in is announced before it, texts are taken along after it |
| #407 and #415 | A recording that is taken along is a new use, so its file stays |
| #412 and all lists | The word list is a grid for screen readers now, no longer a table. No test, picture or script looks for the table any more |
| #412 and #416 | The notice about an allomorph in New word stands in the list that screen readers now know as one; their tests pass together |
| #415 and links from FieldWorks | Links from FieldWorks have no id, so looking for used files doesn't read it. Without missing files a sync doesn't go through all words any more |
| #251 and #412, #403 | A recording is only removed after a question, and the focus goes back to its field |
| #144, #406 and #399 | Each deleted word keeps its own **Restore** in a FieldWorks project, where nothing else can bring it back |

**Known limits:** An edit waits only in this tab. Who works without signing in on a project that somebody else synced last writes as that person, as before. If the connection breaks then, they leave the project, sign in as themselves and close the tab, that waiting edit is gone. If the answer to a save is lost, the text was stored and the word is merged before the page is back, the page calls the text not saved although it was taken along. Those of batch thirty-two still hold.
