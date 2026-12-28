# Which unreleased change types and repair steps do reactions replace? (links agent, December 28)

"Reaction" = runs on every device after a change is applied, stores nothing. "Emitted" = a change that another change produces while it is applied, also not stored.
"Good sense" = fewer permanent types, right after late commits, simple to understand.

## Links (#154, on #257)
| What | What it does | Better with a reaction? | Decision and why |
|---|---|---|---|
| `AddEntryComponentChange`, link goes to its meaning's word | New links only; old ones wait for the repair | Partly: the add itself must look, a reaction can't give a first value | Keep in the add, for ALL links, old ones too, because the reaction moves old ones as well |
| Same, loops through a meaning are kept | Only links from version 4 on | No, it is a rule of the add | Keep, with the version split. The old rule must look at links where old apps saw them, else a replay loses links (tested) |
| Sync: removals before adds | A new link could seem to close a loop | No | Keep |
| Model version "Links between entries" | Plain `Add` | - | Joins version 4, "Keep copied data in sync" |

## Variants (#168)
| What | What it does | Better with a reaction? | Decision and why |
|---|---|---|---|
| `MoveComponentWithSenseChange` | Written beside each move of a meaning, one per component | **Yes** | **Goes.** The reaction also covers moves by old apps and links the mover didn't know |
| Repair step `MoveLinksToTheirSensesEntry` before each FieldWorks sync | Finds links left behind | **Yes** | **Goes.** No link is ever left behind |
| Link to a meaning stores only the meaning, looked up on reading | Avoids a stale word | **Yes** (the maintainer: store both) | The word is stored again, a reaction keeps it right. The lookups in queries, JSON and history go |
| `AddVariantChange` | Creates a link | No | Keep, with `MainEntryId` always filled |
| `AddVariantTypeChange`, `RemoveVariantTypeChange` | A set, two people's edits merge | No, these are what a user says | Keep |
| `CreateVariantTypeChange`, `jsonPatch:` and `delete:` of `Variant` and `VariantType` | Ordinary edits | No | Keep |
| Type names on links | Links hold only the type's id | No copy, so nothing to keep right | Keep the id only |
| Headwords copied on a variant (history only) | Went stale after a rename | **Yes** | The reaction for components' headwords covers variants too |
| Seven standard types stored on first use | Ordinary changes by the first device that uses variants | No: an emitted create would need a trigger and `Skip`, and could not be renamed safely | Keep |

## Merging (#224, #255, #256): on paper only
| What | What it does | Better? | Decision and why |
|---|---|---|---|
| `Merge:Entry`, `Merge:Sense` | Deletes one, remembers where it went | It becomes the only authored part | **Keep.** While it is applied it emits everything below, then deletes. Emitted changes run before the delete cascade, so nothing that was repointed goes along |
| `Repoint:` `Sense`, `ExampleSentence`, `ComplexFormComponent`, `Variant`, `CommentThread` (5) | One stored change per moved object, written by the author | **Yes, emitted** | **All 5 go.** They also reach objects the author didn't know (dated before the merge), which today keep an almost empty word alive. `Order` is worked out: after the target's own. Comment threads need their subject in `GetReferences`, or a lookup: today every thread is read |
| `TakeMerged:Entry`, `TakeMerged:Sense` (2) | Pictures, domains, publications, types go along | **Yes, emitted** | **Both go,** and with them `MergedInCommitId`, which only told `TakeMerged` that its merge had worked |
| Merge does nothing when something still points at the merged one | Protects unknown additions | Not needed | Goes: the emitted repoints take them along |
| `UndoSenseMergeChange`, `GiveBackMergedChange` (2) | Brings a meaning back, takes its pictures and domains away from the other | Partly | **One `UndoMerge:` for words and meanings instead.** The merge notes in its snapshot what it moved; undo emits the way back for what is still there. An undo is something a user says, so one stored change stays |
| `FollowMerges` in 8 creating changes | What arrives later at a merged word goes to the remaining one | A create can't be redirected by a reaction | Keep in the creates |
| Late domain, publication or type on a merged word stays there | Known limit | **Yes:** a reaction on a merged word or meaning passes it on | New, no stored type. Cures the limit |
| `EntryMerge` (author side) and `EntryMergeUndo`, which reads history (#255) | Work out all changes | **Yes** | Shrink to: chosen values, pairs of meanings, one merge change each |
| Sync: a missing word with `MergedIntoId` is merged in FieldWorks (#256) | FieldWorks side | No | Keep |
| Sync: FieldWorks merged, write a merge instead of moves and a delete (#256) | Lite side | Simpler | Keep, but it writes `Merge:` only |
| `CustomTextMerge` (in #149) | Custom texts follow, with existing changes | Later | Leave: texts chosen or joined by a person are authored |
| Delete of the remaining word by an app older than merging | Both words gone | Possible: a reaction on the word could bring it back | Needs Harmony to tell a reaction the author's model version (small addition). Try in the merging job |

Merging would go from 11 permanent types to 3 or 4: `Merge:Entry`, `Merge:Sense`, `UndoMerge:` (one or two).

## One release, one version
Every added or changed reaction makes everybody rebuild once. So reactions for copies, links, variants, merging and homograph numbers share version 4, which stays open until its release. The branches must be one line, each on the one before, and are released together: #281, links, variants, merging. Custom fields and reversal entries have no reactions. They get the next free number at the time they are released: 4 and 5 if they go out first (then this one is 6), else 5 and 6.

## What was found while building links and variants
- The hard one was a component's word and meaning, since old apps know it. Both ways exist: #168 (stored moves plus repair) and claude/variants-dynamic (reaction). Result and numbers: notes-links.md.
- `backend/FwLite/AGENTS.md` says to emit from `ApplyChange` only for retired types. Merging is a fair second case, because one authored act has many results. Extend that rule when merging is built.
- A merge that emits must repoint links before their word is deleted, and must not leave two equal links alive: the types and comment of the second go to the first. Then unique values can swap places, so Harmony fork PR 8 is needed again.
