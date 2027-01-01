**Added in the thirty-sixth batch** (drafts that survive a killed app, the page for adding words when somebody else signs in, faults found with a big project, and lane 2's list of open faults). **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony, in the folder here:** a push that fails is sent again in parts (#188, f592124ca), and an edit whose creation is missing is left out (cd5b1e787 on `claude/dynamic-changes`).

| Pair | Change |
| --- | --- |
| #427 and #167 | Text typed in a dialog or a comment is there again after the app was closed or killed, for its own user and for 30 days. The help page says so. A meaning or example that is brought back says so |
| #427 and 46aa4e08c | Two solutions. The copy in IndexedDB stays, the one in the local storage is taken out whole |
| #427 and #225, #349 | Before a project is deleted from the device, its question counts these drafts too, and they go with it |
| #316, #373 and everything above | A typed word is on the device from its first Enter, what was said stays while its word is saved, and Enter adds a removed word again. **Fault found here:** a word removed before the dictionary answered came back at the next start |
| #355, #374 and #167 | When somebody else signs in, the page for adding words starts again for them. Nothing more is sent for the words of the one before, they wait on the device |
| #343 | On a phone, the letters took a dialog that slides in for a keyboard and moved to the top for good |
| #412 | The task for semantic domains starts on its field |
| #199 | Comments stay unread when the app is stopped while a sync finishes. What arrived is announced also when the sending failed |
| #331 and every new project | A project isn't listed until its first download or import is complete, and a second running app can't replace it. **Two solutions met,** one is left |
| #425 | A big project comes from a folder in about half the time. With 25,000 words it took 145 seconds before, most of them after everything was stored |
| #426, #202 and #284 | Custom views, plugins, custom fields and variant types have the same order on every device |
| Lane 2: words that were merged or deleted | Meanings that FieldWorks took out of a word stay when FW Lite deletes it, a word merged into a deleted one stays, and a meaning moved into a word that hasn't arrived stays in its old place |
| Lane 2: Send/Receive | A failed hg isn't taken for no changes, a merge lost with a damaged file isn't taken for sent, and a project that an older server reset is noticed |
| Lane 2: sync | An edit whose creation is missing no longer stops a download, a failed push goes in parts, more than 32,600 deleted things are no limit, and a lost picture is downloaded again |
| Lane 2: screens | The Edit word dialog keeps text typed while its word was merged. The Sync dialog says Unknown, not -1. The note about Restore names allomorphs |
| Lane 2: try-out routes | Two routes for merging without a check are gone from the web version |

**Known limits:** a dialog that is open in front during a crash loses its text, except a comment. A half-typed word without an Enter can lose its last minute when the app is killed. A request that was sent already counts for whoever is signed in when it is handled. After opposite merges on both sides, a custom text can be there twice. Those of batch thirty-five still hold.
