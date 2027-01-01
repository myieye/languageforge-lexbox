<script lang="ts">
  import {IsShort} from '$lib/hooks/is-short.svelte';
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import {type IEntry, type IExampleSentence, type ISense, WritingSystemType} from '$lib/dotnet-types';
  import * as Drawer from '$lib/components/ui/drawer';
  import * as Editor from '$lib/components/editor';
  import {Button, XButton} from '$lib/components/ui/button';
  import {type Task, TasksService, useTasksService} from './tasks-service';
  import OverrideFields from '$lib/views/OverrideFields.svelte';
  import RootFields from '$lib/views/RootFields.svelte';
  import SenseEditorPrimitive from '$lib/entry-editor/object-editors/SenseEditorPrimitive.svelte';
  import EntryEditorPrimitive from '$lib/entry-editor/object-editors/EntryEditorPrimitive.svelte';
  import ExampleEditorPrimitive from '$lib/entry-editor/object-editors/ExampleEditorPrimitive.svelte';
  import {Separator} from '$lib/components/ui/separator';
  import {useDrafts} from '$lib/entry-editor/drafts.svelte';
  import {useEntryAutosave, useNotifyNotSaved, useWarnIfUnsaved} from '$lib/entry-editor/entry-autosave.svelte';
  import {mergeEdit, same, type Edit} from '$lib/entry-editor/merge-edit';
  import UnsavedAlert from '$lib/entry-editor/UnsavedAlert.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {Progress} from '$lib/components/ui/progress';
  import {t} from 'svelte-i18n-lingui';
  import type {TaskSubject} from './subject.svelte';
  import {findObject, objectOf, withSubject, type SubjectObject} from './task-edit.svelte';
  import type {Overrides} from '$lib/views/view-data';
  import DictionaryEntry from '$lib/components/dictionary/DictionaryEntry.svelte';
  import {senseNumbers} from '$lib/entry-editor/sense-numbers';
  import AudioInput from '$lib/components/field-editors/audio-input.svelte';
  import PictureImage from '$lib/entry-editor/field-editors/PictureImage.svelte';
  import {recordingsOf, unwrittenKind} from '$lib/components/dictionary/unwritten-word';
  import {useWritingSystemService} from '$project/data';
  import WritingSystemName from './WritingSystemName.svelte';
  import {subjectsFrom} from './round-total';
  import {useProjectContext} from '$project/project-context.svelte';
  import {onConnectionRestored} from '$lib/services/backend-connection';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {watch} from 'runed';
  import {pt} from '$lib/views/view-text';
  import {onDestroy, untrack} from 'svelte';
  import type {ReadonlyDeep} from 'type-fest';
  import {useViewService} from '$lib/views/view-service.svelte';

  let {
    entry = $bindable(),
    completed,
    total,
    task: currentTask,
    onNextEntry = () => {
    },
    onCompletedSubject = () => {
    }
  }: {
    entry?: IEntry,
    completed: number,
    total: number,
    task: Task,
    onNextEntry?: () => void | Promise<void>,
    onCompletedSubject?: (subject: TaskSubject) => void,
  } = $props();
  // Fixed, because saving on destroy needs it after it is gone. Keyed by its id in TaskView.
  const task = untrack(() => currentTask);
  const projectContext = useProjectContext();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const shownFields = $derived([...task.subjectFields, ...task.optionalFields ?? []]);
  const autosave = useEntryAutosave();
  const notifyNotSaved = useNotifyNotSaved();
  const warnIfUnsaved = useWarnIfUnsaved();
  /** What was typed before Skip. */
  const skipped = useDrafts<Edit<ReadonlyDeep<SubjectObject>>>('task');
  /** What a subject was when it was shown or last saved, to notice what is typed. */
  const untouched = new WeakMap<TaskSubject, SubjectObject>();
  // a snapshot, otherwise changes to the subjects will trigger this derived and it will skip to the next subject
  const openedEntry = $derived(entry && (autosave.withUnsaved(entry.id, $state.snapshot(entry)) as IEntry));
  /** The entry that each subject was taken from. The next subject of a word is older than what was saved with this one. */
  const taken = new WeakMap<TaskSubject, ReadonlyDeep<IEntry>>();
  /** The newest entry that is known here, with what was saved here. */
  let savedEntry = $derived<ReadonlyDeep<IEntry> | undefined>(openedEntry);
  let subjects = $derived(TasksService.subjects(task, openedEntry).map((subject) => untrack(() => prepare(subject))));
  let subjectIndex = $state(0);
  let subject = $derived(subjects.at(subjectIndex));
  // Then it can fill every field, as in Browse
  const isNewExample = $derived(!!subject?.exampleSentence && !subject.sense?.exampleSentences.some(e => e.id === subject.exampleSentence?.id));
  const overrides = $derived.by((): Overrides => {
    if (task.overrides) return task.overrides;
    if (!task.subjectWritingSystemId) return {};
    const ws = [{wsId: task.subjectWritingSystemId}];
    return task.subjectWritingSystemType === WritingSystemType.Analysis
      ? {analysis: ws, vernacular: []}
      : {analysis: [], vernacular: ws};
  });
  $effect(() => {
    if (entry && subjects.length === 0) {
      void onNextEntry();
    }
    subjectIndex = 0;
  });

  let typing = false;
  /** Counts what is sent and what is answered */
  let edits = 0;
  autosave.onSettled((id) => {
    edits++;
    if (entry?.id === id) void refresh(id); // somebody else's text can have stayed
  });
  watch(() => openedEntry, () => {
    // The list can be older, e.g. when it didn't hear of a change because the connection was lost
    if (entry) void refresh(entry.id);
  });
  watch(() => subject, () => {
    typing = false;
    showNewest();
  });
  onConnectionRestored(() => {
    if (entry) void refresh(entry.id);
  });
  useProjectEventBus().onEntriesChanged(({changedEntryIds}) => {
    if (entry && changedEntryIds.includes(entry.id)) void refresh(entry.id);
  });

  async function refresh(id: string) {
    let loaded: IEntry | undefined;
    let editsBefore: number;
    do {
      editsBefore = edits;
      loaded = await projectContext.api.getEntry(id);
      if (!loaded || entry?.id !== id || !savedEntry) return;
    } while (editsBefore !== edits); // something was saved meanwhile, so this may be out of date
    const current = autosave.withUnsaved(id, loaded) ?? loaded;
    savedEntry = current;
    showNewest();
  }

  /** Not over something that was typed, now or before Skip. */
  function showNewest() {
    const from = subject && taken.get(subject);
    if (!subject || !from || !savedEntry) return;
    const shown = $state.snapshot(objectOf(subject));
    const old = findObject(from, subject);
    if (typing || isTouched() || (old && !same(old, shown))) return;
    const object = findObject(savedEntry, subject);
    if (object && !same(object, shown)) setObject(subject, structuredClone(object) as SubjectObject);
    taken.set(subject, savedEntry);
    untouched.set(subject, $state.snapshot(objectOf(subject)));
  }

  let editor = $state<Editor.Root>();

  function skippedKey(subject: TaskSubject): string {
    const {entry, sense, exampleSentence} = subject;
    const own = `${task.id}:${objectOf(subject).id}`;
    if (!sense) return own;
    // A new sense or example gets another id each time, so it goes by what it is added to.
    // The first one may have been added elsewhere since.
    const [parent, siblings] = exampleSentence ? [sense, sense.exampleSentences] : [entry, entry.senses];
    const byParent = `${task.id}:${parent.id}`;
    const isNew = !savedObject(subject);
    return isNew || (siblings.length === 1 && skipped.get(byParent)) ? byParent : own;
  }

  function prepare(subject: TaskSubject): TaskSubject {
    taken.set(subject, openedEntry!);
    restoreSkipped(subject);
    untouched.set(subject, $state.snapshot(objectOf(subject)));
    return subject;
  }

  function restoreSkipped(subject: TaskSubject) {
    const key = skippedKey(subject);
    const draft = skipped.get(key);
    if (!draft) return;
    const current = findObject(openedEntry!, subject) ?? objectOf(subject);
    const {merged, conflicts} = mergeEdit(draft.before, draft.after, current);
    if (conflicts.length) {
      // later, as this runs while the subjects are being derived
      queueMicrotask(() => {
        notifyNotSaved(subject.entry, conflicts.flatMap(c => c.texts));
        skipped.set(key, {before: current, after: merged});
      });
    }
    setObject(subject, merged as SubjectObject);
  }

  function setObject(subject: TaskSubject, object: SubjectObject) {
    if (subject.exampleSentence) subject.exampleSentence = object as IExampleSentence;
    else if (subject.sense) subject.sense = object as ISense;
    else subject.entry = object as IEntry;
  }

  function isTouched(): boolean {
    return !!subject && !same(untouched.get(subject), $state.snapshot(objectOf(subject)));
  }

  function savedObject(of = subject): ReadonlyDeep<SubjectObject> | undefined {
    return savedEntry && of && findObject(savedEntry, of);
  }

  function isCompleteAsSaved(): boolean {
    const saved = savedObject();
    return !!saved && task.isComplete(saved as SubjectObject);
  }

  function save() {
    if (!subject || !savedEntry) return;
    const from = taken.get(subject)!;
    const edited = withSubject(from, subject);
    skipped.delete(skippedKey(subject));
    edits++;
    autosave.save(from, edited, {onlyIfUnchanged: true});
    savedEntry = mergeEdit(from, edited, savedEntry).merged;
    taken.set(subject, edited);
    typing = false;
    untouched.set(subject, $state.snapshot(objectOf(subject)));
  }

  function saveWhatWasTyped() {
    editor?.commitFields();
    if (isTouched()) save();
  }

  useIdleService().onLeaving(saveWhatWasTyped);
  onDestroy(saveWhatWasTyped); // Back on a computer removes the task without closing it

  function close() {
    if (!entry) return;
    saveWhatWasTyped();
    if (subject && !advancing && isCompleteAsSaved()) onCompletedSubject(subject);
    warnIfUnsaved(entry);
    entry = undefined;
  }

  function skip() {
    if (!subject || !isTouched()) return;
    // saved when the page was hidden, so the word doesn't come up again
    if (isCompleteAsSaved()) return save();
    const key = skippedKey(subject);
    const before = findObject(taken.get(subject)!, subject) ?? skipped.get(key)?.before ?? untouched.get(subject)!;
    const after = $state.snapshot(objectOf(subject));
    skipped.set(key, {before, after});
    untouched.set(subject, after); // or closing before the next subject shows would save it
  }

  // Enter or Next again before the next subject shows would complete the same subject twice.
  let advancing = false;
  async function onNext(skipping: boolean = false) {
    if (advancing) return;
    advancing = true;
    try {
      await advance(skipping);
    } finally {
      advancing = false;
    }
  }

  async function advance(skipping: boolean) {
    if (!skipping && (!subject || !isSubjectComplete())) return;
    // Skip too: a field still holding uncommitted edits must let go before the next subject shows.
    await editor?.commit();
    if (skipping) skip();
    else if (subject) {
      save();
      onCompletedSubject(subject);
    }

    if (subjectIndex + 1 >= subjects.length) {
      await onNextEntry();
    } else {
      subjectIndex++;
    }
  }

  function isSubjectComplete() {
    if (!subject) return false;

    var subjectEntity = task.subjectType === 'example-sentence' ? subject.exampleSentence :
                        task.subjectType === 'entry' ? subject.entry :
                        task.subjectType === 'sense' ? subject.sense : null;

    if (!subjectEntity) throw new Error('Subject entity is undefined');

    return task.isComplete(subjectEntity);
  }

  const uid = $props.id();
  // The preview marks the meaning by its colour only
  const meaningNumber = $derived(entry && entry.senses.length > 1 && subject?.sense ? senseNumbers(entry.senses)[entry.senses.findIndex(s => s.id === subject?.sense?.id)] : undefined);
  let form = $state<HTMLFormElement>();
  let scroller = $state<HTMLElement>();
  $effect(() => {
    if (!form) return;
    const fields = form;
    // focusing reads editor state, which would re-run this and pull the caret back from any other field
    untrack(() => {
      // An empty field to record in is only a button
      const isRecording = !!task.subjectWritingSystemId && !!writingSystemService.getWritingSystem(task.subjectWritingSystemId)?.isAudio;
      const inputs = fields.querySelectorAll<HTMLElement>(isRecording ? 'input, .ProseMirror, [data-add-audio]' : 'input, .ProseMirror');
      const isEditable = (input: HTMLElement) => input instanceof HTMLButtonElement
        || (input instanceof HTMLInputElement ? !input.readOnly : input.isContentEditable);
      const candidates = [...inputs].filter(input => input.checkVisibility() && isEditable(input));
      const target = candidates.find(input => input instanceof HTMLButtonElement
        || !(input instanceof HTMLInputElement ? input.value : input.textContent)) ?? candidates[0]
        ?? [...fields.querySelectorAll<HTMLElement>('[role="combobox"]')].find(box => box.checkVisibility()); // nothing to type in, such as a part of speech
      target?.focus();
      // What the field belongs to stays in view with it. The last highlight is the example, inside its meaning
      if (scroller) scroller.scrollTop = 0;
      [...scroller?.querySelectorAll('[data-highlighted]') ?? []].at(-1)?.scrollIntoView({block: 'nearest'});
      // WebKit scrolls only a contenteditable's caret line into view, leaving the field's bottom cut off
      target?.scrollIntoView({block: 'nearest'});
    });
  });

  const tasksService = useTasksService();
  const taskWs = $derived(tasksService.writingSystemOf(task));

  // Counted when the drawer opens and then kept, so that saving doesn't move the goal.
  let countedTotal = $state<number>();
  let latestCount = 0;
  // derived, or watch would count again for every next word
  const isOpen = $derived(!!entry);
  const taskId = $derived(task.id);
  watch([() => isOpen, () => taskId], () => {
    countedTotal = undefined;
    const thisCount = ++latestCount;
    if (!entry) return;
    const alreadyDone = completed;
    void subjectsFrom(projectContext.api, task, entry, total - alreadyDone).then(count => {
      if (thisCount === latestCount) countedTotal = alreadyDone + count;
    });
  });
  // More than counted when a sync adds something to fill in meanwhile.
  const shownTotal = $derived(countedTotal && Math.max(countedTotal, completed));
  const progressText = $derived(shownTotal ? $t`${completed} of ${shownTotal} done` : undefined);
</script>

<Drawer.Root bind:open={() => !!entry, open => {if (!open) close();}}>
  <Drawer.Content aria-labelledby="{uid}-prompt" class="mx-auto max-w-4xl" data-short={IsShort.value || undefined}>
    <XButton onclick={close} class="absolute right-2 top-2 z-10" />
    <Drawer.Header class="flex-row flex-nowrap items-center gap-3 pe-10 short:py-1">
      <Progress value={completed} max={shownTotal ?? total} class="h-3 flex-1" aria-label={$t`Progress`} aria-valuetext={progressText} />
      <!-- As high as its text from the start, or the field below moves when the total arrives -->
      <span class="min-h-5 text-sm text-muted-foreground tabular-nums whitespace-nowrap" aria-hidden="true">{progressText}</span>
<!--      <Drawer.Title class="text-3xl text-center">{entry ? writingSystemService.headword(entry) : ''}</Drawer.Title>-->
    </Drawer.Header>
    <UnsavedAlert />
    <!-- Without this a tall entry on a short screen pushes the field and buttons off the bottom. -->
    <div class="min-h-0 overflow-y-auto" bind:this={scroller}>
      <!-- On a short screen, i.e. above the keyboard of a phone, the word stays while the rest scrolls -->
      <div id="{uid}-word" class="mx-2 md:mx-4 shadow-inner rounded-md p-4 short:sticky short:top-0 short:z-10 {entry && unwrittenKind(entry, writingSystemService.vernacular) ? 'short:max-h-32 short:overflow-y-auto' : 'max-h-[35dvh] overflow-y-auto short:max-h-20'} short:bg-background short:py-1">
        {#if entry}
          <!-- A task can need a field the view hides, e.g. the sentence to translate -->
          <RootFields>
            <DictionaryEntry {entry} headwordClass="text-2xl" highlightSenseId={subject?.sense?.id} highlightExampleId={subject?.exampleSentence?.id} hideExamples={task.subjectType !== 'example-sentence'}/>
          </RootFields>
          {#if unwrittenKind(entry, writingSystemService.vernacular)}
            <!-- What there is to write down -->
            <div class="mt-2 flex flex-wrap items-center gap-4" data-testid="unwritten-media">
              {#each entry.senses.flatMap(sense => sense.pictures) as picture (picture.id)}
                <PictureImage {picture} readonly />
              {/each}
              {#each recordingsOf(entry, writingSystemService.vernacular) as audioId (audioId)}
                <AudioInput {audioId} readonly />
              {/each}
            </div>
          {/if}
        {/if}
      </div>
      <div class="flex flex-col gap-4 p-4 pb-1 short:gap-1 short:pt-1">
        <Separator/>
        {#if taskWs}<p class="-mb-3 short:mb-0"><WritingSystemName ws={taskWs} /></p>{/if}
        {#if meaningNumber}
          <span id="{uid}-meaning" class="sr-only">{pt($t`Sense`, $t`Meaning`, viewService.currentView)} {meaningNumber}</span>
        {/if}
        <p id="{uid}-prompt" class="text-lg">
          {pt(currentTask.prompt, viewService.currentView)}
        </p>
        <!-- Not #if and #key: a removed field still reads its subject, which is gone from `subject` by then -->
        {#each subject ? [subject] : [] as shown (shown)}
          <!-- Only listens for typing -->
          <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
          <!-- Named after the word: the focus goes into the form of each next one, and nothing else says which word that is -->
          <form bind:this={form} role="group" aria-labelledby="{uid}-word {uid}-meaning" oninput={() => (typing = true)} onkeydown={() => (typing = true)} onsubmit={(e) => {e.preventDefault(); void onNext()}}>
            <!--        lets us submit by pressing enter on any field-->
            <input type="submit" style="display: none;"/>
            <Editor.Root bind:this={editor}>
              <Editor.Grid>
                <OverrideFields {shownFields} {overrides} keepReadOnly={!isNewExample}>
                  {#if task.subjectType === 'entry' && shown.entry}
                    <EntryEditorPrimitive autofocus modalMode bind:entry={shown.entry}/>
                  {:else if task.subjectType === 'sense' && shown.sense}
                    <SenseEditorPrimitive bind:sense={shown.sense}/>
                  {:else if task.subjectType === 'example-sentence' && shown.exampleSentence}
                    <ExampleEditorPrimitive bind:example={shown.exampleSentence}/>
                  {/if}
                </OverrideFields>
              </Editor.Grid>
            </Editor.Root>
          </form>
        {/each}
      </div>
    </div>
    <SpecialLetterRow class="mx-4" />
    <Drawer.Footer class="short:py-2">
      <div class="flex flex-row gap-2 justify-end">
        <Drawer.Close>
          {#snippet child({props})}
            <Button {...props} variant="secondary">{$t`Close`}</Button>
          {/snippet}
        </Drawer.Close>
        <Button variant="secondary" onclick={() => onNext(true)}>{$t`Skip`}</Button>
        <Button onclick={() => onNext()} disabled={!isSubjectComplete()}>{$t`Next`}</Button>
      </div>
    </Drawer.Footer>
  </Drawer.Content>
</Drawer.Root>
