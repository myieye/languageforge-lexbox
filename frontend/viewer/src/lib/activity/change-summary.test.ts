/* eslint-disable @typescript-eslint/naming-convention -- change payloads below mirror the PascalCase CRDT wire format on purpose */
import {describe, it, expect} from 'vitest';
import {commitBadge, describeActivity, describeActivityCapped, describeChange, explicitlyHandledChangeTypes, factCategory, groupByOwningEntry, recognizeBulkCreate, ROW_FACT_CAP, subjectLead, summarizeActivity, type ChangeFact, type ChangeFactWithInfo} from './change-summary';
import {knownChangeTypes} from '$lib/dotnet-types/generated-types/LcmCrdt/ChangeType';
import type {IChangeEntity} from '$lib/dotnet-types';
import type {IActivityEntryName} from '$lib/dotnet-types/generated-types/LcmCrdt/IActivityEntryName';

function entryName(id: string, headword?: string, homographNumber = 0): IActivityEntryName {
  return {id, headword, homographNumber};
}

function changeEntity(change: object): IChangeEntity {
  return {index: 0, commitId: 'c', entityId: 'e', change} as unknown as IChangeEntity;
}

describe('describeChange', () => {
  it('describes a jsonPatch entry edit (PascalCase wire format)', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:Entry',
      EntityId: 'e',
      PatchDocument: [{op: 'replace', path: '/LexemeForm/en', value: 'asdasd'}],
    }));
    expect(facts).toEqual([{kind: 'setField', entity: 'entry', fieldId: 'lexemeForm', ws: 'en', value: 'asdasd'}]);
  });

  it('summarizes a homograph-number patch specifically (not a generic patch)', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:Entry',
      PatchDocument: [{op: 'replace', path: '/HomographNumber', value: 2}],
    }));
    expect(facts).toEqual([{kind: 'setHomograph', value: '2'}]);
  });

  it("labels with the project's first writing system that has text, for anything but a word or an example an analysis one", () => {
    const wsIds = {vernacular: ['seh', 'ar'], analysis: ['en', 'fr', 'ar']};
    const domain = {'$type': 'AddSemanticDomainChange', SemanticDomain: {Code: '5.2', Name: {ar: 'طعام', fr: 'Nourriture', seh: 'Cakudya'}}};
    expect(describeChange(changeEntity(domain), wsIds)).toEqual([{kind: 'addItem', entity: 'sense', fieldId: 'semanticDomains', label: '5.2 Nourriture'}]);
    expect(describeChange(changeEntity({'$type': 'CreateEntryChange', LexemeForm: {ar: 'بيت', seh: ''}}), wsIds)).toMatchObject([{label: 'بيت'}]);
    expect(describeChange(changeEntity({'$type': 'CreateEntryChange', LexemeForm: {aa: 'unknown', en: 'house'}}), wsIds)).toMatchObject([{label: 'house'}]);
    expect(summarizeActivity([{entity: changeEntity(domain), info: {}}], undefined, wsIds).entries[0].fact).toMatchObject({label: '5.2 Nourriture'});
    expect(describeChange(changeEntity({'$type': 'CreatePublicationChange', Name: {seh: 'Bukhu'}}), wsIds)).toMatchObject([{label: 'Bukhu'}]);
    expect(describeChange(changeEntity({'$type': 'CreateSenseChange', Gloss: {ar: 'بيت', fr: 'maison'}}), wsIds)).toMatchObject([{label: 'maison'}]);
    expect(describeChange(changeEntity({'$type': 'CreateExampleSentenceChange', Sentence: {fr: 'La maison', ar: 'بيت'}}), wsIds)).toMatchObject([{label: 'بيت'}]);
  });

  it('tolerates camelCase wire format', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:Sense',
      entityId: 'e',
      patchDocument: [{op: 'replace', path: '/gloss/en', value: 'walk'}],
    }));
    expect(facts).toEqual([{kind: 'setField', entity: 'sense', fieldId: 'gloss', ws: 'en', value: 'walk'}]);
  });

  it('treats a remove op as clearing the field', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:Entry',
      PatchDocument: [{op: 'remove', path: '/CitationForm/fr'}],
    }));
    expect(facts).toEqual([{kind: 'clearField', entity: 'entry', fieldId: 'citationForm', ws: 'fr'}]);
  });

  it('extracts plain text from a rich-string value', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:Sense',
      PatchDocument: [{op: 'replace', path: '/Definition/en', value: {Spans: [{Text: 'to ', Ws: 'en'}, {Text: 'walk', Ws: 'en'}]}}],
    }));
    expect(facts).toEqual([{kind: 'setField', entity: 'sense', fieldId: 'definition', ws: 'en', value: 'to walk'}]);
  });

  it('flags an audio-WS set as audio instead of leaking the media URI', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:ExampleSentence',
      PatchDocument: [{op: 'add', path: '/Sentence/seh-Zxxx-x-audio', value: {Spans: [{Text: 'sil-media://lexbox.org/abc', Ws: 'seh-Zxxx-x-audio'}]}}],
    }));
    expect(facts).toEqual([{kind: 'setField', entity: 'example', fieldId: 'sentence', value: '', audio: true}]);
  });

  it('flags a sil-media value as audio even on a non-audio ws', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:ExampleSentence',
      PatchDocument: [{op: 'replace', path: '/Sentence/seh', value: 'sil-media://lexbox.org/xyz'}],
    }));
    expect(facts).toEqual([{kind: 'setField', entity: 'example', fieldId: 'sentence', value: '', audio: true}]);
  });

  it.each(['qaa-Zxxx-x-abc-audio', 'qaa-Zxxx-x-audio-abc'])('knows %s is audio', (ws) => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:ExampleSentence',
      PatchDocument: [{op: 'remove', path: `/Sentence/${ws}`}],
    }));
    expect(facts).toEqual([{kind: 'clearField', entity: 'example', fieldId: 'sentence', audio: true}]);
  });

  it('clears an audio ws without showing the raw audio ws code', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:ExampleSentence',
      PatchDocument: [{op: 'remove', path: '/Sentence/seh-Zxxx-x-audio'}],
    }));
    expect(facts).toEqual([{kind: 'clearField', entity: 'example', fieldId: 'sentence', audio: true}]);
  });

  it('describes entry creation with the headword', () => {
    const facts = describeChange(changeEntity({'$type': 'CreateEntryChange', LexemeForm: {en: 'apple'}, EntityId: 'e'}));
    expect(facts).toEqual([{kind: 'create', entity: 'entry', label: 'apple'}]);
  });

  it('describes sense creation with the gloss', () => {
    const facts = describeChange(changeEntity({'$type': 'CreateSenseChange', Gloss: {en: 'fruit'}, EntityId: 'e'}));
    expect(facts).toEqual([{kind: 'create', entity: 'sense', label: 'fruit'}]);
  });

  it('describes an example created with sentence text', () => {
    const facts = describeChange(changeEntity({'$type': 'CreateExampleSentenceChange', Sentence: {seh: 'Nyumba yanga'}, EntityId: 'e'}));
    expect(facts).toEqual([{kind: 'create', entity: 'example', label: 'Nyumba yanga', audioOnly: false}]);
  });

  it('flags an audio-only example instead of leaking the media URI', () => {
    const facts = describeChange(changeEntity({
      '$type': 'CreateExampleSentenceChange',
      Sentence: {'seh-Zxxx-x-audio': {Spans: [{Text: 'sil-media://lexbox.org/abc', Ws: 'seh-Zxxx-x-audio'}]}},
      EntityId: 'e',
    }));
    expect(facts).toEqual([{kind: 'create', entity: 'example', label: undefined, audioOnly: true}]);
  });

  it('describes deletion', () => {
    expect(describeChange(changeEntity({'$type': 'delete:Entry', EntityId: 'e'})))
      .toEqual([{kind: 'delete', entity: 'entry'}]);
  });

  it('describes a media-resource create/upload/delete (assumed audio without a file type)', () => {
    expect(describeChange(changeEntity({'$type': 'create:remote-resource', EntityId: 'r1'})))
      .toEqual([{kind: 'mediaResource', action: 'add', resourceId: 'r1', audio: true}]);
    expect(describeChange(changeEntity({'$type': 'uploaded:RemoteResource', EntityId: 'r1'})))
      .toEqual([{kind: 'mediaResource', action: 'upload', resourceId: 'r1', audio: true}]);
    expect(describeChange(changeEntity({'$type': 'delete:RemoteResource', EntityId: 'r1'})))
      .toEqual([{kind: 'mediaResource', action: 'delete', resourceId: 'r1', audio: true}]);
  });

  it("doesn't call a picture an audio recording", () => {
    function of(type: string, mimeType: string) {
      return describeChange(changeEntity({'$type': type, EntityId: 'r1', metadata: {filename: 'x', mimeType}}));
    }
    expect(of('create:remote-resource', 'image/jpeg')).toEqual([{kind: 'mediaResource', action: 'add', resourceId: 'r1', audio: false}]);
    expect(of('create:pendingUpload', 'image/jpeg')).toEqual([{kind: 'mediaResource', action: 'add', resourceId: 'r1', audio: false}]);
    expect(of('uploaded:RemoteResource', 'image/png')).toEqual([{kind: 'mediaResource', action: 'upload', resourceId: 'r1', audio: false}]);
    expect(of('create:remote-resource', 'audio/flac')).toEqual([{kind: 'mediaResource', action: 'add', resourceId: 'r1', audio: true}]);
  });

  it('calls a type this version does not have unknown, never by its class name', () => {
    for (const type of ['SomeFutureChange', 'create:widget', 'jsonPatch:Widget', 'delete:Widget', 'SetOrderChange:Widget'])
      expect(describeChange(changeEntity({'$type': type, EntityId: 'e'}))).toEqual([{kind: 'unknown'}]);
  });

  it('describes a patch of a field that no view has as an edit', () => {
    expect(describeChange(changeEntity({'$type': 'jsonPatch:Entry', PatchDocument: [{op: 'replace', path: '/SomeFutureField', value: null}]})))
      .toEqual([{kind: 'edit', entity: 'entry'}]);
  });

  it('yields one fact per patch operation', () => {
    const facts = describeChange(changeEntity({
      '$type': 'jsonPatch:Entry',
      PatchDocument: [
        {op: 'replace', path: '/LexemeForm/en', value: 'a'},
        {op: 'replace', path: '/CitationForm/en', value: 'b'},
      ],
    }));
    expect(facts).toHaveLength(2);
  });

  it('describes adding a semantic domain with its code and name', () => {
    expect(describeChange(changeEntity({'$type': 'AddSemanticDomainChange', SemanticDomain: {Id: 'd', Code: '1.1', Name: {en: 'Sky'}}, EntityId: 'e'})))
      .toEqual([{kind: 'addItem', entity: 'sense', fieldId: 'semanticDomains', label: '1.1 Sky'}]);
  });

  it('describes adding a complex form type with its name', () => {
    expect(describeChange(changeEntity({'$type': 'AddComplexFormTypeChange', ComplexFormType: {Id: 'c', Name: {en: 'Compound'}}, EntityId: 'e'})))
      .toEqual([{kind: 'addItem', entity: 'entry', fieldId: 'complexFormTypes', label: 'Compound'}]);
  });

  it('names merges, their undos, and deletes that take merged ones along', () => {
    const facts = ['Merge:Entry', 'Merge:Sense', 'UndoMerge:Entry', 'UndoMerge:Sense', 'DeleteWithMerged:Entry', 'DeleteWithMerged:Sense']
      .map(($type) => describeChange(changeEntity({$type, IntoId: 'target'})));
    expect(facts).toEqual([
      [{kind: 'merge', entity: 'entry'}],
      [{kind: 'merge', entity: 'sense'}],
      [{kind: 'merge', entity: 'entry', undo: true}],
      [{kind: 'merge', entity: 'sense', undo: true}],
      [{kind: 'delete', entity: 'entry', withMerged: true}],
      [{kind: 'delete', entity: 'sense', withMerged: true}],
    ]);
  });

  it('describes what happened to a variant link', () => {
    const facts = ['AddVariantChange', 'delete:Variant', 'jsonPatch:Variant', 'AddVariantTypeChange', 'RemoveVariantTypeChange']
      .map(type => describeChange(changeEntity({'$type': type, EntityId: 'v'})));
    expect(facts).toEqual([
      [{kind: 'variantLink', action: 'add'}],
      [{kind: 'variantLink', action: 'remove'}],
      [{kind: 'variantLink', action: 'change'}],
      [{kind: 'variantType', action: 'add'}],
      [{kind: 'variantType', action: 'remove'}],
    ]);
    expect(facts.map(([fact]) => factCategory(fact))).toEqual(['added', 'removed', 'changed', 'added', 'removed']);
  });

  it('describes a text in a custom field, named by the resolved target', () => {
    const text = {Spans: [{Text: 'x', Ws: 'en'}]};
    for (const type of ['SetCustomFieldText:Entry', 'SetCustomFieldText:Sense', 'SetCustomFieldText:ExampleSentence']) {
      expect(describeChange(changeEntity({'$type': type, FieldId: 'f', Ws: 'en', Text: text}))).toEqual([{kind: 'customFieldText', action: 'set', ws: 'en', value: 'x'}]);
      expect(describeChange(changeEntity({'$type': type, FieldId: 'f', Ws: 'en', Text: null}))).toEqual([{kind: 'customFieldText', action: 'clear', ws: 'en'}]);
    }
  });

  it('never shows the address of a recording in a custom field', () => {
    const change = (Text: unknown) => changeEntity({'$type': 'SetCustomFieldText:Entry', FieldId: 'f', Ws: 'en-Zxxx-x-audio', Text});
    expect(describeChange(change({Spans: [{Text: 'sil-media://x/y', Ws: 'en'}]}))).toEqual([{kind: 'customFieldText', action: 'set', audio: true}]);
    expect(describeChange(change(null))).toEqual([{kind: 'customFieldText', action: 'clear', audio: true}]);
  });

  it('describes removing a publication without a label (id only)', () => {
    expect(describeChange(changeEntity({'$type': 'RemovePublicationChange', PublicationId: 'p', EntityId: 'e'})))
      .toEqual([{kind: 'removeItem', entity: 'entry', fieldId: 'publishIn'}]);
  });

  it('routes set-part-of-speech to a field change (named later from the resolved target)', () => {
    expect(describeChange(changeEntity({'$type': 'SetPartOfSpeechChange', PartOfSpeechId: 'p', EntityId: 'e'})))
      .toEqual([{kind: 'changeField', entity: 'sense', fieldId: 'partOfSpeechId'}]);
  });

  it('treats a null part-of-speech id as clearing the field', () => {
    expect(describeChange(changeEntity({'$type': 'SetPartOfSpeechChange', PartOfSpeechId: null, EntityId: 'e'})))
      .toEqual([{kind: 'clearField', entity: 'sense', fieldId: 'partOfSpeechId'}]);
  });

  it('decodes a jsonPatch on a vocab object into a per-field edit', () => {
    expect(describeChange(changeEntity({
      '$type': 'jsonPatch:PartOfSpeech',
      PatchDocument: [{op: 'replace', path: '/Name/en', value: 'Verb'}],
    }))).toEqual([{kind: 'editObjectField', object: 'partOfSpeech', field: 'name', ws: 'en', value: 'Verb'}]);
  });

  it('does not name an internal field of a vocab object', () => {
    expect(describeChange(changeEntity({'$type': 'jsonPatch:PartOfSpeech', PatchDocument: [{op: 'replace', path: '/Predefined', value: true}]})))
      .toEqual([{kind: 'editObject', object: 'partOfSpeech'}]);
  });

  it('falls back to a generic object edit when a vocab jsonPatch has no decodable ops', () => {
    expect(describeChange(changeEntity({'$type': 'jsonPatch:PartOfSpeech', PatchDocument: []})))
      .toEqual([{kind: 'editObject', object: 'partOfSpeech'}]);
  });

  it('describes reordering by collection', () => {
    expect(describeChange(changeEntity({'$type': 'SetOrderChange:Sense', Order: 1, EntityId: 'e'})))
      .toEqual([{kind: 'reorder', collection: 'senses'}]);
  });

  it('describes the sense-picture and main-publication changes (added on develop)', () => {
    expect(describeChange(changeEntity({'$type': 'CreateSensePictureChange', EntityId: 'e'}))).toEqual([{kind: 'sensePicture', action: 'add'}]);
    expect(describeChange(changeEntity({'$type': 'RemoveSensePictureChange', EntityId: 'e'}))).toEqual([{kind: 'sensePicture', action: 'remove'}]);
    expect(describeChange(changeEntity({'$type': 'UpdateSensePictureChange', EntityId: 'e'}))).toEqual([{kind: 'sensePicture', action: 'update'}]);
    expect(describeChange(changeEntity({'$type': 'ReorderSensePictureChange', EntityId: 'e'}))).toEqual([{kind: 'sensePicture', action: 'reorder'}]);
    expect(describeChange(changeEntity({'$type': 'SetMainPublicationChange', EntityId: 'e'}))).toEqual([{kind: 'setMainPublication'}]);
  });

  it('describes moving a sense or example', () => {
    expect(describeChange(changeEntity({'$type': 'MoveSenseToEntryChange', EntryId: 'x', EntityId: 'e'})))
      .toEqual([{kind: 'moveSense'}]);
    expect(describeChange(changeEntity({'$type': 'SetParentChange:Sense', ParentId: 'p', EntityId: 'e'})))
      .toEqual([{kind: 'senseParent', isSubsense: true}]);
    expect(describeChange(changeEntity({'$type': 'SetParentChange:Sense', ParentId: null, EntityId: 'e'})))
      .toEqual([{kind: 'senseParent', isSubsense: false}]);
    expect(describeChange(changeEntity({'$type': 'MoveExampleSentenceToSenseChange', SenseId: 'x', EntityId: 'e'})))
      .toEqual([{kind: 'moveExample'}]);
  });

  it('describes creating a vocabulary object with its name', () => {
    expect(describeChange(changeEntity({'$type': 'CreatePartOfSpeechChange', Name: {en: 'Noun'}, EntityId: 'e'})))
      .toEqual([{kind: 'createObject', object: 'partOfSpeech', label: 'Noun'}]);
  });

  it('labels a created semantic domain with its code and name (not just the code)', () => {
    expect(describeChange(changeEntity({'$type': 'CreateSemanticDomainChange', Code: '5.2', Name: {en: 'Food'}, EntityId: 'd'})))
      .toEqual([{kind: 'createObject', object: 'semanticDomain', label: '5.2 Food'}]);
  });

  it('describes changes of a reversal entry', () => {
    expect(describeChange(changeEntity({'$type': 'CreateReversalEntryChange', WritingSystem: 'en', Form: {en: 'fruit'}, EntityId: 'r'})))
      .toEqual([{kind: 'createObject', object: 'reversalEntry', label: 'fruit'}]);
    for (const type of ['AddReversalSenseChange', 'RemoveReversalSenseChange', 'SetParentChange:ReversalEntry', 'SetOrderChange:ReversalEntry']) {
      expect(describeChange(changeEntity({'$type': type, EntityId: 'r'}))).toEqual([{kind: 'editObject', object: 'reversalEntry'}]);
    }
    expect(describeChange(changeEntity({'$type': 'jsonPatch:ReversalEntry', PatchDocument: [{op: 'replace', path: '/Form/en', value: 'fig'}], EntityId: 'r'})))
      .toEqual([{kind: 'editObjectField', object: 'reversalEntry', field: 'form', ws: 'en', value: 'fig'}]);
  });

  it('labels an edited custom view with its name, like the create does', () => {
    expect(describeChange(changeEntity({'$type': 'EditCustomViewChange', Name: 'Example sentences (pt)', EntityId: 'v'})))
      .toEqual([{kind: 'editObject', object: 'customView', label: 'Example sentences (pt)'}]);
  });

  it.each([['ReadOnlyEntryFields', ['note']], ['readOnlySenseFields', []], ['readOnlyExampleFields', ['sentence']]])(
    'says that an edit of a custom view changed %s', (list, fieldIds) => {
      expect(describeChange(changeEntity({'$type': 'EditCustomViewChange', Name: 'Mine', EntityId: 'v', [list]: fieldIds})))
        .toEqual([{kind: 'editObject', object: 'customView', label: 'Mine', readOnlyFields: true}]);
    });

  // Handlers whose whole job is picking the right payload property — table-pinned so a wrong-property
  // regression (e.g. reading `publication` where the wire has `newPublication`) can't hide behind the
  // routing-only exhaustiveness test below.
  it.each<[object, ChangeFact]>([
    [{'$type': 'ReplaceSemanticDomainChange', SemanticDomain: {Code: '5.2', Name: {en: 'Food'}}, EntityId: 's'},
      {kind: 'replaceItem', entity: 'sense', fieldId: 'semanticDomains', label: '5.2 Food'}],
    [{'$type': 'AddPublicationChange', Publication: {Name: {en: 'Main Dictionary'}}, EntityId: 'e'},
      {kind: 'addItem', entity: 'entry', fieldId: 'publishIn', label: 'Main Dictionary'}],
    [{'$type': 'ReplacePublicationChange', NewPublication: {Name: {en: 'School Dictionary'}}, EntityId: 'e'},
      {kind: 'replaceItem', entity: 'entry', fieldId: 'publishIn', label: 'School Dictionary'}],
    [{'$type': 'AddTranslationChange', EntityId: 'x'},
      {kind: 'addItem', entity: 'example', fieldId: 'translations'}],
    [{'$type': 'RemoveTranslationChange', EntityId: 'x'},
      {kind: 'removeItem', entity: 'example', fieldId: 'translations'}],
    [{'$type': 'UpdateTranslationChange', EntityId: 'x'},
      {kind: 'changeField', entity: 'example', fieldId: 'translations'}],
    [{'$type': 'UpdateTranslationChange', EntityId: 'x', Patch: [{op: 'add', path: '/Text/fr', value: {Spans: [{Ws: 'fr', Text: 'la pluie tombe'}]}}]},
      {kind: 'setField', entity: 'example', fieldId: 'translations', ws: 'fr', value: 'la pluie tombe'}],
    [{'$type': 'UpdateTranslationChange', EntityId: 'x', Patch: [{op: 'remove', path: '/Text/fr'}]},
      {kind: 'clearField', entity: 'example', fieldId: 'translations', ws: 'fr'}],
    [{'$type': 'SetFirstTranslationIdChange', EntityId: 'x'},
      {kind: 'setDefaultTranslation'}],
    [{'$type': 'AddEntryComponentChange', EntityId: 'c'},
      {kind: 'componentLink', action: 'add'}],
  ])('describes %j', (change, expected) => {
    expect(describeChange(changeEntity(change))).toEqual([expected]);
  });

  it('decodes a vocab jsonPatch remove op as clearing the field', () => {
    expect(describeChange(changeEntity({
      '$type': 'jsonPatch:PartOfSpeech',
      PatchDocument: [{op: 'remove', path: '/Name/en'}],
    }))).toEqual([{kind: 'editObjectField', object: 'partOfSpeech', field: 'name', ws: 'en', cleared: true}]);
  });

  it('summarizes a comment post as just the comment (the paired thread create is plumbing, not a fact)', () => {
    expect(describeChange(changeEntity({'$type': 'CreateCommentThreadChange', SubjectId: 's', EntityId: 't'}))).toEqual([]);
    expect(describeChange(changeEntity({'$type': 'CreateUserCommentChange', Text: 'looks wrong', EntityId: 'c'})))
      .toEqual([{kind: 'comment', action: 'add', text: 'looks wrong'}]);
  });

  it('describes the reviewed mark', () => {
    expect(describeChange(changeEntity({'$type': 'SetReviewMarkChange', EntryId: 'e', Seen: [], EntityId: 'm'})))
      .toEqual([{kind: 'reviewMark', action: 'set'}]);
    expect(describeChange(changeEntity({'$type': 'SetReviewMarkChange', EntryId: 'e', EntityId: 'm'})))
      .toEqual([{kind: 'reviewMark', action: 'set'}]);
    expect(describeChange(changeEntity({'$type': 'SetReviewMarkChange', EntryId: 'e', Removed: true, EntityId: 'm'})))
      .toEqual([{kind: 'reviewMark', action: 'remove'}]);
  });

  it('describes comment edits and deletions', () => {
    expect(describeChange(changeEntity({'$type': 'EditUserCommentChange', Text: 'fixed now', EntityId: 'c'})))
      .toEqual([{kind: 'comment', action: 'edit', text: 'fixed now'}]);
    expect(describeChange(changeEntity({'$type': 'delete:UserComment', EntityId: 'c'})))
      .toEqual([{kind: 'comment', action: 'delete'}]);
    expect(describeChange(changeEntity({'$type': 'delete:CommentThread', EntityId: 't'})))
      .toEqual([{kind: 'commentThread', action: 'delete'}]);
  });

  it('reads a thread-status change in both wire shapes (numeric sqlite JSON and string enum)', () => {
    expect(describeChange(changeEntity({'$type': 'SetCommentThreadStatusChange', Status: 1, EntityId: 't'})))
      .toEqual([{kind: 'commentThread', action: 'close'}]);
    expect(describeChange(changeEntity({'$type': 'SetCommentThreadStatusChange', Status: 'Closed', EntityId: 't'})))
      .toEqual([{kind: 'commentThread', action: 'close'}]);
    expect(describeChange(changeEntity({'$type': 'SetCommentThreadStatusChange', Status: 0, EntityId: 't'})))
      .toEqual([{kind: 'commentThread', action: 'reopen'}]);
    expect(describeChange(changeEntity({'$type': 'SetCommentThreadStatusChange', Status: 'Open', EntityId: 't'})))
      .toEqual([{kind: 'commentThread', action: 'reopen'}]);
  });

  it('names the default view, and says when there is none any more', () => {
    const everyone = '7a82333b-75cd-41cc-ace5-1a9652551cb8';
    expect(describeChange(changeEntity({'$type': 'SetViewAssignmentChange', ViewId: 'FieldWorks', EntityId: everyone})))
      .toEqual([{kind: 'setDefaultView', viewId: 'FieldWorks'}]);
    expect(describeChange(changeEntity({'$type': 'SetViewAssignmentChange', viewId: null, entityId: everyone})))
      .toEqual([{kind: 'setDefaultView', viewId: undefined}]);
  });

  it('does not call a view for somebody else the default view', () => {
    expect(describeChange(changeEntity({'$type': 'SetViewAssignmentChange', ViewId: 'FieldWorks', Role: 'Editor', EntityId: 'someone'})))
      .toEqual([{kind: 'editObject', object: 'viewAssignment'}]);
  });

  it('handles every backend change type (generated list)', () => {
    const unhandled = knownChangeTypes.filter((type) =>
      describeChange(changeEntity({'$type': type})).some((fact) => fact.kind === 'unknown'));
    expect(unhandled).toEqual([]);
  });

  it('has no handler for a change type the backend never emits (reverse coverage — no dead handlers)', () => {
    const known = new Set<string>(knownChangeTypes);
    const stale = explicitlyHandledChangeTypes.filter((type) => !known.has(type));
    expect(stale).toEqual([]);
  });
});

describe('describeActivity', () => {
  it('threads the resolved info onto each fact of a change', () => {
    const info = {entry: entryName('e1', 'Apfel'), sense: {label: 'apple'}, target: {text: '5.2 Food', homographNumber: 0}};
    const result = describeActivity(
      [changeEntity({'$type': 'RemoveSemanticDomainChange', SemanticDomainId: 'd', EntityId: 'e'})],
      [info],
    );
    expect(result).toEqual([{fact: {kind: 'removeItem', entity: 'sense', fieldId: 'semanticDomains'}, info}]);
  });

  it('threads a media-resource fact through unchanged (audio assumed at describe time)', () => {
    const result = describeActivity([changeEntity({'$type': 'create:remote-resource', EntityId: 'r1'})]);
    expect(result[0].fact).toEqual({kind: 'mediaResource', action: 'add', resourceId: 'r1', audio: true});
  });
});

describe('recognizeBulkCreate', () => {
  it('collapses a bulk vocab import to a count', () => {
    const result = recognizeBulkCreate(
      [changeEntity({'$type': 'CreateSemanticDomainChange'}), changeEntity({'$type': 'CreateSemanticDomainChange'}), changeEntity({'$type': 'CreateSemanticDomainChange'})],
      [{}, {}, {}],
      ['CreateSemanticDomainChange'],
    );
    expect(result?.fact).toEqual({kind: 'bulkCreate', noun: 'semanticDomains', count: 3});
  });

  it('collapses a bulk entry import (different entries) to a count', () => {
    const result = recognizeBulkCreate(
      [changeEntity({'$type': 'CreateEntryChange'}), changeEntity({'$type': 'CreateEntryChange'})],
      [{entry: entryName('e1')}, {entry: entryName('e2')}],
      ['CreateEntryChange'],
    );
    expect(result?.fact).toEqual({kind: 'bulkCreate', noun: 'entries', count: 2});
  });

  it('does not collapse creates that all build one entry tree (those group under the headword instead)', () => {
    expect(recognizeBulkCreate(
      [changeEntity({'$type': 'CreateSenseChange'}), changeEntity({'$type': 'CreateSenseChange'})],
      [{entry: entryName('e1')}, {entry: entryName('e1')}],
      ['CreateSenseChange'],
    )).toBeNull();
  });

  it('does not collapse a single change', () => {
    expect(recognizeBulkCreate([changeEntity({'$type': 'CreateEntryChange'})], [{entry: entryName('e1')}], ['CreateEntryChange'])).toBeNull();
  });

  it('has a bulk noun for every create change type, so any batch collapses', () => {
    const createTypes = knownChangeTypes.filter((type) =>
      describeChange(changeEntity({'$type': type})).some((f) => f.kind === 'create' || f.kind === 'createObject'),
    );
    const uncollapsed = createTypes.filter((type) =>
      recognizeBulkCreate([changeEntity({'$type': type}), changeEntity({'$type': type})], [{}, {}], [type])?.fact.kind !== 'bulkCreate',
    );
    expect(uncollapsed).toEqual([]);
  });
});

describe('summarizeActivity', () => {
  function patchChange() {
    return changeEntity({'$type': 'jsonPatch:Entry', PatchDocument: [{op: 'replace', path: '/LexemeForm/en', value: 'x'}]});
  }

  it('caps the listed facts and counts the left-off changes', () => {
    const overCap = ROW_FACT_CAP + 5;
    const changes = Array.from({length: overCap}, patchChange);
    const result = summarizeActivity(changes.map((entity, i) => ({entity, info: {entry: entryName(`e${i}`)}}))); // different roots → not collapsed
    expect(result.entries.length).toBe(ROW_FACT_CAP);
    expect(result.remaining).toBe(overCap - ROW_FACT_CAP);
  });

  it('renders the change that fills the fact budget whole, so remaining counts whole changes', () => {
    function multiFactChange() {
      return changeEntity({
        '$type': 'jsonPatch:Entry',
        PatchDocument: Array.from({length: 4}, (_, i) => ({op: 'replace', path: `/LexemeForm/ws${i}`, value: 'x'})),
      });
    }
    const result = describeActivityCapped([multiFactChange(), multiFactChange(), patchChange()], undefined, 6);
    expect(result.entries.length).toBe(8); // second change crosses the budget but is not truncated
    expect(result.remaining).toBe(1);
  });

  it('lists an entry-creation commit instead of collapsing it, so it groups like the same tree in a bigger commit', () => {
    const result = summarizeActivity([
      {entity: changeEntity({'$type': 'CreateEntryChange'}), info: {entry: entryName('e1', 'Apfel')}},
      {entity: changeEntity({'$type': 'CreateSenseChange'}), info: {entry: entryName('e1', 'Apfel'), sense: {label: 'apple'}}},
    ]);
    expect(result.remaining).toBe(0);
    expect(result.entries.map((e) => e.fact)).toMatchObject([
      {kind: 'create', entity: 'entry'},
      {kind: 'create', entity: 'sense'},
    ]);
  });

  it('collapses a bulk create to one counted line', () => {
    const result = summarizeActivity([
      {entity: changeEntity({'$type': 'CreateEntryChange'}), info: {entry: entryName('e1')}},
      {entity: changeEntity({'$type': 'CreateEntryChange'}), info: {entry: entryName('e2')}},
    ]);
    expect(result.entries).toHaveLength(1);
    expect(result.remaining).toBe(0);
    expect(result.entries[0].fact).toEqual({kind: 'bulkCreate', noun: 'entries', count: 2});
  });
});

describe('groupByOwningEntry', () => {
  const edit: ChangeFact = {kind: 'setField', entity: 'entry', fieldId: 'lexemeForm', value: 'x'};
  function f(entryId: string | undefined, headword?: string, senseLabel?: string): ChangeFactWithInfo {
    return {fact: edit, info: {entry: entryId ? entryName(entryId, headword) : undefined, sense: senseLabel ? {label: senseLabel} : undefined}};
  }

  it('groups mixed entry/sense/example facts of one entry tree, whatever their subjects', () => {
    const groups = groupByOwningEntry([
      f('e1', 'nyumba'),
      f('e1', 'nyumba', 'house'),
      f('e1', 'nyumba', 'hut'),
    ]);
    expect(groups).toHaveLength(1);
    expect(groups[0].entry?.headword).toBe('nyumba');
    expect(groups[0].facts.map((e) => e.info?.sense?.label)).toEqual([undefined, 'house', 'hut']);
  });

  it('merges non-adjacent facts of the same root, keeping first-occurrence group order', () => {
    const groups = groupByOwningEntry([f('e1', 'a'), f('e2', 'b'), f('e1', 'a')]);
    expect(groups.map((g) => g.entry?.headword)).toEqual(['a', 'b']);
    expect(groups[0].facts).toHaveLength(2);
    expect(groups[1].facts).toHaveLength(1);
  });

  it('still groups by root when the headword is missing, giving the group no header entry', () => {
    const groups = groupByOwningEntry([f('e1', undefined), f('e1', '')]);
    expect(groups).toHaveLength(1);
    expect(groups[0].entry).toBeUndefined();
    expect(groups[0].facts).toHaveLength(2);
  });

  it('never groups facts without a owning entry, even with identical subjects', () => {
    const noun: ChangeFactWithInfo = {fact: edit, info: {objectName: 'Noun'}};
    const groups = groupByOwningEntry([noun, {...noun}]);
    expect(groups).toHaveLength(2);
    expect(groups.every((g) => g.entry === undefined && g.facts.length === 1)).toBe(true);
  });

  it('promotes the owning entry\'s create to the group lead, keeping the other facts listed', () => {
    const create: ChangeFactWithInfo = {fact: {kind: 'create', entity: 'entry', label: 'nyumba'}, info: {entry: entryName('e1', 'nyumba')}};
    const groups = groupByOwningEntry([create, f('e1', 'nyumba'), f('e1', 'nyumba')]);
    expect(groups).toHaveLength(1);
    expect(groups[0].lead).toBe(create);
    expect(groups[0].facts).toHaveLength(2);
    expect(groups[0].entry?.headword).toBe('nyumba');
  });

  it('promotes a owning entry delete, but never a sense create', () => {
    const del: ChangeFactWithInfo = {fact: {kind: 'delete', entity: 'entry'}, info: {entry: entryName('e1', 'nyumba')}};
    expect(groupByOwningEntry([f('e1'), del])[0].lead).toBe(del);
    const senseCreate: ChangeFactWithInfo = {fact: {kind: 'create', entity: 'sense', label: 'house'}, info: {entry: entryName('e1')}};
    const groups = groupByOwningEntry([senseCreate, f('e1')]);
    expect(groups[0].lead).toBeUndefined();
    expect(groups[0].facts).toHaveLength(2);
  });

  it('keeps a solo create as the lead with no listed facts', () => {
    const create: ChangeFactWithInfo = {fact: {kind: 'create', entity: 'entry'}, info: {entry: entryName('e1')}};
    const groups = groupByOwningEntry([create]);
    expect(groups[0].lead).toBe(create);
    expect(groups[0].facts).toHaveLength(0);
  });
});

describe('factCategory', () => {
  it('maps facts to add/remove/change/reorder categories', () => {
    expect(factCategory({kind: 'create', entity: 'entry'})).toBe('added');
    expect(factCategory({kind: 'addItem', entity: 'sense', fieldId: 'semanticDomains'})).toBe('added');
    expect(factCategory({kind: 'delete', entity: 'entry'})).toBe('removed');
    expect(factCategory({kind: 'clearField', entity: 'entry', fieldId: 'citationForm'})).toBe('removed');
    expect(factCategory({kind: 'setField', entity: 'entry', fieldId: 'lexemeForm', value: 'x'})).toBe('changed');
    expect(factCategory({kind: 'reorder', collection: 'senses'})).toBe('reordered');
    expect(factCategory({kind: 'componentLink', action: 'remove'})).toBe('removed');
    expect(factCategory({kind: 'mediaResource', action: 'delete'})).toBe('removed');
    expect(factCategory({kind: 'unknown'})).toBe('other');
  });
});

describe('commitBadge', () => {
  function summary(...facts: ChangeFact[]): {entries: ChangeFactWithInfo[]; remaining: number} {
    return {entries: facts.map((fact) => ({fact})), remaining: 0};
  }

  it('colours structural creates and deletes', () => {
    expect(commitBadge(summary({kind: 'create', entity: 'entry'}))).toEqual({category: 'added', structural: true});
    expect(commitBadge(summary({kind: 'delete', entity: 'sense'}))).toEqual({category: 'removed', structural: true});
    expect(commitBadge(summary({kind: 'bulkCreate', noun: 'entries', count: 100}))).toEqual({category: 'added', structural: true});
    expect(commitBadge(summary({kind: 'deleteObject', object: 'publication'}))).toEqual({category: 'removed', structural: true});
  });

  it('classifies content-level facts without colour', () => {
    expect(commitBadge(summary({kind: 'addItem', entity: 'sense', fieldId: 'semanticDomains'}))).toEqual({category: 'added', structural: false});
    expect(commitBadge(summary({kind: 'clearField', entity: 'entry', fieldId: 'note'}))).toEqual({category: 'removed', structural: false});
    expect(commitBadge(summary({kind: 'create', entity: 'example'}))).toEqual({category: 'added', structural: false});
    expect(commitBadge(summary({kind: 'setField', entity: 'entry', fieldId: 'lexemeForm', value: 'x'}))).toEqual({category: 'changed', structural: false});
    expect(commitBadge(summary({kind: 'reorder', collection: 'senses'}))).toEqual({category: 'reordered', structural: false});
  });

  it('gives mixed or unrecognized commits no badge', () => {
    expect(commitBadge(summary(
      {kind: 'setField', entity: 'entry', fieldId: 'lexemeForm', value: 'x'},
      {kind: 'delete', entity: 'sense'},
    ))).toBeUndefined();
    expect(commitBadge({entries: summary({kind: 'setField', entity: 'entry', fieldId: 'lexemeForm', value: 'x'}).entries, remaining: 12})).toBeUndefined();
    expect(commitBadge(summary({kind: 'unknown'}))).toBeUndefined();
  });
});

describe('subjectLead', () => {
  const senseEdit: ChangeFact = {kind: 'setField', entity: 'sense', fieldId: 'gloss', value: 'x'};
  const entryEdit: ChangeFact = {kind: 'setField', entity: 'entry', fieldId: 'lexemeForm', value: 'x'};
  const senseCreate: ChangeFact = {kind: 'create', entity: 'sense', label: 'shore'};
  const comment: ChangeFact = {kind: 'comment', action: 'add', text: 'x'};
  const bank = entryName('e1', 'Bank', 2);

  it('leads with the entry and its sense', () => {
    expect(subjectLead(senseEdit, {entry: bank, sense: {label: 'shore', number: '1'}}, false)).toEqual({entry: bank, sense: {label: 'shore', number: '1'}});
  });

  it('drops the entry under a group header that shows it', () => {
    expect(subjectLead(senseEdit, {entry: bank, sense: {label: 'shore'}}, true)).toEqual({entry: undefined, sense: {label: 'shore'}});
    expect(subjectLead(entryEdit, {entry: bank}, true)).toBeUndefined();
  });

  it('shows an unnamed sense only when the fact is about the sense, unless it has a number', () => {
    expect(subjectLead(senseEdit, {entry: bank, sense: {}}, false)).toEqual({entry: bank, sense: {}});
    expect(subjectLead(comment, {entry: bank, sense: {}}, false)).toEqual({entry: bank, sense: undefined});
    expect(subjectLead(comment, {entry: bank, sense: {number: '2'}}, true)).toEqual({entry: undefined, sense: {number: '2'}});
  });

  it('keeps a sense create on its parent entry', () => {
    expect(subjectLead(senseCreate, {entry: bank}, false)).toEqual({entry: bank, sense: undefined});
  });

  it('leads with the bare sense when the entry has no headword', () => {
    expect(subjectLead(senseEdit, {entry: entryName('e1'), sense: {label: 'shore'}}, true)).toEqual({bareSense: {label: 'shore'}});
    expect(subjectLead(senseEdit, {entry: entryName('e1'), sense: {}}, false)).toBeUndefined();
  });
});

describe('describeChange of a restore', () => {
  it('says that the entry was restored, not which fields the patch sets', () => {
    const patchDocument = [{op: 'replace', path: '/DeletedAt', value: null}, {op: 'replace', path: '/HomographNumber', value: 2}];
    expect(describeChange(changeEntity({$type: 'jsonPatch:Entry', patchDocument}))).toEqual([{kind: 'restoreEntry'}]);
  });

  it.each([
    ['setting the deleted mark', 'Entry', '2026-01-02T00:00:00Z'],
    ['restoring only a sense', 'Sense', null],
  ])('does not call %s a restored entry', (_, type, value) => {
    const patchDocument = [{op: 'replace', path: '/DeletedAt', value}];
    expect(describeChange(changeEntity({$type: `jsonPatch:${type}`, patchDocument}))).not.toContainEqual({kind: 'restoreEntry'});
  });
});

describe('summarizeActivity of a restore', () => {
  const info = {entry: entryName('e', 'apple')};
  const changes = ['CreateEntryChange', 'CreateSenseChange'].map((type) => ({entity: changeEntity({$type: type}), info}));

  it('is one line naming the entry', () => {
    const summary = summarizeActivity(changes, {extraMetadata: {RestoredEntry: 'e'}});
    expect(summary).toEqual({entries: [{fact: {kind: 'restoreEntry'}, info}], remaining: 0});
    expect(commitBadge(summary)).toEqual({category: 'added', structural: true});
  });

  it('leaves other commits alone', () => {
    expect(summarizeActivity(changes, {extraMetadata: {}}).entries).toHaveLength(2);
  });

  it('does not say that a part was moved, when a restore brings it back later', () => {
    const late = ['jsonPatch:Sense', 'MoveSenseToEntryChange', 'jsonPatch:ExampleSentence', 'MoveExampleSentenceToSenseChange'].map((type) => ({
      entity: changeEntity({$type: type, patchDocument: [{op: 'replace', path: '/DeletedAt', value: null}]}), info,
    }));
    expect(summarizeActivity(late, {extraMetadata: {RestoredEntry: 'word'}}).entries.map(({fact}) => fact)).toEqual([{kind: 'restorePart', entity: 'sense'}, {kind: 'restorePart', entity: 'example'}]);
  });

  it.each([['Sense', 'sense'], ['ExampleSentence', 'example']])('is one line naming a restored %s', (type, entity) => {
    const part = {entity: {...changeEntity({$type: `jsonPatch:${type}`}), entityId: 'part'}, info: {...info, sense: {label: 'fruit'}}};
    expect(summarizeActivity([part, ...changes], {extraMetadata: {RestoredEntry: 'part'}}))
      .toEqual({entries: [{fact: {kind: 'restorePart', entity}, info: part.info}], remaining: 0});
  });
});
