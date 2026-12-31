**Added in the thirty-fifth batch** (small screens and keyboards, photos that wait for their word, late work on merged words after a first upload, two memory leaks of the page, and a newer Svelte). **No migration, no model version and no change type:** the next batch still takes model version 11. **Harmony:** nothing new.

| Pair | Change |
| --- | --- |
| #349 and #375 | A photo without a word, taken for a line of the list, waits on the device for its word, also after a restart. What is said or typed at that line later becomes one word with it |
| #349, #375 and two people on one device | **Fault found here:** somebody else who signed in while the page was open said a word, and it was put on the photo of the person before |
| #349, #375 and the bin | **Fault found here:** a photo that was thrown away without a connection came back with its line, and then stayed when the connection was back |
| #355 and #374 | **Fault found here:** a typed word that still waits for the dictionary's answer could be taken over by two windows. Thrown away in one, it was added by the other |
| #343 | A letter reached with the arrow keys stays chosen on a slow page. **Fault found here in that fix:** after a click into the text, Enter still typed the letter |
| #407 and sync nearby | After a first upload the app also takes along what a sync nearby couldn't, and what a merge left out stays out |
| #421 and everything | Svelte 5.63.0 lets go of what an `{#await}` block has shown, and in a release the console no longer keeps every answer of the backend. A filter hides four of Svelte's new warnings, about old syntax, and no others |
| #190 and #399 | A task doesn't count a word whose text was given up, and its review leaves it out. The review says which meaning or example each row is about |
| #190, #144 and examples | An example with only blanks counts as none, in both kinds of projects, in the demo and in the tasks |
| #399 and #407 | A text that can't be saved is named within a second, also when nobody answers whether its word was merged |
| #268 and #380 | After "Undo merge" in the history of a word, the history shows it at once |
| #412 and #298 | Down goes from the search box to the results in the word picker, and in the picker for merging, which has a test now |
| #350 and #382 | The phone keyboard leaves no field cut off any more: up to 9 pixels stayed below the edge |
| #422 | Texts are compared by words where only a letter or two stayed by chance |
| #354 and #144 | A deleted word doesn't offer to begin a conversation |

**Known limits:** Two texts typed one after the other for the same word in a task, the first refused and the second saved: the count can be one too low. With a second photo for the same line, the first one isn't on the card at once after the second was thrown away. Those of batch thirty-four still hold.
