<script lang="ts" module>
  import type {IEntry, IExampleSentence, ISense} from '$lib/dotnet-types';
  import type {SubjectComments} from '../comments/SubjectCommentsButton.svelte';

  export type Props = {
    entry: IEntry;
    readonly?: boolean;
    autofocus?: boolean;
    modalMode?: boolean;
    canAddSense?: boolean;
    canAddExample?: boolean;
    onchange?: (changed: { entry: IEntry, sense?: ISense, example?: IExampleSentence }) => void;
    ondelete?: (deleted: { entry: IEntry, sense?: ISense, example?: IExampleSentence }) => void;
    ref?: HTMLElement | null;
    /** Scrolls to this sense and highlights it, as soon as the entry has it */
    senseIdToShow?: string;
    /** Without an element when the view hides it */
    onsenseshown?: (element?: Element) => void;
    /** Left out where there is no place to show comments. */
    comments?: SubjectComments;
  };
</script>
<script lang="ts">
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {initImageService} from '../field-editors/image-service.svelte';
  import {useViewService, hasVisibleFields, showsSenseComplexForms} from '$lib/views/view-service.svelte';
  import {cn, defaultExampleSentence, defaultSense} from '$lib/utils';
  import {asString, useWritingSystemService} from '$project/data';
  import EntityListItemActions from '../EntityListItemActions.svelte';
  import SubjectCommentsButton from '../comments/SubjectCommentsButton.svelte';
  import ExampleEditorPrimitive from './ExampleEditorPrimitive.svelte';
  import SenseEditorPrimitive from './SenseEditorPrimitive.svelte';
  import * as Editor from '$lib/components/editor';
  import EntryEditorPrimitive from './EntryEditorPrimitive.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {Button} from '$lib/components/ui/button';
  import {watch} from 'runed';
  import {tick} from 'svelte';
  import {prefersReducedMotion} from 'svelte/motion';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import DevContent from '$lib/layout/DevContent.svelte';
  import ObjectHeader from './ObjectHeader.svelte';
  import AddSenseButton from './AddSenseButton.svelte';
  import AddObjectDialog from './AddObjectDialog.svelte';
  import {isAllReadOnly, withoutReadOnly} from '$lib/views/view-data';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import {useDrafts} from '../drafts.svelte';
  import {useNotifyNotSaved} from '../entry-autosave.svelte';
  import {changedTexts} from '../merge-edit';
  import {deletionNote} from '../deletion-note';
  import {deleteWarning} from '../variant-links';
  import {useFeatures} from '$lib/services/feature-service';
  import {isCustomFieldId, type WithCustomFields} from '$lib/views/custom-fields';
  import type {FieldId} from '$lib/views/entity-config';
  import type {TypedViewField} from '$lib/views/view-data';
  import {moveSenseTo, senseDepth, senseNumbers, senseSiblings} from '../sense-numbers';
  import {senseDialogDescription, senseLabelInEntry} from '../sense-ref';

  let {
    entry = $bindable(),
    ref = $bindable(null),
    readonly = false,
    autofocus = false,
    modalMode = false,
    canAddSense = true,
    canAddExample = true,
    onchange,
    ondelete,
    senseIdToShow,
    onsenseshown,
    comments,
  }: Props = $props();

  const features = useFeatures();
  const dialogService = useDialogsService();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();

  // Entry-scoped image cache: pictures (and the edit/viewer dialogs) share one load per mediaUri.
  initImageService();

  let editor = $state<Editor.Root>();

  export function commit() {
    return editor?.commit();
  }

  export function commitFields() {
    editor?.commitFields();
  }

  const notifyNotSaved = useNotifyNotSaved();

  // New senses and examples are drafted in a dialog and only join the entry when the user confirms.
  // A draft object outlives its dialog's close (the next open replaces it): the fields stay mounted through the
  // fade-out, and a focused field's commit-on-removal still has an object to write to.
  const drafts = useDrafts<ISense | IExampleSentence>('new-object');
  let draftSense = $state<ISense>();
  let draftExample = $state<IExampleSentence>();
  let senseDialogOpen = $state(false);
  let exampleDialogOpen = $state(false);
  /** What is in the open dialog was typed earlier */
  let continuing = $state(false);

  /** By the id of what the new object is added to */
  function keepDraft(parentId: string, draft: ISense | IExampleSentence | undefined) {
    if (changedTexts(undefined, draft).length) drafts.set(parentId, $state.snapshot(draft!));
    else drafts.delete(parentId);
  }

  function takeDraft<T extends ISense | IExampleSentence>(parentId: string, existing: T[]): T | undefined {
    const draft = drafts.get(parentId) as T | undefined;
    // a window opened from this one has a copy of the draft, and may have added it already
    return existing.some(({id}) => id === draft?.id) ? undefined : draft;
  }

  // Pictures are saved straight to the API against an existing sense, so they can only be added once it exists
  const draftSenseFields = $derived(withoutReadOnly(viewService.currentView.senseFields).filter(f => f.fieldId !== 'pictures'));

  function addSense() {
    // e.g. a pictures-only view: the dialog would be empty
    if (!hasVisibleFields(draftSenseFields)) {
      // no dialog catches the second tap of a double tap
      if (draftSense && draftSense.id === highlighted?.entity.id) return;
      // a draft kept in another view isn't added unseen, it waits for a view that shows it
      draftSense = defaultSense(entry.id);
      createSense();
      return;
    }

    const kept = takeDraft(entry.id, entry.senses);
    continuing = !!kept;
    draftSense = kept ?? defaultSense(entry.id);
    senseDialogOpen = true;
  }

  function submitSenseDialog() {
    drafts.delete(entry.id);
    createSense();
  }

  function createSense() {
    if (!draftSense) return;
    const sense = $state.snapshot(draftSense);
    entry.senses = [...entry.senses, sense];
    highlighted = { entity: sense };
    onchange?.({entry, sense});
  }

  function addExample(sense: ISense) {
    const kept = takeDraft(sense.id, sense.exampleSentences);
    continuing = !!kept;
    draftExample = kept ?? defaultExampleSentence(sense.id);
    exampleDialogOpen = true;
  }

  function createExample() {
    if (!draftExample) return;
    const example = $state.snapshot(draftExample);
    const sense = entry.senses.find(s => s.id === example.senseId);
    if (!sense) { // deleted elsewhere meanwhile
      notifyNotSaved(entry, changedTexts(undefined, example), 'part');
      return;
    }
    sense.exampleSentences = [...sense.exampleSentences, example];
    drafts.delete(sense.id);
    entry = entry; // examples counts are not updated without this
    highlighted = { entity: example };
    onchange?.({entry, sense, example});
  }

  const draftExampleDescription = $derived(
    senseDialogDescription(writingSystemService, viewService.currentView, entry, draftExample?.senseId));

  // Require only what the dialog shows, so the user can always fix what we flag: the key field if shown,
  // else any shown field.
  function shown(fields: {fieldId: string, show: boolean}[], ...fieldIds: string[]): boolean {
    return fields.some(f => f.show && fieldIds.includes(f.fieldId));
  }

  function hasShownCustomFields(fields: TypedViewField<FieldId>[]): boolean {
    return fields.some(f => f.show && !f.onlyWithText && isCustomFieldId(f.fieldId));
  }
  function hasCustomTexts(object: WithCustomFields): boolean {
    return Object.keys(object.customFields?.texts ?? {}).length > 0;
  }

  function validateSense(): string[] {
    if (!draftSense) return [];
    const fields = viewService.currentView.senseFields;
    if (shown(fields, 'gloss', 'definition')) {
      return writingSystemService.hasGlossOrDef(draftSense) ? [] : [$t`Gloss or Definition is required`];
    }
    if (shown(fields, 'partOfSpeechId', 'semanticDomains') || hasShownCustomFields(fields)) {
      return draftSense.partOfSpeechId || draftSense.semanticDomains.length || hasCustomTexts(draftSense) ? [] : [$t`Fill in at least one field`];
    }
    return [];
  }

  function validateExample(): string[] {
    if (!draftExample) return [];
    const fields = viewService.currentView.exampleFields;
    if (shown(fields, 'sentence')) {
      return writingSystemService.first(draftExample.sentence, writingSystemService.vernacular) ? [] : [$t`Sentence is required`];
    }
    if (shown(fields, 'translations', 'reference') || hasShownCustomFields(fields)) {
      const filled = draftExample.translations.some(t => writingSystemService.first(t.text)) || asString(draftExample.reference)
        || hasCustomTexts(draftExample);
      return filled ? [] : [$t`Fill in at least one field`];
    }
    return [];
  }

  // Called when the object is gone already, so the next one has its number
  function focusTarget(headingId: string, addButton: string): HTMLElement | null | undefined {
    return editorElem?.querySelector(`#${headingId}`)?.parentElement?.querySelector<HTMLElement>('h2, h3')
      ?? editorElem?.querySelector<HTMLElement>(addButton);
  }

  async function deleteSense(sense: ISense) {
    const number = entry.senses.indexOf(sense) + 1;
    const label = senseLabelInEntry(writingSystemService, viewService.currentView, entry, sense.id);
    if (!await dialogService.promptDelete(pt($t`sense`, $t`meaning`, viewService.currentView), label, {
      warning: [deleteWarning(entry, sense.id), deletionNote(features)].filter(Boolean).join(' '),
      focusAfterDelete: () => focusTarget(`sense${number}`, '[data-add-sense]'),
    })) return;
    entry.senses = entry.senses.filter(s => s.id !== sense.id);
    ondelete?.({entry, sense});
  }
  function moveSense(sense: ISense, siblingIndex: number) {
    entry.senses = moveSenseTo(entry.senses, sense, siblingIndex);
    onSenseChange(sense);
    highlighted = { entity: sense };
  }

  async function deleteExample(sense: ISense, example: IExampleSentence) {
    const senseNumber = entry.senses.indexOf(sense) + 1;
    const number = sense.exampleSentences.indexOf(example) + 1;
    if (!await dialogService.promptDelete($t`example`, `#${number}`, {
      warning: deletionNote(features),
      focusAfterDelete: () => focusTarget(`example${senseNumber}-${number}`, `[data-add-example="${senseNumber}"]`),
    })) return;
    // While the dialog was open, a refresh may have replaced every object of the entry
    const currentSense = entry.senses.find(s => s.id === sense.id);
    if (!currentSense) return;
    currentSense.exampleSentences = currentSense.exampleSentences.filter(e => e.id !== example.id);
    ondelete?.({entry, sense: currentSense, example});
    entry = entry; // examples are not updated without this
  }
  function moveExample(sense: ISense, example: IExampleSentence, i: number) {
    sense.exampleSentences.splice(sense.exampleSentences.indexOf(example), 1);
    sense.exampleSentences.splice(i, 0, example);
    onExampleChange(sense, example);
    highlighted = { entity: example };
    entry = entry; // examples are not updated without this
  }

  function onSenseChange(sense: ISense) {
    onchange?.({entry, sense});
  }
  function onExampleChange(sense: ISense, example: IExampleSentence) {
    onchange?.({entry, sense, example});
  }

  // Bound by object, not index: a sense or example removed by a sync still commits its pending edit on teardown,
  // when its index is empty or another object's.
  function replaceSense(sense: ISense) {
    entry.senses = entry.senses.map(s => s.id === sense.id ? sense : s);
  }
  function replaceExample(sense: ISense, example: IExampleSentence) {
    sense.exampleSentences = sense.exampleSentences.map(e => e.id === example.id ? example : e);
  }

  const numbers = $derived(senseNumbers(entry.senses));
  // Only where there's room: on a phone the number alone says it. Deeper levels aren't indented any further.
  const SENSE_INDENTS = ['', '@lg/editor:ml-6', '@lg/editor:ml-12'];
  function senseIndent(number: string) {
    return SENSE_INDENTS[Math.min(senseDepth(number), SENSE_INDENTS.length - 1)];
  }

  const uid = $props.id();
  let editorElem: HTMLDivElement | null = $state(null);
  let highlighted = $state<{ entity: IExampleSentence | ISense }>();
  let highlightTimeout: ReturnType<typeof setTimeout>;

  /** Scrolls to a sense and returns its element, or undefined when the entry doesn't have it or the view shows no senses. */
  export function showSense(senseId: string): HTMLElement | undefined {
    const index = entry.senses.findIndex(sense => sense.id === senseId);
    const element = editorElem?.querySelector(`#sense${index + 1}`)?.parentElement ?? undefined;
    element?.scrollIntoView({block: 'start'});
    return element;
  }

  watch(() => highlighted, () => {
    if (highlighted) {
      clearTimeout(highlightTimeout);
      highlightTimeout = setTimeout(() => highlighted = undefined, 3000);
      // wait for rendering
      setTimeout(() => {
        const newEntityElem = editorElem?.querySelector('.highlight');
        if (highlighted?.entity.id === senseIdToShow) onsenseshown?.(newEntityElem ?? undefined);
        if (newEntityElem) {
          const _isBottomInViewport = isBottomInView(newEntityElem);
          const _isTopInViewport = isTopInView(newEntityElem);
          if (!_isBottomInViewport && !_isTopInViewport)
            newEntityElem?.scrollIntoView({block: 'start', behavior: 'smooth'});
          else if (!_isTopInViewport)
            newEntityElem?.scrollIntoView({block: 'nearest', behavior: 'smooth'});
          else if (!_isBottomInViewport)
            newEntityElem?.scrollIntoView({block: 'center', behavior: 'smooth'});
        }
      });
    }
  });

  const senseToShow = $derived(senseIdToShow && entry.senses.find(({id}) => id === senseIdToShow));
  watch(() => senseToShow, () => {
    if (senseToShow) highlighted = {entity: senseToShow};
  });

  /** Brings a sense or example into view and highlights it. False if the view hides it. */
  export function show(id: string): boolean {
    const entity = findShown(id);
    if (!entity) return false;
    highlighted = {entity};
    void tick().then(() => editorElem?.querySelector('.highlight')
      ?.scrollIntoView({block: 'start', behavior: prefersReducedMotion.current ? 'auto' : 'smooth'}));
    return true;
  }

  export function canShow(id: string): boolean {
    return !!findShown(id);
  }

  function findShown(id: string): ISense | IExampleSentence | undefined {
    if (!showSenses) return undefined;
    return entry.senses.find(s => s.id === id)
      ?? (showExamples ? entry.senses.flatMap(s => s.exampleSentences).find(e => e.id === id) : undefined);
  }

  function isBottomInView(element: Element): boolean {
    const elementRect = element.getBoundingClientRect();
    const viewportHeight = window.innerHeight || document.documentElement.clientHeight;
    // + 40 = simply way to make the check forgiving for if e.g. there's a sticky footer
    return (elementRect.bottom + 40) <= viewportHeight;
  }

  function isTopInView(element: Element): boolean {
    const elementRect = element.getBoundingClientRect();
    const viewportHeight = window.innerHeight || document.documentElement.clientHeight;
    return elementRect.top <= viewportHeight;
  }

  // A meaning without fields of its own is only there for its examples and complex forms
  const sensesReadonly = $derived.by(() => {
    const {entryFields, senseFields, exampleFields} = viewService.currentView;
    return readonly || isAllReadOnly(hasVisibleFields(senseFields) ? senseFields
      : [...exampleFields, ...entryFields.filter(f => f.fieldId === 'complexForms')]);
  });
  const examplesReadonly = $derived(readonly || isAllReadOnly(viewService.currentView.exampleFields));
  const showExamples = $derived(hasVisibleFields(viewService.currentView.exampleFields));
  const showSenses = $derived(showExamples || hasVisibleFields(viewService.currentView.senseFields)
    || (!modalMode && showsSenseComplexForms(viewService.currentView)));
</script>

<div class="flex min-h-0 gap-4">
  <Editor.Root bind:ref bind:this={editor} class="min-w-0 flex-1">
    <Editor.Grid bind:ref={editorElem}>
      <EntryEditorPrimitive bind:entry {readonly} {autofocus} {modalMode} offerAudio={!modalMode} onchange={(entry) => onchange?.({entry})} />

    {#if showSenses}
      {#each entry.senses as sense, i (sense.id)}
        {@const siblings = senseSiblings(entry.senses, sense)}
        {@const senseNumber = numbers[i]}
        {@const senseSubject = pt($t`Sense ${senseNumber}`, $t`Meaning ${senseNumber}`, viewService.currentView)}
        <Editor.SubGrid role="group" aria-labelledby="{uid}-{sense.id}" class={cn(senseIndent(numbers[i]), sense.id === highlighted?.entity.id && 'highlight')}>
          <div id="sense{i + 1}"></div> <!-- shouldn't be in the sticky header -->

          <ObjectHeader type="sense" index={numbers[i]} headingId="{uid}-{sense.id}" class={cn(modalMode || 'sticky',
            'top-0 bg-background z-1 w-[calc(100%+2px)] pr-0.5 animate-fade-out animation-scroll')}>
            <EntityListItemActions i={siblings.indexOf(sense)}
                subject={senseSubject}
                items={siblings}
                getDisplayName={(sense) => writingSystemService.firstDefOrGlossVal(sense)}
                getNumbers={() => siblings.map(s => numbers[entry.senses.indexOf(s)])}
                readonly={sensesReadonly}
                onmove={(newIndex) => moveSense(sense, newIndex)}
                ondelete={() => deleteSense(sense)} id={sense.id}>
              {#if comments}
                <SubjectCommentsButton {comments} subjectId={sense.id} type="sense" number={senseNumber} />
              {/if}
            </EntityListItemActions>
          </ObjectHeader>

          <SenseEditorPrimitive bind:sense={() => sense, replaceSense} bind:entry {readonly} {modalMode} onchange={() => onSenseChange(sense)}/>

          {#if showExamples && sense.exampleSentences.length}
            <Editor.SubGrid class="border-l border-dashed pl-4 mt-4 space-y-4 rounded-lg">
              {#each sense.exampleSentences as example, j (example.id)}
                {@const exampleNumber = j + 1}
                <Editor.SubGrid role="group" aria-labelledby="{uid}-{example.id}" class={cn('scroll-mt-16', example.id === highlighted?.entity.id && 'highlight')}>
                  <div id="example{i + 1}-{j + 1}"></div> <!-- shouldn't be in the sticky header -->
                  <ObjectHeader type="example" index={j + 1} headingId="{uid}-{example.id}">
                    <EntityListItemActions i={j} readonly={examplesReadonly}
                                           subject={`${$t`Example ${exampleNumber}`}, ${senseSubject}`}
                                           items={sense.exampleSentences}
                                           getDisplayName={example => writingSystemService.firstSentenceOrTranslationVal(example)}
                                           onmove={(newIndex) => moveExample(sense, example, newIndex)}
                                           ondelete={() => deleteExample(sense, example)}
                                           id={example.id}>
                      {#if comments}
                        <SubjectCommentsButton {comments} subjectId={example.id} type="example" number={j + 1} />
                      {/if}
                    </EntityListItemActions>
                  </ObjectHeader>

                  <ExampleEditorPrimitive
                    bind:example={() => example, (updated) => replaceExample(sense, updated)}
                    {readonly}
                    onchange={() => onExampleChange(sense, example)}
                    />
                </Editor.SubGrid>
              {/each}
            </Editor.SubGrid>
          {/if}
          {#if showExamples && !examplesReadonly && canAddExample}
            <div class="col-span-full flex justify-end mt-4">
              <Button onclick={() => addExample(sense)} data-add-example={i + 1} icon="i-mdi-plus" size="xs">
                {$t`Add example`}
              </Button>
            </div>
          {/if}
        </Editor.SubGrid>
      {/each}
    {/if}
    {#if showSenses && !sensesReadonly && canAddSense}
      <hr class="col-span-full grow border-t-4">
      <!-- In the page and not floating over it: there it covered the buttons of the fields on a phone -->
      <div class="col-span-full flex justify-end">
        <AddSenseButton onclick={addSense} large={IsMobile.value && !modalMode} />
      </div>
    {/if}
    <DevContent>
      <details>
        <summary>Entry as JSON</summary>
        <code class="col-span-3 whitespace-pre">
          {JSON.stringify(entry, null, '  ')}
        </code>
      </details>
    </DevContent>
    </Editor.Grid>
  </Editor.Root>
</div>

<!-- An open dialog stays when the entry is deleted elsewhere (readonly), so that what is typed in it isn't lost -->
{#if (!readonly || senseDialogOpen) && canAddSense}
  <AddObjectDialog
    bind:open={senseDialogOpen}
    title={pt($t`Add sense`, $t`Add meaning`, viewService.currentView)}
    submitLabel={pt($t`Add sense`, $t`Add meaning`, viewService.currentView)}
    validate={validateSense}
    onsubmit={submitSenseDialog}
    onkeep={() => keepDraft(entry.id, draftSense)}
    ondiscard={() => drafts.delete(entry.id)}>
    {#if draftSense}
      {#if continuing}
        <p role="status" class="col-span-full text-sm text-muted-foreground">
          {pt($t`Continuing your unfinished sense.`, $t`Continuing your unfinished meaning.`, viewService.currentView)}
        </p>
      {/if}
      <OverrideFields overrides={{senseFields: draftSenseFields}}>
        <SenseEditorPrimitive bind:sense={draftSense} />
      </OverrideFields>
    {/if}
  </AddObjectDialog>
{/if}

{#if (!readonly || exampleDialogOpen) && canAddExample}
  <AddObjectDialog
    bind:open={exampleDialogOpen}
    title={$t`Add example`}
    description={draftExampleDescription}
    submitLabel={$t`Add example`}
    validate={validateExample}
    onsubmit={createExample}
    onkeep={() => draftExample && keepDraft(draftExample.senseId, draftExample)}
    ondiscard={() => draftExample && drafts.delete(draftExample.senseId)}>
    {#if draftExample}
      {#if continuing}
        <p role="status" class="col-span-full text-sm text-muted-foreground">{$t`Continuing your unfinished example.`}</p>
      {/if}
      <OverrideFields overrides={{exampleFields: withoutReadOnly(viewService.currentView.exampleFields)}}>
        <ExampleEditorPrimitive bind:example={draftExample} />
      </OverrideFields>
    {/if}
  </AddObjectDialog>
{/if}

<style lang="postcss">
  @reference "#app.css";

  :global(.highlight) {
    :global(h2, h3) {
      @apply text-primary;
    }

    :global(hr) {
      @apply border-primary;
    }
  }
</style>
