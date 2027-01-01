<script lang="ts" module>
  export type EntryTemplate = Partial<Pick<IEntry, 'publishIn'>>;
  // should not include partOfSpeechId, because the editor doesn't read that it only sets it
  export type SenseTemplate = Partial<Pick<ISense, 'partOfSpeech' | 'semanticDomains'>>;
  export type NewEntryOptions = {
    /** The caller opens the new word */
    opensEntry?: boolean;
  };
</script>

<script lang="ts">
  import type {IEntry, ISense, MorphTypeKind} from '$lib/dotnet-types';
  import {createEntryOptions} from '$lib/create-entry-options';
  import {tick, untrack} from 'svelte';
  import {locale, t} from 'svelte-i18n-lingui';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {Button} from '$lib/components/ui/button';
  import * as Dialog from '$lib/components/ui/dialog';
  import {useSaveHandler} from '../services/save-event-service.svelte';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {defaultEntry, defaultSense} from '../utils';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import {useWritingSystemService, usePublications} from '$project/data';
  import {useDialogsService} from '$lib/services/dialogs-service.js';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {isSubmitEnter} from '$lib/utils/submit-on-enter';
  import {pt, tvt} from '$lib/views/view-text';
  import * as Editor from '$lib/components/editor';
  import Icon from '$lib/components/ui/icon/icon.svelte';
  import DuplicateCheckSection from './duplicate-check/DuplicateCheckSection.svelte';
  import EntryEditorPrimitive from './object-editors/EntryEditorPrimitive.svelte';
  import ObjectHeader from './object-editors/ObjectHeader.svelte';
  import SenseEditorPrimitive from './object-editors/SenseEditorPrimitive.svelte';
  import AddSenseButton from './object-editors/AddSenseButton.svelte';
  import type {WsInputNote} from '$lib/components/field-editors';
  import {entityConfig, type FieldId} from '$lib/views/entity-config';
  import {showsField} from '$lib/views/view-data';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import type {LexemeFormProblem} from '$project/data/morph-type-markers';
  import {newEntryFields} from './new-entry-fields';
  import {NewEntryMorphType} from './new-entry-morph-type.svelte';
  import {useEntryAutosave} from './entry-autosave.svelte';
  import {changedTexts, mergeEdit, same} from './merge-edit';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useAddedMeanings, type SentMeaning} from './added-meanings.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useMergeLabels} from '$lib/merge/merge-labels';
  import {useFeatures} from '$lib/services/feature-service';

  let open = $state(false);
  useBackHandler({addToStack: () => open, onBack: () => open = false, key: 'new-entry-dialog'});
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
  const features = useFeatures();
  const labels = useMergeLabels();
  const addedMeanings = useAddedMeanings();
  let requester: {
    resolve: (entry: IEntry | undefined) => void
  } | undefined;
  let opensEntry = false;
  let addMainPublicationPromise: Promise<void> | undefined;

  // Watch for changes in the open state to detect when the dialog is closed
  $effect(() => {
    if (!open) {
      onClosing();
    }
  });

  let editor = $state<Editor.Root>();
  let dialogContent = $state<HTMLElement | null>(null);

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

  async function createEntry(e: Event) {
    e.preventDefault();
    e.stopPropagation();
    // we might already be creating something
    if (loading) return;
    if (!requester) throw new Error('No requester');

    loading = true;
    try {
      await editor?.commit();
      await addMainPublicationPromise; // make sure the main publication landed before we snapshot the entry
      if (!morphTypes.current.length) await morphTypes.refetch(); // markers can't be checked without them
      entry.senses = sense ? [sense] : [];
      // Stop once to show what the pause would have (a warning, or the picker in Lite)
      if (await morphType.settle() && !morphType.blocked) return;
      if (!validateEntry()) {
        await tick();
        dialogContent?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
        return;
      }

      const entrySnapshot = $state.snapshot(storedEntry);
      // The dialog pre-populates publishIn (main publication + any active filter), so always create the entry as-is.
      await saveHandler.handleSave(() => api.createEntry(entrySnapshot, createEntryOptions.asIs));
      if (opensEntry) dialogsService.addedEntryId = entrySnapshot.id;
      requester.resolve(entrySnapshot);
      requester = undefined;
      open = false;
    } finally {
      loading = false;
    }
  }

  /** For a second try, if there was no answer to the first one */
  let sentMeaning: SentMeaning | undefined;

  /** Instead of creating a second word */
  async function addMeaningTo(target: IEntry): Promise<void> {
    const request = requester;
    if (loading || !request) return;
    loading = true;
    errors = [];
    try {
      await editor?.commit();
      if (!sense || !(writingSystemService.firstGloss(sense) || writingSystemService.firstDef(sense))) {
        if (!sense) addSense();
        await tick();
        dialogContent?.querySelector<HTMLElement>('[data-field-id="gloss"] input')?.focus();
        return;
      }
      const typed = $state.snapshot(sense);
      const typedForm = writingSystemService.first(entry.lexemeForm) || writingSystemService.first(entry.citationForm);
      const result = await addedMeanings.add(target, typed, {sent: sentMeaning, onSending: sent => {
        if (requester === request) sentMeaning = sent;
      }});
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
      if (requester === request) await editor?.commit();
      const isClosed = requester !== request;
      offerToUndoMeaning(result.entry, isClosed ? result.sense : saveMeaningTypedSince(typed, result));
      if (isClosed) return;
      addedMeanings.toShow = {entryId: result.entry.id, senseId: result.sense.id};
      if (opensEntry) dialogsService.addedEntryId = result.entry.id;
      request.resolve(result.entry);
      requester = undefined;
      open = false;
    } finally {
      loading = false;
    }
  }

  /** What was typed while the meaning was being added */
  function saveMeaningTypedSince(sent: ISense, {entry: target, sense: added}: {entry: IEntry, sense: ISense}): ISense {
    const typed = $state.snapshot(sense);
    if (!typed || same(sent, typed) || !(writingSystemService.firstGloss(typed) || writingSystemService.firstDef(typed))) return added; // removed, unchanged or emptied
    const {id, entryId, exampleSentences} = added;
    const [before, after] = [sent, typed].map(meaning => ({...meaning, id, entryId, exampleSentences}));
    const withMeaning = (meaning: ISense) => ({...target, senses: target.senses.map(other => other.id === id ? meaning : other)});
    // Compared with what was sent, not with what is stored: somebody else may have changed that since
    autosave.save(withMeaning(before), withMeaning(after));
    return mergeEdit<ISense>(before, after, added).merged;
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
      pt($t`Sense`, $t`Meaning`, view), meaning, {details: $t`It was changed or linked to since you added it.`}));
  }

  let errors: string[] = $state([]);
  function validateEntry(): boolean {
    errors = [];
    if (morphType.blocked) return false; // shown under the lexeme form
    // Allow entries with only an audio lexeme-form or citation-form to be created
    if (!(writingSystemService.first(storedEntry.lexemeForm) ?? writingSystemService.first(entry.citationForm))) {
      const [headwordField, ...others] = (['lexemeForm', 'citationForm'] as const).filter(id => fields.includes(id));
      const label = pt($tvt(entityConfig.entry[headwordField].label), viewService.currentView);
      errors.push(others.length
        ? pt($t`Lexeme form or Citation form is required`, $t`Word or Display as is required`, viewService.currentView)
        : $t`${label} is required`);
    }
    return errors.length === 0;
  }

  let entryTemplate = $state<Partial<IEntry>>();
  let senseTemplate = $state<Partial<Omit<ISense, 'partOfSpeechId'>>>();
  const fields = $derived(newEntryFields(view, entryTemplate, senseTemplate));
  const showSense = $derived(view.senseFields.some(({fieldId}) => fields.includes(fieldId)));
  // The searched text's writing system shows too, even if the view hides it
  const lexemeFormWs = $derived(writingSystemService.filterWs(writingSystemService.vernacular, view.vernacular
    && [...view.vernacular, ...Object.keys(entryTemplate?.lexemeForm ?? {}).map(wsId => ({wsId}))]));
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

  function openWithValue(newEntry: Partial<IEntry>, newSense?: Partial<Omit<ISense, 'partOfSpeechId'>>, options?: NewEntryOptions): Promise<IEntry | undefined> {
    return new Promise<IEntry | undefined>((resolve) => {
      if (requester) requester.resolve(undefined);
      requester = { resolve };
      opensEntry = !!options?.opensEntry;
      dialogsService.addedEntryId = undefined;

      view = viewService.currentView;
      entryTemplate = newEntry;
      senseTemplate = newSense;
      sentMeaning = undefined;

      const tmpEntry = defaultEntry();
      publishInIsFromTemplate = undefined;
      entry = {...tmpEntry, ...newEntry, senses: [], id: tmpEntry.id};
      morphType.reset();
      addMainPublicationPromise = addMainPublication(entry.id);
      if (showSense) addSense();
      else sense = undefined;

      errors = [];
      open = true;
    });
  }

  // Add the project's main publication to a new entry; the user can remove it when the publish-in field is shown.
  // Gate on `loaded`, not on reading `mainPublication`: reading it lazily kicks off a second getPublications fetch,
  // and that superseded fetch resolves with stale empty data — so the main publication would silently never be added.
  async function addMainPublication(entryId: string) {
    if (!publicationService.loaded) await publicationService.refetch();
    const main = publicationService.mainPublication;
    if (!main || entry.id !== entryId) return; // dialog moved on while we awaited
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

  function onClosing() {
    if (requester) {
      requester.resolve(undefined);
      requester = undefined;
    }
    entry = defaultEntry();
    addMainPublicationPromise = undefined;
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

<Dialog.Root bind:open={open}>
  <!-- Fixed width (not min/max): the duplicate check adds and reshapes content while the
    dialog is open, and a content-sized dialog jumps around with every keystroke -->
  <Dialog.DialogContent bind:ref={dialogContent} onkeydown={handleKeydown}
    onCloseAutoFocus={(event) => { if (dialogsService.addedEntryId) event.preventDefault(); }}
    class="grid-rows-[auto_1fr] sm:min-h-[min(calc(100%-16px),30rem)] sm:w-[min(calc(100%-32px),50rem)] max-md:px-2">
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{pt($t`New Entry`, $t`New Word`, viewService.currentView)}</Dialog.DialogTitle>
    </Dialog.DialogHeader>
    <!-- min-w-0: as a grid item this div defaults to min-width:auto, letting long duplicate
      headword lists widen the dialog instead of truncating.
      Only this div scrolls, so the buttons stay in reach; -m-1 p-1 keeps it from clipping focus rings -->
    <div class="min-w-0 min-h-0 overflow-y-auto -m-1 p-1">
      <span class="sr-only" aria-live="polite">{morphTypeAnnouncement}</span>
      <OverrideFields shownFields={[...fields, ...(morphType.showPicker ? ['morphType'] as const : [])]}
        overrides={{vernacular: view.vernacular, analysis: view.analysis}}>
        <Editor.Root bind:this={editor}>
          <Editor.Grid>
            <EntryEditorPrimitive bind:entry autofocus modalMode newEntry {lexemeFormNotes} {lexemeFormWs}
              onchange={onEntryFieldChanged}
              publishInDescription={entryTemplate?.publishIn?.length ? publishInNote : undefined} />
            {#if sense}
              <Editor.SubGrid>
                <ObjectHeader type="sense">
                  <Button onclick={() => sense = undefined} size="icon" variant="secondary" icon="i-mdi-trash-can" />
                </ObjectHeader>
                <SenseEditorPrimitive bind:sense
                  partOfSpeechDescription={partOfSpeechIsFromTemplate ? fromActiveFilter : undefined}
                  semanticDomainsDescription={semanticDomainIsFromTemplate ? fromActiveFilter : undefined} />
              </Editor.SubGrid>
            {:else if showSense}
              <div class="col-span-full flex justify-end">
                <AddSenseButton onclick={addSense} />
              </div>
            {/if}
          </Editor.Grid>
        </Editor.Root>
      </OverrideFields>
      <DuplicateCheckSection entry={storedEntry} {sense}
        onNavigateToEntry={() => open = false}
        onAddMeaning={features.write ? addMeaningTo : undefined} busy={loading} />
    </div>
    {#if errors.length}
      <div class="text-end space-y-2" role="alert">
        {#each errors as error (error)}
          <p class="text-destructive">{error}</p>
        {/each}
      </div>
    {/if}
    <Dialog.DialogFooter>
      <Button onclick={() => open = false} variant="secondary">{$t`Cancel`}</Button>
      <Button onclick={e => createEntry(e)} {loading}>
        {pt($t`Create Entry`, $t`Add Word`, viewService.currentView)}
      </Button>
    </Dialog.DialogFooter>
  </Dialog.DialogContent>
</Dialog.Root>
{/if}
