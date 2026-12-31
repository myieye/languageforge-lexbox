# Formats judge: working notes

## Step 1 (written before reading any tests, the lab notes or the earlier verdict)

Read so far: the brief, ADRs 0003-0005 (pull request 314), the two READMEs of the trial and six commit messages.

### Weights

I keep the order given, with one rule on how to apply it: a criterion counts only for what a format _forecloses_.
Something that can be added later, beside what is stored, at no cost to stored data, weighs little; something that
needs stored changes to be reinterpreted or converted weighs a lot. So "finished" and "more complete today" score
nothing by themselves.

1. No loss, no surprise (FieldWorks -> CRDT -> FieldWorks; what concurrent edits become). 30
2. Lasts (old apps beside new, later types, unknown values). 25
3. Room to grow (liblcm on CRDT without a second conversion; all custom field types). 20
4. Behaves like LibLCM. 10
5. Simple to build on. 10
6. Size and speed. 5
   Tie-break: released complex form links exist in every answer; a design that stores the same fact twice must say who wins.

### Best case for our fork (as its authors would put it)

One change sets one text in one writing system, so two people's edits both survive. Ids are computed, the same on
every device. Each kind of value gets its own nullable member, its own change and a model version, so an older app
skips what it doesn't know and replays it after upgrade, and snapshots always equal a replay. Nothing is stored that FW
Lite can't keep true itself: no second copy of a fact that drifts. Variants are links like released complex forms, one
shape, cycles refused at apply on every device. Rules are written now for how references/indexes are added later
beside what is stored.

### Best case for the trial, format A ("MiniLcm extended", FieldWorksData)

Existing entities and changes stay untouched; everything FLEx has beyond MiniLcm rides in one side entity per object,
JSON of only the extra properties, edits per property. Whole projects round trip (a test rebuilds a project and
compares). Type is a string so older devices sync later types. Cheap to add data: no change type per field.
Off by default because released apps can't sync an unknown change type. Honest limits: duplicates drift until next
FLEx sync; write-back to an existing FLEx project isn't built.

### Best case for the trial, format B ("liblcm on Harmony", LcmStore)

The end goal is liblcm working on the CRDT database. Model each FLEx class as a typed entity with a property per field
(Details on FW Lite's own entities; ILcmEntity for the rest), edits down to one writing system or one list item, a
value stored once (Details null where FW Lite has it), and a save that reads back and fails if anything differs from
liblcm. Entry references, reversal entries and indexes are real objects with FieldWorks' ids, order and owner, so
nothing has to be worked out or guessed. Repairs after merges are deterministic on open. If this is where we are
going, storing links/reversals/custom fields in another shape first means converting or double-storing later.

## Step 2a: my own reading of the trial (2fb43b2) and of ours (61408af0), before the lab notes

Trial, format A (FieldWorksData):

- One side entity per FLEx object, Data = dict property name -> JSON. Edit = set/removed property names
  (EditFieldWorksDataChange.cs). Granularity is the Fw class property: `CustomFields` (all fields of an object),
  `EntryRefs` (all references of an entry), FwReversalEntry.SenseIds are each ONE property, later edit wins whole.
  Edit always carries OwnerId and Index (not optional): a property edit concurrent with a move resets the move.
- Only writer is the copy from FLEx after sync (one-way, README "CopyFrom goes one way"). Not editable in FW Lite.
- Type is a string (lasts). Off by default.
  Trial, format B (Lcm entities):
- EditFieldsChange<T>: Fields by property name as JsonElement; unknown property skipped on apply (FieldEdits.cs Apply);
  texts merge per writing system, List<Guid>/List<LcmReference> merge per item (Set/Removed), Guid[] and scalars whole.
- Custom field values: Details.CustomFields, key string "Name_Guid_Type"; Guid = hash(entityType enum/name), type NOT in
  the id; CustomFieldType and CustomFieldEntityType are closed enums; CustomFieldId.Parse throws on an unknown type name
  (CustomFields.cs:84-96, FieldEdits.cs ApplyCustomFields) -> an older app throws while applying; Harmony skips only if
  the change came with a newer model version. MultiLineText has no value type (definition only).
- Definitions: LcmProjectInfo.CustomFields keyed "Class/Name" (LcmCustomField: Type string, DestinationClass int,
  ListRoot), one singleton entity, per-key last wins. Same 8 facts as our definition record.
- EntryReference: LcmEntity, whole LexEntryRef (Components, PrimaryComponents, ShowComplexFormsIn, types, HideMinorEntry,
  Summary). GetReferences = [] and no cycle check on apply; EntityStore repairs only sense parents and grammatical info.
  Released ComplexFormComponent links stay and are written by MiniLcmBridge with the normal sync helpers => complex form
  components are stored twice in B (links + EntryReference.Components); liblcm reconciles on open. Variants exist only
  in EntryReference (trial base has no Variant in MiniLcm).
  A ref that liblcm makes for a link from FW Lite gets id = entry id (FwDataMiniLcmApi.cs:1664,1745), only when the entry
  has none.
- ReversalEntry/ReversalIndex: LcmEntity with FLEx id, OwnerId (index or parent entry), OwnerOrder; index has ws, name,
  description. Entity type NAME `ReversalEntry` is the same as ours: only one can be released under that name.
- Model versions 3,4,5 list the new change types; UnknownChangeHandling.Fallback.
  Ours:
- CustomFieldValues.Texts[fieldId][ws], SetCustomFieldText:<Entity> per (field, ws); definition entity, id =
  hash(class/type/NFC name), Type/Class/DestinationClass open strings.
- ReversalEntry: ws identifies the index, ParentId, Order, Form, PartOfSpeechId, SenseIds with add/remove per sense.
- Variant: link entity per pair with Types, HideMinorEntry, Comment on the link; loop refused at apply.
  First impression (to be attacked): B is not an alternative to our editable formats, it is a layer beside MiniLcm's
  entities ("[InFwLite] ... only FW Lite's is stored"). The real question per topic is what of ours would stop B's layer
  from being added later without converting.

## Step 2b: after the lab notes (00-03). What the real code says about their assumptions

- A1 (general change carries a field whole): TRUE for format A (FwEntry.CustomFields is one Data property;
  EditFieldWorksDataChange.cs:47), FALSE for format B (FieldEdits.cs:65-66,179: per field and per writing system).
- A2 (closed list of value types, no fallback): TRUE (CustomFields.cs:88,180). In A nothing fails in sync (Data is
  JsonElement), only the reader; in B the apply throws (FieldEdits.cs:190) and Harmony skips it only when it came with a
  newer model version.
- A3 (reference whole, circle not refused at apply): TRUE, and no repair of reference circles exists at all
  (EntityStore.cs:50-52 repairs sense parents and grammatical info only; LcmEntity.cs:44 has no references).
- A5 TRUE (LcmDetails.cs:341). A6 TRUE but typed entities now, not generic records (LcmEntity.cs). A7 TRUE.
- ADR "think again" triggers: 0003's fires (B edits per writing system; B carries number/date/list values).
  0005's fires half (item-level merge of one reference: yes; circles at apply: no).
- New facts the earlier judges could not know:
  1. B is a layer by its own design: [InFwLite] (LcmDetails.cs:19; LcmStore/README.md:30), FwLiteEntityKind for Entry,
     Sense, ExampleSentence. Anything FW Lite has an entity for keeps FW Lite's shape and gets a `Details` beside.
  2. B stores complex form membership twice (EntityKind.cs:279 has no Values loader; LcmEntity.cs:104 says "repeats").
  3. Both sides call an entity `ReversalEntry`, and both number model versions from 3. Unreleased on both sides, so
     no stored data is hurt, but only one can land as is.
  4. On our combined branch reversal entries are written by the sync only (IMiniLcmWriteApi.cs:236): nobody edits them
     in FW Lite yet. So "ours for what people edit" does not by itself decide that topic.

## Step 3: decision (reasoning; the verdict file has the publishable form)

The trial does not offer an alternative shape for what FW Lite shows. Format A is a one-way cache with the property as
its unit; it loses on criterion 1 the moment anything but the FieldWorks sync writes, and its README says so. Format B
is the liblcm layer and is good at it (item-level merge, read-back check on save), and it expects FW Lite's entities
to keep their own shape. So for each topic: ours for FW Lite's part, B's layer for the rest, later, by adding.
Door check per topic (what B's layer needs from our stored data, and whether it's there or addable):

- custom fields: definitions have all 8 facts of LcmCustomField; values of text fields map 1:1; other kinds: Details
  or new members, both additive. Two id schemes would exist unless the layer adopts our definition ids (its change).
- reversal: owner = ParentId, else index named by the layer, else index of the ws. Index entity, its lists: additive.
- variants: membership + types/hide/comment in links; grouping, order, show-under, listed-in in EntryReference beside.
  Nothing in stored bytes must change. What must be written down before release is in the verdict.

## Step 2c: the facts agent's file (typed-sense-facts.md), checked against my reading

Agrees on every point I had read: A's unit (property), B per writing system and per item, closed type list, no circle
check for references or reversal parents in A or B, B repeats membership, the only stored-name clash is
`ReversalEntry`, model versions 3-5 clash. New to me from its runs: B replaces a multi-item list field whole; field
deleted vs value edited depends on order in A and B; B's circle of reversal parents makes liblcm load neither;
merge of words leaves the other person's link on the gone word in B. None of it reverses a topic.

## Step 4: attack (ten minutes), outcome

Tried: (1) layer never comes; (2) membership stored twice once it comes; (3) per-link types on a two-target
reference; (4) writing system as index identity; (5) a loop that FieldWorks has (fork doesn't read it into links:
LinksInALoopOfEntries_ArentRead, so only the layer could hold it); (6) clock skew dropping a text change whose
definition comes later (Harmony's hybrid clock starts from the latest stored commit, CrdtKernel.cs:95: not a hole);
(7) reversal entries being read-only on the fork, so "what people edit" doesn't apply there. (7) lowers confidence on
reversal to 70% but B's unrepaired circle and the 1:1 mapping keep the fork's record. Verdict stands.
Final verdict: /tmp/run/notes/formats-verdict.md. No code changed, nothing committed or pushed, no CI started.
