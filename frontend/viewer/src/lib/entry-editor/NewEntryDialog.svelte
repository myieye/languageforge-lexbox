<script lang="ts" module>
  export type EntryTemplate = Partial<Pick<IEntry, 'publishIn'>>;
  // should not include partOfSpeechId, because the editor doesn't read that it only sets it
  export type SenseTemplate = Partial<Pick<ISense, 'partOfSpeech' | 'semanticDomains'>>;
  export type NewEntryOptions = {
    /** Offer to add one word after another. The caller gets the last one. */
    allowAnother?: boolean;
    /** The caller opens the new word */
    opensEntry?: boolean;
  };
</script>

<script lang="ts">
  import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import type {IEntry, ISense, MorphTypeKind} from '$lib/dotnet-types';
  import {createEntryOptions} from '$lib/create-entry-options';
  import {tick, untrack} from 'svelte';
  import {locale, t} from 'svelte-i18n-lingui';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {Button} from '$lib/components/ui/button';
  import * as Dialog from '$lib/components/ui/dialog';
  import {useSaveHandler} from '../services/save-event-service.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {defaultEntry, defaultSense, randomId} from '../utils';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import {useWritingSystemService, usePublications} from '$project/data';
  import {useDialogsService} from '$lib/services/dialogs-service.js';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {isComposing, isSubmitEnter} from '$lib/utils/submit-on-enter';
  import {hasPrimaryModifier, primaryShortcut} from '$lib/utils/platform';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {pt, tvt} from '$lib/views/view-text';
  import * as Editor from '$lib/components/editor';
  import Icon from '$lib/components/ui/icon/icon.svelte';
  import DuplicateCheckSection from './duplicate-check/DuplicateCheckSection.svelte';
  import CitationFormField from './field-editors/CitationFormField.svelte';
  import EntryEditorPrimitive from './object-editors/EntryEditorPrimitive.svelte';
  import ObjectHeader from './object-editors/ObjectHeader.svelte';
  import SenseEditorPrimitive from './object-editors/SenseEditorPrimitive.svelte';
  import AddSenseButton from './object-editors/AddSenseButton.svelte';
  import type {WsInputNote} from '$lib/components/field-editors';
  import {entityConfig, type FieldId} from '$lib/views/entity-config';
  import {showsField, type View} from '$lib/views/view-data';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import type {LexemeFormProblem} from '$project/data/morph-type-markers';
  import {newEntryFields} from './new-entry-fields';
  import {NewEntryMorphType} from './new-entry-morph-type.svelte';
  import {useDrafts} from './drafts.svelte';
  import {useEntryAutosave} from './entry-autosave.svelte';
  import {changedTexts, mergeEdit, same} from './merge-edit';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useAddedMeanings, type SentMeaning} from './added-meanings.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useMergeLabels} from '$lib/merge/merge-labels';
  import {useFeatures} from '$lib/services/feature-service';

  type Request = {entry: Partial<IEntry>, sense?: Partial<Omit<ISense, 'partOfSpeechId'>>};
  type Draft = {
    entry: IEntry,
    sense?: ISense,
    /** What the dialog was opened with */
    request: Request,
    /** The view it was typed in, so that no field with text is hidden */
    view: View,
    pickedMorphType?: MorphTypeKind,
    hasMainPublication: boolean,
    /** What was sent to be added, if there was no answer yet: it may have been added. */
    sent?: IEntry,
    /** The same for the meaning, when that was to be added to an existing word */
    sentMeaning?: SentMeaning,
  };

  let open = $state(false);
  useBackHandler({addToStack: () => open, onBack: close, key: 'new-entry-dialog'});
  let loading = $state(false);

  let entry = $state(defaultEntry());
  let sense = $state<ISense | undefined>(untrack(() => defaultSense(entry.id)));

  const viewService = useViewService();
  // The view when the dialog opened: a synced change to it must not hide what the user typed
  let view = $state.raw(viewService.currentView);
  const writingSystemService = useWritingSystemService();
  const publicationService = usePublications();
  const dialogsService = useDialogsService();
  const morphTypes = useMorphTypesService();
  dialogsService.invokeNewEntryDialog = openWithValue;
  const api = useMiniLcmApi();
  const saveHandler = useSaveHandler();
  const autosave = useEntryAutosave();
  const drafts = useDrafts<Draft>('new-entry');
  const features = useFeatures();
  const labels = useMergeLabels();
  const addedMeanings = useAddedMeanings();
  const platform = usePlatformFeaturesService();
  let requester: {
    resolve: (entry: IEntry | undefined) => void
  } | undefined;
  let opensEntry = false;
  let hasMainPublication = false;
  let addMainPublicationPromise: Promise<void> | undefined;
  let allowAnother = $state(false);
  /** The last word that was added while the dialog stayed open */
  let lastAdded = $state.raw<IEntry>();

  // Watch for changes in the open state to detect when the dialog is closed
  $effect(() => {
    if (!open) {
      onClosing();
    }
  });

  let editor = $state<Editor.Root>();
  let dialogContent = $state<HTMLElement | null>(null);

  let request = $state.raw<Request>({entry: {}});
  const entryTemplate = $derived(request.entry);
  const senseTemplate = $derived(request.sense);
  const fields = $derived(newEntryFields(view, entryTemplate, senseTemplate));

  const morphType = new NewEntryMorphType({
    entry: () => entry,
    vernacularWsIds: () => writingSystemService.vernacularNoAudio.map(ws => ws.wsId),
    alwaysShowPicker: () => showsField(view, 'morphType'),
    citationFormOnly: () => !fields.includes('lexemeForm'),
    morphTypes,
  });

  function morphTypeName(kind: MorphTypeKind): string {
    const type = morphTypes.byKind(kind);
    return type ? morphTypeLabel(type, writingSystemService) : kind;
  }
  const morphTypeAnnouncement = $derived(morphType.announced ? $t`Morph type: ${morphTypeName(morphType.announced)}` : '');

  function onEntryFieldChanged(_entry: IEntry, field: FieldId) {
    if (field === 'morphType') morphType.onPicked();
  }

  function toNote(wsId: string, problem: LexemeFormProblem): WsInputNote {
    const form = entry.lexemeForm[wsId];
    const stored = morphType.storedLexemeForm[wsId];
    switch (problem.kind) {
      case 'unsupportedMorphType':
        return {message: $t`The markers in "${form}" are for a custom morph type. FieldWorks Lite can't create those yet.`, severity: 'error'};
      case 'unmatchedMarkers': {
        const options = new Intl.ListFormat($locale, {type: 'disjunction'}).format(problem.suggestions.map(s => `"${s}"`));
        const message = problem.suggestions.length
          ? $t`Check the markers in "${form}". Did you mean ${options}?`
          : $t`The markers in "${form}" can't be used this way.`;
        return {message, severity: 'error'};
      }
      case 'mismatch': {
        const label = morphTypeName(entry.morphType);
        const expected = morphTypes.decorate(stored, entry.morphType) ?? stored;
        return {message: $t`For morph type ${label}, type "${expected}".`, severity: 'error'};
      }
      case 'incompleteCircumfix':
        return {message: $t`A circumfix is two parts with their markers and a space between them, like "a- -b".`, severity: 'error'};
      case 'leftoverMarker':
        return {message: $t`"${form}" will be saved as "${stored}". Is there an extra "${problem.marker}"?`, severity: 'warning'};
    }
  }
  const lexemeFormNotes = $derived(Object.fromEntries(Object.entries(morphType.shownProblems)
    .map(([wsId, problem]) => [wsId, toNote(wsId, problem)])));

  const storedEntry = $derived({...entry, lexemeForm: morphType.storedLexemeForm});

  async function createEntry(e: Event, startAnother = false) {
    e.preventDefault();
    e.stopPropagation();
    // we might already be creating something
    if (loading) return;
    if (!requester) throw new Error('No requester');
    const {resolve} = requester;

    const focused = document.activeElement as HTMLElement | null;
    let refused = false;
    loading = true;
    try {
      await editor?.commit(); // takes the focus
      await addMainPublicationPromise; // make sure the main publication landed before we snapshot the entry
      if (!morphTypes.current.length) await morphTypes.refetch(); // markers can't be checked without them
      entry.senses = sense ? [sense] : [];
      // Stop once to show what the pause would have (a warning, or the picker in Lite)
      if (await morphType.settle() && !morphType.blocked) return;
      refused = !validateEntry();
      if (refused) return;

      const entrySnapshot = $state.snapshot(storedEntry);
      // The dialog pre-populates publishIn (main publication + any active filter), so always create the entry as-is.
      creating.add(entrySnapshot.id);
      storeDraft(drafts.get(entrySnapshot.id)?.sent); // until it's there
      if (startAnother) {
        void saveAndStartAnother(entrySnapshot).catch(showConnectionLost);
        return;
      }
      await save(entrySnapshot);
      const added = saveTypedSince(entrySnapshot);
      drafts.delete(entrySnapshot.id);
      if (entry.id !== entrySnapshot.id) return; // closed meanwhile
      if (opensEntry) dialogsService.addedEntryId = added.id;
      resolve(added);
      requester = undefined;
      open = false;
    } catch (error) {
      showConnectionLost(error);
    } finally {
      loading = false;
      if (open) {
        await tick(); // a button can't have the focus while it is loading
        const invalid = refused && dialogContent?.querySelector<HTMLElement>('[aria-invalid="true"]');
        const active = document.activeElement;
        if (invalid) invalid.focus();
        else if (!active || active === document.body || active === dialogContent) focused?.focus();
      }
    }
  }

  function showConnectionLost(error: unknown) {
    if (!(error instanceof ConnectionLostError)) throw error;
    errors = [pt($t`The entry may not have been added. Try again when the connection is back.`, $t`The word may not have been added. Try again when the connection is back.`, viewService.currentView)];
  }

  /** One save after the other, so that the words keep their order */
  let saves: Promise<unknown> = Promise.resolve();
  function save(newEntry: IEntry): Promise<void> {
    const saved = saves.then(() => saveHandler.handleSave(() => unlessConnectionLost(() => createOrUpdate(newEntry))))
      .finally(() => creating.delete(newEntry.id));
    saves = saved.catch(() => undefined);
    return saved;
  }

  /** What was typed while the word was being added, also if the dialog was closed after that */
  function saveTypedSince(added: IEntry): IEntry {
    if (entry.id === added.id) {
      editor?.commitFields();
      storeDraft(added);
    }
    const draft = drafts.get(added.id);
    if (!draft) return added; // discarded
    const typed = {...draft.entry, lexemeForm: morphType.toStored(draft.entry), senses: draft.sense ? [draft.sense] : []};
    if (!hasHeadword(typed)) { // a word can't do without
      const {lexemeForm, citationForm, morphType} = added;
      Object.assign(typed, {lexemeForm, citationForm, morphType});
    }
    autosave.save(added, typed, {onlyIfUnchanged: true});
    return typed;
  }

  async function createOrUpdate(newEntry: IEntry): Promise<void> {
    const sent = drafts.get(newEntry.id)?.sent;
    if (sent && (await api.getEntriesByIds([newEntry.id])).length) {
      if (!same(sent, newEntry)) autosave.save(sent, newEntry, {onlyIfUnchanged: true});
      return;
    }
    const draft = drafts.get(newEntry.id);
    if (draft) drafts.set(newEntry.id, {...draft, sent: newEntry});
    await api.createEntry(newEntry, createEntryOptions.asIs);
  }

  /** Empties the form at once, so that nothing typed while the word is being saved is lost. */
  async function saveAndStartAnother(newEntry: IEntry) {
    const saving = save(newEntry);
    const {lexemeForm: _, ...template} = requested.entry;
    requested = {...requested, entry: template};
    startNew();
    void tick().then(() => focusFirstField());
    try {
      await saving;
      drafts.delete(newEntry.id);
      lastAdded = newEntry;
    } catch (error) {
      const unsaved = drafts.get(newEntry.id);
      if (open && unsaved) {
        editor?.commitFields();
        if (hasTyped()) offered = unsaved;
        else continueDraft(unsaved);
      }
      throw error;
    }
  }

  /** The words that are being added, or whose meaning is, also after the dialog closed */
  const creating = new Set<string>(); // eslint-disable-line svelte/prefer-svelte-reactivity -- only read on opening

  /** Instead of creating a second word */
  async function addMeaningTo(target: IEntry): Promise<void> {
    const request = requester;
    if (loading || !request) return;
    const {id} = entry;
    loading = true;
    errors = [];
    try {
      await editor?.commit();
      if (!sense || !writingSystemService.hasGlossOrDef(sense)) {
        if (!sense) addSense();
        await tick();
        // the view can hide one of them
        [...dialogContent?.querySelectorAll<HTMLElement>(':is([data-field-id="gloss"], [data-field-id="definition"]) :is(input, [contenteditable="true"])') ?? []]
          .find(input => input.checkVisibility())?.focus();
        return;
      }
      if (drafts.get(id)?.sent && (await unlessConnectionLost(() => api.getEntriesByIds([id]))).length) {
        errors = [pt($t`Your new entry was already added the first time, so nothing was added to ${labels.word(target)}. Choose "Add entry" to open it.`,
          $t`Your new word was already added the first time, so nothing was added to ${labels.word(target)}. Choose "Add word" to open it.`, viewService.currentView)];
        return;
      }
      const typed = $state.snapshot(sense);
      const typedForm = writingSystemService.first(entry.lexemeForm) || writingSystemService.first(entry.citationForm);
      const noteSentMeaning = (sentMeaning: SentMeaning) => {
        const draft = drafts.get(id);
        if (draft) drafts.set(id, {...draft, sentMeaning});
      };
      storeDraft(drafts.get(id)?.sent); // until it's there
      creating.add(id);
      const result = await unlessConnectionLost(() => addedMeanings.add(target, typed, {sent: drafts.get(id)?.sentMeaning, onSending: noteSentMeaning}));
      if ('gone' in result) {
        if (requester === request) errors = [goneMessage(result.mergedInto)];
        else AppNotification.display(goneMessage(result.mergedInto), {type: 'warning', // closed meanwhile, and what was typed with it
          description: [typedForm, writingSystemService.firstGloss(typed) || writingSystemService.firstDef(typed)].filter(Boolean).join(': ')});
        return;
      }
      if ('elsewhere' in result) {
        offerToUndoMeaning(result.entry, result.sense);
        if (requester !== request) return;
        errors = [pt(
          $t`Nothing was added to ${labels.word(target)}, because the first try did add the sense to ${labels.word(result.entry)}.`,
          $t`Nothing was added to ${labels.word(target)}, because the first try did add the meaning to ${labels.word(result.entry)}.`, viewService.currentView)];
        return;
      }
      offerToUndoMeaning(result.entry, saveMeaningTypedSince(id, typed, result));
      drafts.delete(id);
      if (requester !== request) return; // closed meanwhile
      addedMeanings.toShow = {entryId: result.entry.id, senseId: result.sense.id};
      if (opensEntry) dialogsService.addedEntryId = result.entry.id;
      request.resolve(result.entry);
      requester = undefined;
      open = false;
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      if (requester === request) errors = [pt($t`The sense may not have been added. Try again when the connection is back.`, $t`The meaning may not have been added. Try again when the connection is back.`, viewService.currentView)];
    } finally {
      creating.delete(id);
      loading = false;
    }
  }

  /** What was typed while the meaning was being added, also if the dialog was closed after that */
  function saveMeaningTypedSince(draftId: string, sent: ISense, {entry: target, sense: added}: {entry: IEntry, sense: ISense}): ISense {
    if (entry.id === draftId) {
      editor?.commitFields();
      storeDraft(drafts.get(draftId)?.sent);
    }
    const typed = drafts.get(draftId)?.sense;
    if (!typed || same(sent, typed) || !writingSystemService.hasGlossOrDef(typed)) return added; // discarded, unchanged or emptied
    const {id, entryId, exampleSentences} = added;
    const [before, after] = [sent, typed].map(meaning => ({...meaning, id, entryId, exampleSentences}));
    const withMeaning = (meaning: ISense) => ({...target, senses: target.senses.map(other => other.id === id ? meaning : other)});
    // Compared with what was sent, not with what is stored: somebody else may have changed that since
    autosave.save(withMeaning(before), withMeaning(after), {onlyIfUnchanged: true});
    return mergeEdit<ISense>(before, after, added).merged;
  }

  function headwordOf(newEntry: IEntry): string {
    return writingSystemService.viewBestHeadword(newEntry, viewService.currentView) || unwrittenName(newEntry, writingSystemService.vernacular);
  }

  function draftName({entry, sense}: Draft): string {
    return writingSystemService.viewBestHeadword(entry, viewService.currentView)
      || (sense && writingSystemService.viewFirstGlossOrDef(sense, viewService.currentView))
      || unwrittenName({...entry, senses: sense ? [sense] : []}, writingSystemService.vernacular);
  }

  /** Someone who goes to another word doesn't want to end up at the last one that was added. */
  function closeForAnotherEntry() {
    lastAdded = undefined;
    close();
  }

  function goneMessage(mergedInto?: IEntry): string {
    return mergedInto
      ? pt($t`Nothing was added, because that entry was just merged into ${labels.word(mergedInto)}.`, $t`Nothing was added, because that word was just merged into ${labels.word(mergedInto)}.`, viewService.currentView)
      : pt($t`Nothing was added, because that entry was just deleted.`, $t`Nothing was added, because that word was just deleted.`, viewService.currentView);
  }

  function offerToUndoMeaning(target: IEntry, added: ISense): void {
    const view = viewService.currentView;
    const word = labels.word(target);
    const {analysisNoAudio} = writingSystemService;
    const meaning = writingSystemService.first(added.gloss, analysisNoAudio) || writingSystemService.first(added.definition, analysisNoAudio);
    const message = meaning
      ? pt($t`Added "${meaning}" as a new sense of ${word}`, $t`Added "${meaning}" as a new meaning of ${word}`, view)
      : pt($t`Added a new sense to ${word}`, $t`Added a new meaning to ${word}`, view);
    addedMeanings.offerUndo(message, target.id, added, () => dialogsService.promptDelete(
      pt($t`sense`, $t`meaning`, view), meaning, {details: $t`It was changed or linked to since you added it.`}));
  }

  /** Only an audio lexeme form or citation form is enough */
  function hasHeadword({lexemeForm, citationForm}: IEntry): boolean {
    return !!(writingSystemService.first(lexemeForm) ?? writingSystemService.first(citationForm));
  }

  let errors: string[] = $state([]);
  function validateEntry(): boolean {
    errors = [];
    if (morphType.blocked) return false; // shown under the lexeme form
    if (!hasHeadword(storedEntry)) {
      const [headwordField, ...others] = (['lexemeForm', 'citationForm'] as const).filter(id => fields.includes(id));
      const label = pt($tvt(entityConfig.entry[headwordField].label), viewService.currentView);
      errors.push(others.length
        ? pt($t`Lexeme form or Citation form is required`, $t`Word or Display as is required`, viewService.currentView)
        : $t`${label} is required`);
    }
    return errors.length === 0;
  }

  // Few words need a citation form while they are being added, and above the meaning it is a Tab stop for every language between the word and its gloss
  const citationFormBelow = $derived(fields.includes('lexemeForm') && fields.includes('citationForm'));
  const showSense = $derived(view.senseFields.some(({fieldId}) => fields.includes(fieldId)));
  // The searched text's writing system shows too, even if the view hides it
  const lexemeFormWs = $derived(writingSystemService.filterWs(writingSystemService.vernacular, view.vernacular
    && [...view.vernacular, ...Object.keys(entryTemplate?.lexemeForm ?? {}).map(wsId => ({wsId}))]));
  /** The dialog shows an unfinished word from before */
  let continuing = $state(false);
  /** An unfinished word from before that isn't what the user asked for now */
  let offered = $state.raw<Draft>();
  let publishInIsFromTemplate = $state<boolean>();
  $effect(() => {
    if (publishInIsFromTemplate !== false) { // never overwrite once set to false
      publishInIsFromTemplate = Boolean(entryTemplate?.publishIn?.length &&
        entryTemplate.publishIn.some(p => entry?.publishIn?.some(_p => _p.id === p.id)));
    }
  });
  let partOfSpeechIsFromTemplate = $state<boolean>();
  $effect(() => {
    if (partOfSpeechIsFromTemplate !== false) { // never overwrite once set to false
      partOfSpeechIsFromTemplate = Boolean(senseTemplate?.partOfSpeech?.id && senseTemplate.partOfSpeech.id === sense?.partOfSpeech?.id);
    }
  });
  let semanticDomainIsFromTemplate = $state<boolean>();
  $effect(() => {
    if (semanticDomainIsFromTemplate !== false) { // never overwrite once set to false
      semanticDomainIsFromTemplate = Boolean(senseTemplate?.semanticDomains?.length &&
        senseTemplate.semanticDomains.some(sd => sense?.semanticDomains?.some(_sd => _sd.id === sd.id)));
    }
  });

  function openWithValue(newEntry: Partial<IEntry>, newSense?: Request['sense'], options?: NewEntryOptions): Promise<IEntry | undefined> {
    return new Promise<IEntry | undefined>((resolve) => {
      if (requester) requester.resolve(undefined);
      requester = { resolve };

      allowAnother = !!options?.allowAnother;
      opensEntry = !!options?.opensEntry;
      dialogsService.addedEntryId = undefined;
      lastAdded = undefined;
      const unfinished = drafts.newestFirst.filter(draft => !creating.has(draft.entry.id));
      const {lexemeForm} = newEntry;
      const wanted = lexemeForm
        ? unfinished.find(({entry, request}) => same(lexemeForm, request.entry.lexemeForm) || same(lexemeForm, entry.lexemeForm))
        : unfinished[0];
      requested = {entry: newEntry, sense: newSense};
      if (wanted) continueDraft(wanted);
      else startNew(unfinished[0]);
      open = true;
    });
  }

  let requested: Request = {entry: {}};

  function startNew(otherDraft?: Draft) {
    view = viewService.currentView;
    request = requested;
    offered = otherDraft;
    continuing = false;
    const tmpEntry = defaultEntry();
    publishInIsFromTemplate = undefined;
    entry = {...tmpEntry, ...request.entry, senses: [], id: tmpEntry.id};
    morphType.reset();
    hasMainPublication = false;
    addMainPublicationPromise = addMainPublication(entry.id);
    if (showSense) addSense();
    else sense = undefined;
    errors = [];
  }

  function continueDraft(draft: Draft) {
    view = draft.view;
    request = draft.request;
    offered = undefined;
    continuing = true;
    publishInIsFromTemplate = partOfSpeechIsFromTemplate = semanticDomainIsFromTemplate = false;
    // Another id until it was sent: a window opened from this one has a copy, and may have added that
    const id = draft.sent ? draft.entry.id : randomId();
    // defaultEntry: an older version stored it without the fields that are new since
    entry = {...defaultEntry(), ...structuredClone(draft.entry), id};
    sense = draft.sense && {...structuredClone(draft.sense), id: draft.sent ? draft.sense.id : randomId(), entryId: id};
    hasMainPublication = draft.hasMainPublication;
    addMainPublicationPromise = hasMainPublication ? undefined : addMainPublication(entry.id);
    morphType.reset(draft.pickedMorphType);
    errors = [];
    drafts.delete(draft.entry.id);
    storeDraft(draft.sent, draft.sentMeaning);
  }

  /** Not the notice above it: Enter there would throw the draft away. */
  function focusFirstField(event?: Event) {
    // the view's hidden fields are in the page too
    const field = [...dialogContent?.querySelectorAll<HTMLElement>('[data-field-id] input') ?? []].find(input => input.checkVisibility());
    if (!field) return;
    event?.preventDefault();
    field.focus();
  }

  function hasTyped(): boolean {
    const typed = {...$state.snapshot(entry), senses: sense ? [$state.snapshot(sense)] : []};
    return changedTexts({...defaultEntry(), ...request.entry, morphType: entry.morphType}, typed).length > 0;
  }

  function keepDraft() {
    if (!open) return;
    editor?.commitFields();
    const sent = drafts.get(entry.id)?.sent;
    if (sent || hasTyped()) storeDraft(sent);
    else drafts.delete(entry.id);
  }

  function storeDraft(sent?: IEntry, sentMeaning = drafts.get(entry.id)?.sentMeaning) {
    drafts.set(entry.id, {
      entry: {...$state.snapshot(entry), senses: []},
      sense: $state.snapshot(sense),
      request: $state.snapshot(request),
      view,
      pickedMorphType: morphType.picked,
      hasMainPublication,
      sent,
      sentMeaning,
    });
  }
  useIdleService().onLeaving(keepDraft);

  function close() {
    keepDraft();
    if (opensEntry) dialogsService.addedEntryId = lastAdded?.id;
    open = false;
  }

  function discard() {
    drafts.delete(entry.id);
    open = false;
  }

  // Add the project's main publication to a new entry; the user can remove it when the publish-in field is shown.
  // Gate on `loaded`, not on reading `mainPublication`: reading it lazily kicks off a second getPublications fetch,
  // and that superseded fetch resolves with stale empty data — so the main publication would silently never be added.
  async function addMainPublication(entryId: string) {
    if (!publicationService.loaded) await publicationService.refetch();
    const main = publicationService.mainPublication;
    if (entry.id !== entryId) return; // dialog moved on while we awaited
    hasMainPublication = true;
    if (!main) return;
    if (!entry.publishIn.some(p => p.id === main.id)) {
      entry.publishIn = [...entry.publishIn, main];
    }
  }

  function addSense() {
      partOfSpeechIsFromTemplate = undefined;
      semanticDomainIsFromTemplate = undefined;
      const tmpSense = defaultSense(entry.id);
      const semanticDomains = [...senseTemplate?.semanticDomains ?? []];
      sense = {...tmpSense, ...senseTemplate, semanticDomains, id: tmpSense.id, entryId: entry.id};
      entry.senses = [sense];
  }

  /** The button that was pressed is gone, so the focus needs a new place. */
  async function focusSense(selector: string) {
    await tick();
    [...dialogContent?.querySelectorAll<HTMLElement>(selector) ?? []].find(element => element.getClientRects().length)?.focus();
  }

  function onSenseRemoved() {
    sense = undefined;
    void focusSense('[data-no-sense] button');
  }

  function onSenseAdded() {
    addSense();
    void focusSense('[data-new-sense] [data-field-id] :is(input, button, [contenteditable="true"])');
  }

  function onClosing() {
    if (requester) {
      requester.resolve(lastAdded);
      requester = undefined;
    }
    entry = defaultEntry();
    addMainPublicationPromise = undefined;
  }

  // Everywhere in the dialog: after picking a part of speech, the focus is on its picker. Hence also before the picker sees it.
  function handleKeydownCapture(event: KeyboardEvent) {
    if (!allowAnother || event.key !== 'Enter' || !hasPrimaryModifier(event) || isComposing(event)) return;
    if (event.repeat) event.preventDefault();
    else void createEntry(event, true);
  }

  function handleKeydown(event: KeyboardEvent) {
    if (isSubmitEnter(event)) void createEntry(event);
  }
</script>

{#if open}
{#snippet fromActiveFilter()}
  <span class="text-sm text-primary/85 mt-0.5 inline-flex items-center gap-1">
    {$t`From active filter`}
    <Icon icon="i-mdi-filter-outline" class="size-4" />
  </span>
{/snippet}

{#snippet publishInNote()}
  {#if publishInIsFromTemplate}{@render fromActiveFilter()}{/if}
{/snippet}

<Dialog.Root bind:open={() => open, (value) => { if (!value) close(); }}>
  <!-- Fixed width (not min/max): the duplicate check adds and reshapes content while the
    dialog is open, and a content-sized dialog jumps around with every keystroke -->
  <Dialog.DialogContent bind:ref={dialogContent} onkeydown={handleKeydown} onkeydowncapture={handleKeydownCapture} onOpenAutoFocus={focusFirstField}
    onCloseAutoFocus={(event) => { if (dialogsService.addedEntryId) event.preventDefault(); }}
    class="grid-rows-[auto_1fr] sm:min-h-[min(calc(100%-16px),30rem)] sm:w-[min(calc(100%-32px),50rem)] max-md:px-2">
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{pt($t`New entry`, $t`New word`, viewService.currentView)}</Dialog.DialogTitle>
    </Dialog.DialogHeader>
    <!-- min-w-0: as a grid item this div defaults to min-width:auto, letting long duplicate
      headword lists widen the dialog instead of truncating.
      Only this div scrolls, so the buttons stay in reach; -m-1 p-1 keeps it from clipping focus rings -->
    <div class="min-w-0 min-h-0 overflow-y-auto -m-1 p-1">
      {#if continuing}
        <div role="status" class="mb-2 flex items-center justify-between gap-2 text-sm text-muted-foreground">
          {pt($t`Continuing your unfinished entry.`, $t`Continuing your unfinished word.`, viewService.currentView)}
          <Button variant="outline" size="xs" onclick={() => { drafts.delete(entry.id); startNew(); focusFirstField(); }}>{$t`Discard and start new`}</Button>
        </div>
      {:else if offered}
        {@const draft = offered}
        {@const headword = draftName(draft)}
        <div role="status" class="mb-2 flex items-center justify-between gap-2 text-sm text-muted-foreground">
          <span class="truncate">{pt($t`Unfinished entry: ${headword}`, $t`Unfinished word: ${headword}`, viewService.currentView)}</span>
          <Button variant="outline" size="xs" onclick={() => { keepDraft(); continueDraft(draft); focusFirstField(); }}>{$t`Continue`}</Button>
        </div>
      {/if}
      <span class="sr-only" aria-live="polite">{morphTypeAnnouncement}</span>
      {#if allowAnother}
        <p aria-live="polite" class="text-sm text-muted-foreground">
          {#if lastAdded}{$t`Added "${headwordOf(lastAdded)}"`}{/if}
        </p>
      {/if}
      <OverrideFields shownFields={[...fields.filter(id => id !== 'citationForm' || !citationFormBelow), ...(morphType.showPicker ? ['morphType'] as const : [])]}
        overrides={{vernacular: view.vernacular, analysis: view.analysis}}>
        <Editor.Root bind:this={editor}>
          <Editor.Grid>
            <EntryEditorPrimitive bind:entry autofocus modalMode newEntry citationFormElsewhere={citationFormBelow} {lexemeFormNotes} {lexemeFormWs}
              onchange={onEntryFieldChanged}
              publishInDescription={entryTemplate?.publishIn?.length ? publishInNote : undefined} />
            {#if sense}
              <Editor.SubGrid data-new-sense>
                <ObjectHeader type="sense" />
                <SenseEditorPrimitive bind:sense
                  partOfSpeechDescription={partOfSpeechIsFromTemplate ? fromActiveFilter : undefined}
                  semanticDomainsDescription={semanticDomainIsFromTemplate ? fromActiveFilter : undefined} />
                <!-- Below the fields, so that it isn't a Tab stop between the word and its gloss -->
                <div class="col-span-full flex justify-end">
                  <Button onclick={onSenseRemoved} size="xs" variant="ghost" icon="i-mdi-trash-can">
                    {pt($t`Remove sense`, $t`Remove meaning`, viewService.currentView)}
                  </Button>
                </div>
              </Editor.SubGrid>
            {:else if showSense}
              <div class="col-span-full flex justify-end" data-no-sense>
                <AddSenseButton onclick={onSenseAdded} />
              </div>
            {/if}
            {#if citationFormBelow}
              <Editor.SubGrid style="grid-template-areas: 'citationForm citationForm citationForm'">
                <CitationFormField bind:value={entry.citationForm} onchange={() => onEntryFieldChanged(entry, 'citationForm')} />
              </Editor.SubGrid>
            {/if}
          </Editor.Grid>
        </Editor.Root>
      </OverrideFields>
      <DuplicateCheckSection entry={storedEntry} {sense}
        onNavigateToEntry={closeForAnotherEntry}
        onAddMeaning={features.write && fields.some(id => id === 'gloss' || id === 'definition') ? addMeaningTo : undefined} busy={loading} />
    </div>
    <SpecialLetterRow />
    {#if errors.length}
      <div class="text-end space-y-2" role="alert">
        {#each errors as error (error)}
          <p class="text-destructive">{error}</p>
        {/each}
      </div>
    {/if}
    <Dialog.DialogFooter>
      <Button onclick={lastAdded ? close : discard} variant="secondary">{lastAdded ? $t`Close` : $t`Cancel`}</Button>
      {#if allowAnother}
        <Button onclick={e => createEntry(e, true)} variant="secondary" disabled={loading}
          aria-keyshortcuts="Control+Enter Meta+Enter" title={platform.features.hasHardwareKeyboard ? primaryShortcut('Enter') : undefined}>
          {$t`Add and start another`}
        </Button>
      {/if}
      <Button onclick={e => createEntry(e)} {loading}>
        {pt($t`Add entry`, $t`Add word`, viewService.currentView)}
      </Button>
    </Dialog.DialogFooter>
  </Dialog.DialogContent>
</Dialog.Root>
{/if}
