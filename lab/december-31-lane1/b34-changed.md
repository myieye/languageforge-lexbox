**Added in the thirty-fourth batch** (what the replays of a public sample project's whole history found, fonts and sorting rules, the user guide matched to the app, empty examples, and merges that left a meaning twice). **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #420 and FwHeadless | **Fault found here:** once FwHeadless had saved a writing system, a font chosen in FieldWorks afterwards never reached FW Lite. liblcm keeps fonts as the settings of the user that saves, and those win over the project's file. The server deletes its own settings file before it opens a project |
| #200 and FieldWorks | **Fault found here:** somebody changes the sorting rules and deletes the writing system before the next sync. It came back with the older rules of FW Lite. Now it gets those of the deleted file, unless the machine knows a newer version |
| #132 and #200, #420 | Many findings of the replays are no longer "known": homograph numbers, fonts, sorting rules and references that link nothing now have to come out right. **One check had become looser and is closed again:** what is in a reference that links nothing has to stay too. After a corrected homograph number both sides are now compared directly; until then only the second sync showed a difference |
| #288 and the replays | The replays ran again on the merges that no longer leave a component or a reversal link twice |
| #419 and #185 | #419 was taken over alone first and is merged now, in one version. A text that was cleared elsewhere is named after its word was left too |
| #419 and the messages of #412 | Closing that message gives the focus back to where it was |
| #144 and #397, #190, plugins | An example without a sentence or a recording no longer counts as an example: in the filter, on the dashboard, in the tasks and in the example plugins |
| #399 and #298 | A text typed in a task, for a word that was merged meanwhile: the message names the other word and no longer says "deleted". It is the only one: #407 speaks only of texts that were saved |
| #355 | **Fault found here:** when the page for adding words was slow to appear, the box for the word took the focus from the meaning, and the typed meaning went into the word. Rare; seen in WebKit under load |
| #355 and #162, #346 and #332 | Only tests: "Word A-Z" and "Search" are new labels, and two tests looked for the old ones |
| #352, #298 and #144 | Only a test: it pressed "Delete" within a frame of the dialog opening, before the dialog took the focus |
| #132 and #420 | A complex form reference that sync only emptied is a finding, not a kind of edit that the replays have to cover. A new check: another font from FW Lite is the only default in the file of that writing system, and nothing else changes |

**Known limits:** Rules that were changed and deleted on another computer than the one that syncs can't be found, so the ones that FW Lite had come back. Those of batch thirty-three still hold.
