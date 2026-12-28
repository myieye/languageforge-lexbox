# Behave like LibLCM: triage

Checked against claude/everything at 3f596ea2, December 28, 2026. FLEx's behaviour is from the source of liblcm and FieldWorks (default branches, shallow clone of that day), not from running FLEx.
Paths: `FwApi` = FwDataMiniLcmBridge/Api/FwDataMiniLcmApi.cs, `Lex` = liblcm OverridesLing_Lex.cs, `Fact` = liblcm FactoryAdditions.cs, `KF` = SyncChecks/Footprint/FootprintKnownFailures.cs, `FKF` = SyncChecks/FlexJudge/FlexJudgeKnownFailures.cs.
"Probe" = a throwaway test run on the combined branch, in lcm-probe.cs.txt. 3246 was read through a summarising tool, so its boxes are in my words; its 18 boxes are B1 to B18.

Evidence levels: **ran** (a test or probe ran today), **listed** (an existing known failure or skipped test, not run by me), **code** (reading only).
Size: S = up to half a day with review, M = a day, L = more.

## Points 1 and 2 of the tracker

| Item | FLEx | FW Lite, FieldWorks project | FW Lite, synced | Verdict | Evidence | Size | Danger to existing data |
|---|---|---|---|---|---|---|---|
| Meaning without a part of speech gets no grammatical info | Insert Entry, Add Sense and "Not sure" give an empty stem or unclassified affix MSA through `SandboxMSA`. "Insert Sense" on the edit screen copies the neighbour's, part of speech included | none | none, after the sync | **Fixed by #287** | ran: SameEditTests.EntriesWithoutPartOfSpeech_Created has no difference left; replay pair 46de7b5cf060 ends as FLEx users left it | done | Only new senses. Sena-3's file is the same after a sync |
| Same grammatical info twice in an entry | `SandboxMSA` reuses an equal one | merged when a part of speech changes; reused for new senses | the same | **Fixed by #111** (edits), #243 (moves), #287 (new empty ones) | ran: SenseGrammaticalInfoTests, SenseCreatedAfterSubsenses. Old duplicates stay | none | none |
| New infix gets no position | `HandleInfix`: `/#[C]_`, created if the project has none (MoForm.CreateAllomorph) | none | none | **To do** | listed: FKF, Affixes_Created | S to M | Only on creation. A new environment object once per project; two people can each create one |
| Circumfix gets no left and right parts (upstream 3224) (B1) | `CreateCircumfix` (Fact 605): form marked abstract, split at space or period into a prefix and a suffix allomorph | only the whole form | same | **To do**, last (a decision: low priority) | listed: FKF and KF | M | Only on creation. The text can still change after the word was created; decide what then |
| Component can become the primary one where FLEx would choose another | EntrySequenceReferenceLauncher: first added becomes primary if there is none, and each added one goes into "Show complex form under" (not for derivatives) | **Two faults:** a component inserted anywhere but last skips both. So it isn't shown under that component, and the complex form can end without a primary one | same, sync uses the same code | **#289.** Not in 3246 | ran: probe. `[a,b]` to `[c,a,d,b]` gives shown = a,b; primary removed, then c put first gives no primary | S | New edits only. Old gaps stay; say so in the PR |
| First component of a word (B5) | EntryConversion: "Unspecified Complex Form", root becomes stem | `AddComponent`: first type **in the list**, root becomes stem. If the type was added first, the root stays | nothing until the sync, then it comes back changed | **To do.** #88's wrapper does it for people's edits, not in the sync | listed: KF FirstComponent_AddedInFwLite. ran: probe, a root with a type first stays a root | M | Old complex forms without a type must not change in the sync. #88 is 392 commits behind; take the wrapper and its tests, not the branch |
| Morph type "Unknown" (B3) | none is stored (rapid entry) | stores Stem | keeps Unknown, comes back as Stem | **To do** | code: LcmHelpers.SetLexemeForm, `?? Stem`. FW Lite's own screens can't make one (code) | S | Homograph numbers: liblcm counts a word without a type with every group, so tell lane 1. SortingTests.SecondaryOrder needs what #88 did |
| Homograph numbers (B12) | renumbers on every change | right, liblcm does it | late by up to two syncs | **Lane 1** (dynamic changes) | listed: KF | - | see the tracker |

## The rest of 3246

| Box | FLEx | FW Lite, FieldWorks project | FW Lite, synced | Verdict | Evidence | Size | Danger |
|---|---|---|---|---|---|---|---|
| B2 Morph type edits dropped | changes it, asks first if data is lost | within stems or within affixes: applied. Otherwise kept, with a warning in the log | refused for people; from an old app, reset by the sync | **Fixed by #193.** Stem to affix, circumfix, root with components: **different on purpose** | ran: EntryMorphTypeSyncTests, MorphTypeTests | - | - |
| B4 Mixed morph types | shows each allomorph's own | shows the primary one | same | **Different on purpose for now:** nothing is lost. Belongs to allomorphs (#234, #241) | code: FwApi 971, a TODO | L | - |
| B6 Component sense of another entry | impossible | refused | refused; an old link takes the sense's real entry | **Fixed by #154** | code: ThrowIfComponentSenseNotInEntry, AddEntryComponentChange | - | old links keep the old rules |
| B7 Several complex form references | shows each | one list; a component added last goes to the neighbour's reference, FLEx's `AddComponent` takes the first | same | **To do, low.** Reordering is right since #165 | listed: KF ComponentAddedBesideTwoComplexFormReferences | S, but see note 1 | rare data |
| B8 Component keeps an old entry after its sense moved | follows the sense | follows | follows | **Fixed by #154** | code: MoveComponentWithSenseChange | - | - |
| B9 Part of speech changes on every sense that shares it | only that sense | only that sense | same | **Fixed by #111 and #117** | ran: SenseGrammaticalInfoTests | - | - |
| B10 Affix to stem merges grammatical info | warns | can't happen | can't happen | **Different on purpose**, blocked by #193 | code: SetMorphType | - | - |
| B11 Kind of grammatical info, "to" part of speech | dialog | not visible, kept | same | **To do, a feature.** Needs a model decision, not part of this work | code: GetPartOfSpeech takes only "from" | L | new stored field |
| B13 Headword fallback | best vernacular | falls back, or one language | default vernacular; `Entry.Headword()` takes the alphabetically first | **To do, but check others first:** three upstream issues, and it changes search and sorting | code: Entry.cs 64, EntryQueryHelpers | M | display only, but link headwords are stored in snapshots |
| B14 Writing system in both lists | one object | one | two, the other follows a sync later | **#297:** the sync copies what FLEx has after it wrote. No screen can edit one today, so it matters little | ran: 15 cases, three syncs each | done | none, it is what the next sync did |
| B15 Hidden or deleted writing systems | stay hidden | stay | come back at the next sync | **To do**, upstream PR 3204 has it; #200 only stops the crash | listed: KF, several #3204 rows | wait | text in a deleted one |
| B16 Order of option lists | sorted | fixed order | fixed order | **Fixed by #235** | code: branch is merged | - | - |
| B17 Part of speech abbreviation | asks for it | a new one gets its name as abbreviation (#157's code) | no such property | **To do** (upstream 3091) | code: FwApi 407, PartOfSpeech.cs TODO | M | new property: old snapshots, no wave |
| B18 Create with an id that exists | - | - | - | **#296,** which replaces #96. Merging it needs a change in `MergeSync.cs` that git doesn't show | code: `merge-base` says no | S | #144 and #96 clash in EntryView.svelte, see the tracker |

**Open questions in 3246:** 1, 4: blocked (#193). 2: blocked while there are components (#193). 3, changing to Phrase adds an empty complex form reference in FLEx: **not decided anywhere**; I would leave it out, because an empty reference says nothing and FLEx removes such references again (LexEntryChangeHandler.Fixup, unless they have a type). 5: lane 1. 6: #287.

## Different on purpose, complete list so far

| What | Why |
|---|---|
| A delete wins over an edit on the other side | A decision |
| Deleting a meaning or part of speech keeps what is below it | A decision; the likely reason : a sync can't ask first, and FW Lite doesn't show the tree |
| Pasted line breaks stay | A decision |
| Stem to affix, to or from circumfix, to Unknown, root with components | FLEx asks before it loses data |
| A new meaning in FW Lite doesn't take over the part of speech of the one above it | FW Lite shows an empty field, so it must store an empty one (#287) |
| An emptied feature structure is removed when the part of speech changes | #111; nothing is lost (FKF) |
| A reused empty stem or affix MSA isn't given to a word beside a derivation step (LIFT import) | liblcm throws there; the sense stays without, as before (#287) |

## Found on the way
1. **B7, a sketch:** the last branch of InsertComplexFormComponent picks the reference that holds the neighbour. "Last" from a person means the end of the list we show, which can be in the second reference. Following FLEx here would put the new one in the middle of our list, so our order wouldn't hold. I'd call this different on purpose.
2. **A new sense with a part of speech in an entry that has a derivation step MSA (from a LIFT import) makes liblcm throw** (`MoDerivStepMsa.EqualsMsa` isn't implemented). A sync with such a sense then fails each time. In develop too, from code only. S.
