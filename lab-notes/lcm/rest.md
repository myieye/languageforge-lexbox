# Behave like LibLCM: the rest (December 30)

This branch is claude/everything at 025d501a7 with #294's child claude/circumfix-parts-like-flex (#337) and claude/link-names-other-language (#338), the clashes solved and the sync checks' expectations renewed.

## When merging
- `LcmHelpers.cs`: #338 replaces `BestWrittenVernacular` of #305; recordings are still left out.
- `LcmCrdtKernel.cs`: the names on variant links use `QueryLinkName` too.
- #328 on top: `AllomorphTests.ListsBothHalvesOfACircumfix` adds the two parts itself; they exist already now.
- Known failures that are gone: issue 3224 in both lists, and the differing link names when another language is the default one.

## Headwords without the default language
Measured with `headword-probe.cs.txt` on sena-3 with 22 made-up words (goes into FwLiteProjectSync.Tests). The table is in #338. Order, homograph numbers, search and stored data already follow FLEx. Left:
- A word whose text really is `???` counts as having no headword in FLEx. FW Lite numbers two of them until the next sync.
- FLEx falls back to the first allomorph for the headword and the homograph number. Synced projects have no allomorphs.
- FLEx numbers by a "homograph writing system" of its own, which can differ from the first vernacular one. FW Lite takes the first. By reading only.

## New comparisons with FLEx (`SameEditTests`, `SameListEditTests`)
- **List items below others, renamed and deleted while used:** the same.
- **Merging words and combining two meanings** (texts, examples, domains, notes, subsenses): the same in a FieldWorks project. **In a synced project a subsense of the combined meaning ends up at the top level, at the end.** FLEx keeps it below the other meaning. Nothing is lost but its place. It looks like the order sync: FW Lite's flat list has it behind the other senses, and moving it there in FieldWorks takes it out of its parent. Not traced further. #308's description expects it to be right after the next sync; run this test there. merge-dynamic wasn't tried.
- **The same with meanings that texts use:** FLEx loses the grammatical info in the texts, FW Lite keeps it. On purpose.
- Not compared: deleting a list item that has others below it (different on purpose), chosen texts that differ from FLEx's joined ones, moving list items (FW Lite can't).
