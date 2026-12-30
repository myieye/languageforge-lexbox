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
  import {ViewBase, type IEntry, type ISense, type MorphTypeKind} from '$lib/dotnet-types';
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
  import {isSubmitEnter} from '$lib/utils/submit-on-enter';
  import {pt} from '$lib/views/view-text';
  import * as Editor from '$lib/components/editor';
  import Icon from '$lib/components/ui/icon/icon.svelte';
  import DuplicateCheckSection from './duplicate-check/DuplicateCheckSection.svelte';
  import EntryEditorPrimitive from './object-editors/EntryEditorPrimitive.svelte';
  import ObjectHeader from './object-editors/ObjectHeader.svelte';
  import SenseEditorPrimitive from './object-editors/SenseEditorPrimitive.svelte';
  import AddSenseButton from './object-editors/AddSenseButton.svelte';
  import type {WsInputNote} from '$lib/components/field-editors';
  import type {EntryFieldId} from '$lib/views/entity-config';
  import {morphTypeLabel, useMorphTypesService} from '$project/data/morph-types.svelte';
  import type {LexemeFormProblem} from '$project/data/morph-type-markers';
  import {NewEntryMorphType} from './new-entry-morph-type.svelte';
  import {useDrafts} from './drafts.svelte';
  import {useEntryAutosave} from './entry-autosave.svelte';
  import {changedTexts, same} from './merge-edit';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';

  type Request = {entry: Partial<IEntry>, sense?: Partial<Omit<ISense, 'partOfSpeechId'>>};
  type Draft = {
    entry: IEntry,
    sense?: ISense,
    /** What the dialog was opened with */
    request: Request,
    pickedMorphType?: MorphTypeKind,
    hasMainPublication: boolean,
    /** What was sent to be added, if there was no answer yet: it may have been added. */
    sent?: IEntry,
  };

  let open = $state(false);
  useBackHandler({addToStack: () => open, onBack: close, key: 'new-entry-dialog'});
  let loading = $state(false);

  let entry = $state(defaultEntry());
  let sense = $state<ISense | undefined>(untrack(() => defaultSense(entry.id)));

  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const publicationService = usePublications();
  const dialogsService = useDialogsService();
  const morphTypes = useMorphTypesService();
  dialogsService.invokeNewEntryDialog = openWithValue;
  const api = useMiniLcmApi();
  const saveHandler = useSaveHandler();
  const autosave = useEntryAutosave();
  const drafts = useDrafts<Draft>('new-entry');
  let requester: {
    resolve: (entry: IEntry | undefined) => void
  } | undefined;
  let opensEntry = false;
  let hasMainPublication = false;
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
    alwaysShowPicker: () => viewService.currentView.base === ViewBase.FieldWorks,
    morphTypes,
  });

  function morphTypeName(kind: MorphTypeKind): string {
    const type = morphTypes.byKind(kind);
    return type ? morphTypeLabel(type, writingSystemService) : kind;
  }
  const morphTypeAnnouncement = $derived(morphType.announced ? $t`Morph type: ${morphTypeName(morphType.announced)}` : '');

  function onEntryFieldChanged(_entry: IEntry, field: EntryFieldId) {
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
    const {resolve} = requester;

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
      creatingId = entrySnapshot.id;
      await saveHandler.handleSave(() => unlessConnectionLost(() => createOrUpdate(entrySnapshot)));
      const added = saveTypedSince(entrySnapshot);
      drafts.delete(entrySnapshot.id);
      if (entry.id !== entrySnapshot.id) return; // closed meanwhile
      if (opensEntry) dialogsService.addedEntryId = added.id;
      resolve(added);
      requester = undefined;
      open = false;
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      errors = [pt($t`The entry may not have been added. Try again when the connection is back.`, $t`The word may not have been added. Try again when the connection is back.`, viewService.currentView)];
    } finally {
      creatingId = undefined;
      loading = false;
    }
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
    storeDraft(newEntry);
    await api.createEntry(newEntry, createEntryOptions.asIs);
  }

  /** The word that is being added, also after the dialog closed */
  let creatingId: string | undefined;

  /** Only an audio lexeme form or citation form is enough */
  function hasHeadword({lexemeForm, citationForm}: IEntry): boolean {
    return !!(writingSystemService.first(lexemeForm) ?? writingSystemService.first(citationForm));
  }

  let errors: string[] = $state([]);
  function validateEntry(): boolean {
    errors = [];
    if (morphType.blocked) return false; // shown under the lexeme form
    if (!hasHeadword(storedEntry)) {
      errors.push(pt($t`Lexeme form or Citation form is required`, $t`Word or Display as is required`, viewService.currentView));
    }
    return errors.length === 0;
  }

  let request = $state.raw<Request>({entry: {}});
  const entryTemplate = $derived(request.entry);
  const senseTemplate = $derived(request.sense);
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
      opensEntry = !!options?.opensEntry;
      dialogsService.addedEntryId = undefined;

      const unfinished = drafts.newestFirst.filter(draft => draft.entry.id !== creatingId);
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
    request = requested;
    offered = otherDraft;
    continuing = false;
    const tmpEntry = defaultEntry();
    publishInIsFromTemplate = undefined;
    entry = {...tmpEntry, ...request.entry, senses: [], id: tmpEntry.id};
    morphType.reset();
    hasMainPublication = false;
    addMainPublicationPromise = addMainPublication(entry.id);
    addSense();
    errors = [];
  }

  function continueDraft(draft: Draft) {
    request = draft.request;
    offered = undefined;
    continuing = true;
    publishInIsFromTemplate = partOfSpeechIsFromTemplate = semanticDomainIsFromTemplate = false;
    // Another id until it was sent: a window opened from this one has a copy, and may have added that
    const id = draft.sent ? draft.entry.id : randomId();
    entry = {...structuredClone(draft.entry), id};
    sense = draft.sense && {...structuredClone(draft.sense), id: draft.sent ? draft.sense.id : randomId(), entryId: id};
    hasMainPublication = draft.hasMainPublication;
    addMainPublicationPromise = hasMainPublication ? undefined : addMainPublication(entry.id);
    morphType.reset(draft.pickedMorphType);
    errors = [];
    drafts.delete(draft.entry.id);
    storeDraft(draft.sent);
  }

  /** Not the notice above it: Enter there would throw the draft away. */
  function focusFirstField(event?: Event) {
    const field = dialogContent?.querySelector<HTMLElement>('[data-field-id] input');
    if (!field) return;
    event?.preventDefault();
    field.focus();
  }

  function keepDraft() {
    if (!open) return;
    editor?.commitFields();
    const typed = {...$state.snapshot(entry), senses: sense ? [$state.snapshot(sense)] : []};
    const sent = drafts.get(entry.id)?.sent;
    if (sent || changedTexts({...defaultEntry(), ...request.entry, morphType: entry.morphType}, typed).length) storeDraft(sent);
    else drafts.delete(entry.id);
  }

  function storeDraft(sent?: IEntry) {
    drafts.set(entry.id, {
      entry: {...$state.snapshot(entry), senses: []},
      sense: $state.snapshot(sense),
      request: $state.snapshot(request),
      pickedMorphType: morphType.picked,
      hasMainPublication,
      sent,
    });
  }
  useIdleService().onLeaving(keepDraft);

  function close() {
    keepDraft();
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

<Dialog.Root bind:open={() => open, (value) => { if (!value) close(); }}>
  <!-- Fixed width (not min/max): the duplicate check adds and reshapes content while the
    dialog is open, and a content-sized dialog jumps around with every keystroke -->
  <Dialog.DialogContent bind:ref={dialogContent} onkeydown={handleKeydown} onOpenAutoFocus={focusFirstField}
    onCloseAutoFocus={(event) => { if (dialogsService.addedEntryId) event.preventDefault(); }}
    class="sm:min-h-[min(calc(100%-16px),30rem)] sm:w-[min(calc(100%-32px),50rem)] max-md:px-2">
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{pt($t`New Entry`, $t`New Word`, viewService.currentView)}</Dialog.DialogTitle>
    </Dialog.DialogHeader>
    <!-- min-w-0: as a grid item this div defaults to min-width:auto, letting long duplicate
      headword lists widen the dialog instead of truncating -->
    <div class="min-w-0">
      {#if continuing}
        <div role="status" class="mb-2 flex items-center justify-between gap-2 text-sm text-muted-foreground">
          {pt($t`Continuing your unfinished entry.`, $t`Continuing your unfinished word.`, viewService.currentView)}
          <Button variant="outline" size="xs" onclick={() => { drafts.delete(entry.id); startNew(); focusFirstField(); }}>{$t`Start new`}</Button>
        </div>
      {:else if offered}
        {@const draft = offered}
        {@const headword = writingSystemService.viewBestHeadword(draft.entry, viewService.currentView)}
        <div role="status" class="mb-2 flex items-center justify-between gap-2 text-sm text-muted-foreground">
          <span class="truncate">{pt($t`Unfinished entry: ${headword}`, $t`Unfinished word: ${headword}`, viewService.currentView)}</span>
          <Button variant="outline" size="xs" onclick={() => { keepDraft(); continueDraft(draft); focusFirstField(); }}>{$t`Continue`}</Button>
        </div>
      {/if}
      <span class="sr-only" aria-live="polite">{morphTypeAnnouncement}</span>
      <OverrideFields shownFields={[
        'lexemeForm', 'citationForm',
        ...(morphType.showPicker ? ['morphType'] as const : []),
        'gloss', 'definition', 'partOfSpeechId',
        /* only show semantic domains and publications if the "template" set it */
        ...(entryTemplate?.publishIn?.length ? ['publishIn'] as const : []),
        ...(senseTemplate?.semanticDomains?.length ? ['semanticDomains'] as const : [])
        ]}>
        <Editor.Root bind:this={editor}>
          <Editor.Grid>
            <EntryEditorPrimitive bind:entry autofocus modalMode newEntry {lexemeFormNotes}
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
            {:else}
              <div class="col-span-full flex justify-end">
                <AddSenseButton onclick={addSense} />
              </div>
            {/if}
          </Editor.Grid>
        </Editor.Root>
      </OverrideFields>
      <DuplicateCheckSection entry={storedEntry} {sense}
        onNavigateToEntry={close} />
    </div>
    {#if errors.length}
      <div class="text-end space-y-2">
        {#each errors as error (error)}
          <p class="text-destructive">{error}</p>
        {/each}
      </div>
    {/if}
    <Dialog.DialogFooter>
      <Button onclick={discard} variant="secondary">{$t`Cancel`}</Button>
      <Button onclick={e => createEntry(e)} {loading}>
        {pt($t`Create Entry`, $t`Add Word`, viewService.currentView)}
      </Button>
    </Dialog.DialogFooter>
  </Dialog.DialogContent>
</Dialog.Root>
{/if}
