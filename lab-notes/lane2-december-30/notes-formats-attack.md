# Attack on the stored-formats recommendation (working notes)

Worktree /home/user/wt/attack, branch claude/lab-stored-formats-attack (from claude/lab-stored-formats d601755f5).

## My own list, written BEFORE reading lab-notes/stored-formats and notes-formats.md
(from the task paragraph, the comparison, the overview and the fork's production code only)

Custom fields
1. Id = hash(class/type/name). Delete + remake with same name and type gives the SAME id: a create change on a deleted
   definition "brings it back without values", but values live on the owning objects, not on the definition. Are they really gone
   on every device, also on one that set a value offline while the field was deleted? (SetCustomFieldText is a no-op while deleted,
   but what clears values written before the delete?)
2. Same name, other list (ListRoot) or other destination class: same id, different meaning. Reference values would point into the wrong list.
3. WsSelector is an Edit (last writer wins) with Label/Help/ValuesAreSynced in ONE change: two devices editing different properties
   overwrite each other; an old app that doesn't know a new property (list id) writes an Edit that resets nothing or everything?
4. Definition properties FieldWorks has that the entity lacks: destination class (DstCls), list root, and for owning fields the
   kind of owned object (StText). Flid is local and must not be stored.
5. New value kind = new nullable map on CustomFieldValues: an old app deserializes a snapshot without the map, then WRITES a snapshot
   after applying its own edit: the new map is gone from the old app's snapshot. Harmony snapshots are a cache of replay, so after an
   upgrade the snapshots must be rebuilt (model version invalidation). Does that happen for changes authored by the OLD app at the
   old version, interleaved after new-kind changes? And on downgrade?
6. Copy()/Diff()/GetReferences()/merge/undo code enumerates Texts only: every one of them must be extended per kind, or values are
   silently dropped by merge, undo, restore-after-delete (CustomFieldsBeforeDelete), entity copy.
7. SetCustomFieldTextChange<T> is per class (Entry, Sense, ExampleSentence): allomorphs, notebook records, pronunciations need new
   IHasCustomFields classes AND CustomFieldClass.Of throws NotSupportedException for anything else, inside ApplyChange? (No: Of<T> on T.)
8. ValuesAreSynced is one flag per definition, set by whoever synced: two FwHeadless-less devices?
9. Reference values to list items: delete of the item must clear them (GetReferences only lists field ids today).
10. Whole-project evidence: was a real project with custom fields of non-text types round-tripped? Sena 3 has few custom fields.

Links (variants, complex forms)
11. One CRDT link per (from, to). A FieldWorks LexEntryRef groups several components with ONE type list, ONE comment, HideMinorEntry,
    PrimaryLexemes (show under), order. Filling RefId later on stored links: two devices offline must derive the SAME RefId for the
    same group or FieldWorks gets two refs / one ref split. A random Guid per device can't converge; a derived id needs a rule that
    is stable when links are added and removed.
12. Variant.Types/Comment/HideMinorEntry live on each link: for a ref with two components they are stored twice and can diverge.
13. Order across variants is a set "on purpose"; a later Order needs a default that all devices compute identically for old links.
14. Released apps already store ComplexFormComponent: old apps will never write RefId, so the "later" step must be total over links
    without one, for ever. That is a conversion at read time in all but name.
15. Circles: two devices add opposite links offline: one is deleted with a flag. Fine, but with groups, which of a group's flags survive?

Reversal entries
16. The index is only a WritingSystemId. FieldWorks allows one index per ws, but an index has a guid, a name, and its own
    parts-of-speech list. PartOfSpeechId points into a list that CRDT doesn't hold: dangling ids, no label for the screen,
    and no way to create a POS in FW Lite.
17. Adding an index entity later: keyed by ws, created on two devices at once: needs a deterministic id (hash of ws) or there are two.
    WritingSystemId is a string that can be renamed/normalised (case, "en" vs "en-US")?
18. Subentry parent in another index; entry moved between indexes: WritingSystem is immutable?
19. SenseIds list in one entity: concurrent add/remove fine; order with AfterSenseId ok.

Across
20. Model version numbers: both sides use 3+. Whatever is chosen, numbers must be reserved now.
21. Evidence about the other format came from a reconstruction, not its code: every conclusion that rests on it must be marked provisional.
22. Tests written by the judge: do they fail when their subject is broken?

## State (done)
- Commit bc412085a on claude/lab-stored-formats-attack, pushed. Full write-up: lab-notes/stored-formats/03-attack.md.
- Attribution used: Claude Fable 5.2 (session instruction), not the Opus line in brief.md, as the judge did.
- Lab-only prototype in product code on this branch (never release): ComplexFormComponent.RefId/.ShowUnder (internal, JSON only),
  LcmCrdt/Changes/Entries/LabSetEntryReferenceChange.cs, model version 7 in LcmCrdtKernel. Because of it, 3 tests that list every change type fail here:
  UseChangesTests.ChangesIncludeAllExpectedChangeTypes, ChangeSerializationTests.RegressionDataUpToDate, .CanDeserializeLatestRegressionData.
- Mutation worktree /home/user/wt/attack-mut removed. No processes left running.

## Results
- New tests green: AttackOnLaterStepsTests (14), 2 in FwData CustomFieldTests, 2 in EntryRefShapeTests.
- Existing, run here: Sena3SyncTests.SecondSena3SyncDoesNothing + FirstSyncOfCustomFields (2 passed, 47 s);
  merge/undo selection in LcmCrdt.Tests (130 passed).
- Planted bugs (judge's 27 new LcmCrdt tests / 102 older): M1 text on non-text field: noticed/noticed. M2 id name not NFC-normalised:
  not noticed/not noticed. M3 new variant loses "hide": not/noticed. M4 new definition loses ws choice: not/noticed (7).
- Verdict per topic: all three recommendations stand. NOW: definition gets destination class + list, and the list must be changeable on a kept id
  (edit change or id); pin NFC + type spelling of the id with tests; write the link rule (no reference = the worked-out one, devices never store a
  worked-out reference, only FieldWorks' own id) into the ADR; drop the IndexId hedge. LATER: other value kinds, reference record beside links
  (yes/no flags are not enough: show-under has its own order, listed-in need not be a component, ref order on the entry), index record
  (normalised ws code, FieldWorks ids as data), index parts of speech as a new record type.

## Not done
- No custom-field kind other than text with a real apply rule; no index record as a real entity; no write-back of a filled reference to FieldWorks.
- Custom-field upgrade/downgrade was tested on a link member (same mechanism), not on a custom-field map.
- FwLiteProjectSync merge tests with custom fields/variants (MergeCustomFieldTests, MergeSyncTests) not run.
- No bug planted in the bridge or the reversal import (judge's EntryRefShapeTests / ReversalIndexShapeTests untested for sensitivity).
- No PR opened, no ADR written, tracker not edited.
