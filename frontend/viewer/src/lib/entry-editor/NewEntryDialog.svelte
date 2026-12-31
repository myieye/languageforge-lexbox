<script lang="ts" module>
  export type EntryTemplate = Partial<Pick<IEntry, 'publishIn'>>;
  // should not include partOfSpeechId, because the editor doesn't read that it only sets it
  export type SenseTemplate = Partial<Pick<ISense, 'partOfSpeech' | 'semanticDomains'>>;
  export type NewEntryOptions = {
    /** Offer to add one word after another. The caller gets the last one. */
    allowAnother?: boolean;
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
  import {defaultEntry, defaultSense} from '../utils';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import {useWritingSystemService, usePublications} from '$project/data';
  import {useDialogsService} from '$lib/services/dialogs-service.js';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {isComposing, isSubmitEnter} from '$lib/utils/submit-on-enter';
  import {hasPrimaryModifier, primaryShortcut} from '$lib/utils/platform';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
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

  let open = $state(false);
  useBackHandler({addToStack: () => open, onBack: () => open = false, key: 'new-entry-dialog'});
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
  const platform = usePlatformFeaturesService();
  let requester: {
    resolve: (entry: IEntry | undefined) => void
  } | undefined;
  let addMainPublicationPromise: Promise<void> | undefined;
  let allowAnother = $state(false);
  /** The last word that was added while the dialog stayed open */
  let lastAdded = $state.raw<IEntry>();
  /** Words that could not be saved after the next one was started, kept until they are, or are discarded */
  let failed = $state.raw<IEntry[]>([]);
  let nextIsBegun = false;
  /** One save after the other, so that the words keep their order */
  let saves: Promise<unknown> = Promise.resolve();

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
    nextIsBegun = true;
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
    const requesterNow = requester;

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
      if (requester !== requesterNow) return; // closed meanwhile

      const entrySnapshot = $state.snapshot(storedEntry);
      // The dialog pre-populates publishIn (main publication + any active filter), so always create the entry as-is.
      if (startAnother) {
        void saveAndStartAnother(entrySnapshot);
        return;
      }
      try {
        await save(entrySnapshot);
      } catch (error) {
        if (requester !== requesterNow) keepFailed(entrySnapshot);
        throw error;
      }
      if (requester !== requesterNow) return; // closed meanwhile, perhaps opened again
      if (allowAnother && failed.length) {
        lastAdded = entrySnapshot;
        await startNext();
        return;
      }
      requester.resolve(entrySnapshot);
      requester = undefined;
      open = false;
    } finally {
      if (!requester || requester === requesterNow) loading = false;
    }
  }

  function save(newEntry: IEntry): Promise<unknown> {
    const saved = saves.then(() => saveHandler.handleSave(() => api.createEntry(newEntry, createEntryOptions.asIs)));
    saves = saved.catch(() => undefined);
    return saved;
  }

  async function startNext() {
    const {lexemeForm: _, ...template} = entryTemplate ?? {};
    startNew(template, senseTemplate);
    await tick();
    focusFirstField();
  }

  /** Clears the form first, so that nothing typed while the word is being saved is lost. */
  async function saveAndStartAnother(newEntry: IEntry) {
    const unsaved = {entry, sense, picked: morphType.picked};
    const added = add(newEntry);
    void startNext();
    const nextId = entry.id;
    try {
      await added;
    } catch (error) {
      if (entry.id === nextId && !nextIsBegun) {
        ({entry, sense} = unsaved);
        morphType.reset(unsaved.picked);
      } else {
        keepFailed(newEntry);
      }
      throw error;
    }
  }

  async function add(newEntry: IEntry) {
    const requesterNow = requester;
    await save(newEntry);
    if (allowAnother && requester === requesterNow) lastAdded = newEntry;
  }

  /** Shows the word above the form, in a new dialog if this one was closed. */
  function keepFailed(newEntry: IEntry) {
    if (!open) void openWithValue({}, undefined, {allowAnother: true});
    failed = [...failed, newEntry];
  }

  async function retry(newEntry: IEntry) {
    if (loading) return;
    loading = true;
    try {
      await add(newEntry);
      failed = failed.filter(entry => entry !== newEntry);
      focusFirstField();
    } finally {
      loading = false;
    }
  }

  function discard(newEntry: IEntry) {
    failed = failed.filter(entry => entry !== newEntry);
    focusFirstField();
  }

  function headwordOf(newEntry: IEntry): string {
    return writingSystemService.viewBestHeadword(newEntry, viewService.currentView) || $t`Untitled`;
  }

  /** Someone who goes to another word doesn't want to end up at the last one that was added. */
  function closeForAnotherEntry() {
    lastAdded = undefined;
    open = false;
  }

  function focusFirstField() {
    dialogContent?.scrollTo({top: 0});
    dialogContent?.querySelector<HTMLElement>('[data-field-id] input')?.focus();
  }

  let errors: string[] = $state([]);
  function validateEntry(): boolean {
    errors = [];
    if (morphType.blocked) return false; // shown under the lexeme form
    // Allow entries with only an audio lexeme-form or citation-form to be created
    if (!(writingSystemService.first(storedEntry.lexemeForm) ?? writingSystemService.first(entry.citationForm))) {
      errors.push(pt($t`Lexeme form or Citation form is required`, $t`Word or Display as is required`, viewService.currentView));
    }
    return errors.length === 0;
  }

  let entryTemplate = $state<Partial<IEntry>>();
  let senseTemplate = $state<Partial<Omit<ISense, 'partOfSpeechId'>>>();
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

      allowAnother = !!options?.allowAnother;
      lastAdded = undefined;
      startNew(newEntry, newSense);
      open = true;
    });
  }

  function startNew(newEntry: Partial<IEntry>, newSense?: Partial<Omit<ISense, 'partOfSpeechId'>>) {
    entryTemplate = newEntry;
    senseTemplate = newSense;
    nextIsBegun = false;

    const tmpEntry = defaultEntry();
    publishInIsFromTemplate = undefined;
    entry = {...tmpEntry, ...newEntry, senses: [], id: tmpEntry.id};
    morphType.reset();
    addMainPublicationPromise = addMainPublication(entry.id);
    addSense();

    errors = [];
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
      requester.resolve(lastAdded);
      requester = undefined;
    }
    loading = false;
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

<Dialog.Root bind:open={open}>
  <!-- Fixed width (not min/max): the duplicate check adds and reshapes content while the
    dialog is open, and a content-sized dialog jumps around with every keystroke -->
  <Dialog.DialogContent bind:ref={dialogContent} onkeydown={handleKeydown} onkeydowncapture={handleKeydownCapture} oninput={() => nextIsBegun = true}
    class="sm:min-h-[min(calc(100%-16px),30rem)] sm:w-[min(calc(100%-32px),50rem)] max-md:px-2">
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{pt($t`New Entry`, $t`New Word`, viewService.currentView)}</Dialog.DialogTitle>
    </Dialog.DialogHeader>
    <!-- min-w-0: as a grid item this div defaults to min-width:auto, letting long duplicate
      headword lists widen the dialog instead of truncating -->
    <div class="min-w-0">
      <span class="sr-only" aria-live="polite">{morphTypeAnnouncement}</span>
      {#if allowAnother}
        <p aria-live="polite" class="text-sm text-muted-foreground">
          {#if lastAdded}{$t`Added "${headwordOf(lastAdded)}"`}{/if}
        </p>
      {/if}
      {#each failed as newEntry (newEntry.id)}
        <div class="mb-2 flex items-center justify-between gap-2 text-sm" role="alert">
          <p class="grow text-destructive">{$t`"${headwordOf(newEntry)}" could not be added.`}</p>
          <Button variant="outline" size="xs" disabled={loading} onclick={() => retry(newEntry)}>{$t`Try again`}</Button>
          <Button variant="ghost" size="xs" disabled={loading} onclick={() => discard(newEntry)}>{$t`Discard`}</Button>
        </div>
      {/each}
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
                <SenseEditorPrimitive bind:sense onchange={() => nextIsBegun = true}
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
        onNavigateToEntry={closeForAnotherEntry} />
    </div>
    {#if errors.length}
      <div class="text-end space-y-2">
        {#each errors as error (error)}
          <p class="text-destructive">{error}</p>
        {/each}
      </div>
    {/if}
    <Dialog.DialogFooter>
      <Button onclick={() => open = false} variant="secondary">{lastAdded ? $t`Close` : $t`Cancel`}</Button>
      {#if allowAnother}
        <Button onclick={e => createEntry(e, true)} variant="secondary" disabled={loading}
          aria-keyshortcuts="Control+Enter Meta+Enter" title={platform.features.hasHardwareKeyboard ? primaryShortcut('Enter') : undefined}>
          {$t`Add and start another`}
        </Button>
      {/if}
      <Button onclick={e => createEntry(e)} {loading}>
        {pt($t`Create Entry`, $t`Add Word`, viewService.currentView)}
      </Button>
    </Dialog.DialogFooter>
  </Dialog.DialogContent>
</Dialog.Root>
{/if}
