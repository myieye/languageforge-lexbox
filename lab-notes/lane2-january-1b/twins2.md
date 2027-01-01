# Twins: its exceptions judged, and made wider

Branch claude/lab-twins, after `twins.md`. Product code is as it was. How to run it is in the README of SyncChecks.

## The exceptions judged

| Exception | Verdict | Now |
|---|---|---|
| Any repeated step that stores something | Too wide. "Semantic domain added twice" excused every kind of step. | One known failure for each kind: adding and taking off a domain, a publication or a complex form type, and the part of speech. All store a change that changes nothing, in FwLite. |
| Known failures by property, such as any difference in a note, morph type or homograph number | Too wide | Each has a condition for its cause |
| Both refuse for the same kind of reason | It hid two holes, see below | Only for what is invalid or not found, nothing may have changed, and a long run prints the reasons |
| Link to a word without text | Right | Only if that word has no text, and only null in FwLite and "(Unknown)" in FieldWorks |
| Order of semantic domains | Right: `SemanticDomainsRC` has no order | FwLite has to keep its own order |
| `find` with allomorphs | Right, but it gave up as soon as there was one | FieldWorks has to find exactly the words with a matching allomorph more |
| Failures that are gone in a project that was just opened | Too wide | Only for homograph numbers. Anything else fails with "only after other plans". None has. |
| Texts left out | Too wide | A non-breaking space and a direction mark are only left out of headwords |

The 54 failures were not kept, so the same mix was run again. All of that kind were one of the six steps above, or faults of the test.

**Two holes that "both refuse" hid:** each merge of a word with meanings was refused, because the test sent them with the id of the old word. And "alone" on a text of a word threw in the test itself. So the earlier 46,000 steps never merged meanings. A patch of a part of speech did nothing either.

## Compared with more than the other side

`TwinIntent` says what a step has to make of each side, and that nothing else changes. `TwinFacts` reads the objects of liblcm without the bridge.

## Proof with bugs put back

All three were in one build. Random plans found each:

- `2304.patch`: 28 of 150 plans with `add e,link,again`. It wasn't found by 200 plans of all kinds. It needs a link that is sent with its place, as the sync does, and that is new here.
- A planted bug, BoundRoot stays one with a component: 3 of 200 plans. The wrapper is shared, so both sides were wrong in the same way.
- A planted bug, a literal meaning isn't saved: 20 of 200 plans. Shared too.

They aren't patches in `Exam` yet.

## Findings

About 70,000 steps with the new kinds; the last run was 1,200 plans with 28,653 steps (seeds 50000-51199). Each has a plan with its shortened steps in `TwinPlans`, and its reason in `TwinKnownFailures`. Most harmful first. All verdicts are proposed.

1. **FieldWorks gets a complex form type or a component twice** (adding the type again, or merging two complex forms with the same component). The bridge shows it once, so only reading liblcm shows it. Ours.
2. **Restoring a word as it was:** a former root with a component is refused. A complex form keeps "unspecified" after its link is gone. Its homograph loses its number, so there is a 2 without a 1. Ours. The same save is behind restoring an earlier version, which wasn't tried in the app.
3. **A text of only a space** is accepted and gone when FieldWorks opens the project again. Ours: it should be refused or trimmed.
4. Custom texts of two merged words: a space between them in FieldWorks, a semicolon in FwLite. Ours, small.
5. A caption with an empty text is stored in FwLite. Ours, small.
6. Homograph numbers: after a merge, of words without any text, after another default writing system. Who is right isn't decided.
7. A writing system in both lists has one abbreviation in FieldWorks and two in FwLite. Probably meant.
8. A link sent again with its place stores an order that is the same. Ours, harmless.
9. The order by relevance with a line break or a rare letter. Not looked into.

## Proposed exceptions of mine, for somebody else to judge

- Translations of an example have no order in liblcm (`TranslationsOC`). FwLite has to keep its own.
- A word keeps the link to a sense that was moved into it. Both sides hide it until the sense moves on. The bridge isn't blamed for that.
- Undo of a morph type that was "Unknown" may be refused.
- FwLite gets a new writing system and a reversal entry as FieldWorks made them.
- Gridify's own operators (`=*`, `^`, `$`, `<`) are not in random filters. The app doesn't send them, and `TextFilter` says that SQLite runs them differently.
- A patch isn't repeated by `again`, because it says what to write.

## Open

- About 9 in 1,200 random plans still found something new before the last entries were added, so the 25 in each run of the CI can fail now and then. That is a new plan to add, not noise.
- Pictures only without a file. Merges only without combined senses. Variants can't be changed, only made and taken away. Comments and reviews exist only in FwLite.
- Not every kind was run alone for thousands of seeds.
