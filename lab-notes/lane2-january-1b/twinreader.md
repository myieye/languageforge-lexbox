# Independent reading of the twin fixes

Branch claude/lab-twin-fixes. Read: 4f4160096..5b77bd6b2, the product code. No change type, stored member or model version was added.

## Faults found and fixed

| Fault | From | Fix |
|---|---|---|
| A custom text of only a space stopped every edit of that text, and every deletion of its word, meaning or example. What the app saves no longer has it, so the check for somebody else's change saw one each time. | 3ad367cf8 | 59da8b136 |
| Merging two lists of components lost whether FieldWorks shows the complex form as a subentry of the component, or refers to it there | 1e6224e89 | b6aaef08a |
| Two tests failed in the CI (53181625449) because nobody had run them: `ComplexFormTypeHistoriesTests` and `CustomFieldSyncTests.UnusualTexts_ArriveOnce` | 3073a6ad4, 3ad367cf8 | The tests now say what is meant, see below |
| `TwinIntent` wanted "Unspecified Variant" when the type of a variant is deleted from the list. Both sides leave it without a type, as with complex forms. | twins | Test only, with a plan |

## Changed expectations, to be looked at once by somebody else

- One save that takes away all components and all types leaves no type. Before, "Unspecified" stayed, and the word was still a complex form.
- The price: if somebody else adds a component at the same time, offline, the word has components without a type, like an old complex form. The test already accepted that for a word that had no component at first.
- A custom text of only a space arrives from FieldWorks, but one typed in the app counts as none.

## Checked and right

- Each fix undone: its tests fail. Removing links first and the new check for roots were undone one at a time, and both are needed. `ARootSavedAsItWas_IsRefused...` also passes without the fix: it guards the new check. Not undone: the test through a sync of a type that is there twice.
- A save that fails after the link went keeps the link, on both sides (new test).
- A stored space in a field that the user didn't touch stays, and nothing is written. A patch that takes away what isn't there does nothing.
- Older apps: only "remove" patches and known changes are stored.
- A restored version: the same rules in the preview and in what is written.
- Speed, 30,000 words with 60,000 links, in ms, old and new, median of 6: 1,000 words with links 288 and 183, a page from the middle 139 and 190, a search by relevance 254 and 177. The runs differ as much among themselves, so no difference is to be seen. The sorting only changed for FieldWorks projects, in memory, and wasn't measured.

## The six known failures and the rule in TwinFacts

All accepted, as small or meant. Nothing typed is lost in any. Three conditions were too wide and are narrower: "Type without components merged" (the remaining word must have types and no components), "Component after a merge of two complex forms" (both sides must show the same components) and "Homograph merged into a word without text".

**"Homograph merged into a word without text":** reproduced with two homographs "ab", the first merged into a word without text. The remaining one is the last in FieldWorks too, except when the merged word has an allomorph that is a bound stem: then it is the first. An allomorph that is a stem changes nothing. Bound stems have another order of morph types, so they are another group of homographs. Probably the word counts as its allomorph for a moment, while `MergeObject` gives it the form. That last step is a guess: LibLCM's code wasn't read. The numbers are valid, and the sync takes over FieldWorks'.
