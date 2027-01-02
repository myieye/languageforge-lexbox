# The rare differences of the long run

Branch claude/lab-twins-3. Seeds 100000-105999, run with the code before this branch. One commit touches product code: eac94216b.

## Fixed in the product

**Invisible characters around a word** (non-breaking space, tab, zero-width space, direction mark) in FwLite projects. The word was shown without them, but lists, pages, the index of a word, the gloss table and the order by relevance used them, because `trim` in SQLite only takes spaces. FieldWorks projects leave them out. This was the cause of eight findings that looked different, also of the filter `!=` with `PublishIn=null`: the filter was right, only the page of one word was another. Nothing stored changes, and no speed was measured.

## Faults of the check

| Finding | What is right |
|---|---|
| merge e / move s / move x: e components (changed) | No link was lost. A link that both words had stays where it was, and a link that was hidden (a word and its own sense) comes back in its old place. Both sides do that, and the check wanted it at the end. |
| move s: e variantof (missing) | The sense was deleted while the link was hidden, so the link is rightly gone |
| find nbsp, everywhere: what is found | Found through an allomorph. The check looked for it with the space. |
| find, by relevance, backwards | The app never asks for that. FwLite ignores "backwards" from three letters on. Random plans don't do it any more. |

## Known failures, proposed: somebody else has to judge them

- **Link without a type undone:** meant, "unspecified" comes as in FLEx. Also after `put t`.
- **Homograph through an allomorph, Homograph of a circumfix, Word with an allomorph from a merge, merged:** LibLCM compares the morph types of the allomorphs too (`LexEntryRepository.CollectHomographs`), which FwLite doesn't know.
- **Undo of a merge after another default writing system:** the word gets no number, because it has no text in the new one. Putting the old number back would change a reaction, so it needs a model version.
- **Reversal entry of a combined sense:** meant, `lab-notes/formats/README.md` says so. Gone from the FwLite side until the next sync.
- **Variant link that a merge dropped comes back:** as the one for components. FwLite shows a link again that FieldWorks dropped, when the sense moves to another word.
- **Examples of three combined senses:** only the order, see open.

## New kinds of steps

`merge e4 into e5, combine s4 s5`, and `hide`, `show`, `mark`, `unmark`, `comment` for a variant (README of SyncChecks). In the generator: `combine` and `variant change`. `TwinFacts` also compares types, hidden and comment of variants with liblcm. They make other plans out of all earlier seeds.

Only 550 plans ran with these kinds (200000-200199, 201000-201199, 210000-210149), the first 400 before the last corrections. Nothing was lost in any.

## Open

1. 1,000 or more plans with `combine` and `variant change`.
2. Examples of three combined senses: with s4 and then s6 into s5, FieldWorks has x5 x4 x6, FwLite x5 x6 x4. Look at `MergeChange.CombineSenses` (`_comingFirst`) and the order in which emitted changes are applied.
3. Not added as plans yet, from seeds 104500-105999: `set lexeme ... as patch` of a word with an allomorph (homograph numbers, LibLCM), and the order of types after two merges (as "Type without components merged").
4. Shortening can stop with "Sequence contains no matching element" when a step joined with `&` is about an example that the shorter plan has in another sense. Then the run prints no short plan. Make `CanDo` look at the sense too.
