<script lang="ts">
  import {canDoTask, TASK_SORT, useTasksService} from './tasks-service';
  import type {IEntry} from '$lib/dotnet-types';
  import EntriesList from '../browse/EntriesList.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import SubjectPopup from './SubjectPopup.svelte';
  import DevContent from '$lib/layout/DevContent.svelte';
  import DoneView from './DoneView.svelte';
  import {watch} from 'runed';
  import type {TaskSubject} from './subject.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {cn} from '$lib/utils';
  import {useProjectContext} from '$project/project-context.svelte';
  import {tick} from 'svelte';
  import {useEntryAutosave} from '$lib/entry-editor/entry-autosave.svelte';
  import {findObject, objectOf} from './task-edit.svelte';

  const TASK_SUBJECT_COUNT = 10;
  const projectContext = useProjectContext();

  let {
    taskId,
    onClose = () => {
    }
  }: { taskId: string, onClose: () => void } = $props();
  const tasksService = useTasksService();
  const viewService = useViewService();
  const task = $derived(tasksService.listTasks().find(task => task.id === taskId));
  watch(() => taskId, () => {
    completedSubjects = [];
    allCompletedSubjects = [];
    showDone = false;
  });
  let entry = $state<IEntry>();

  let entriesList = $state<EntriesList>();
  let entryCount = $state<number | null>(null);
  let completedSubjects = $state<TaskSubject[]>([]);
  let showDone = $state(false);
  let allCompletedSubjects = $state<TaskSubject[]>([]);

  // The answer comes after the next word is shown
  useEntryAutosave().onGivenUp((edited, stored) => {
    const isSaved = (subject: TaskSubject) => {
      if (subject.entry.id !== edited.id || !task) return true;
      const object = stored && findObject(stored, subject);
      return !!object && task.getSubjectValue(object as IEntry) === task.getSubjectValue(objectOf(subject));
    };
    completedSubjects = completedSubjects.filter(isSaved);
    allCompletedSubjects = allCompletedSubjects.filter(isSaved);
    if (!allCompletedSubjects.length) showDone = false;
  });

  async function onDone() {
    if (allCompletedSubjects.length === 0) {
      // Close the entry drawer first so it drops its history entry, or Back would reopen the task.
      entry = undefined;
      await tick();
      onClose();
      return;
    }
    showDone = true;
  }
  function onContinue() {
    showDone = false;
    completedSubjects = [];
  }
</script>
<div class="flex flex-col h-full gap-4 overflow-auto">
  {#if task && !canDoTask(task, viewService.currentView)}
    {@const viewName = viewService.currentView.name}
    <!-- From a link, or after choosing another view -->
    <div class="flex grow flex-col items-center justify-center gap-3 p-4 text-center">
      <Icon icon="i-mdi-lock-outline" class="text-muted-foreground size-16" />
      <p class="max-w-sm">{$t`The view "${viewName}" doesn't let you change this field. To do this task, choose another view.`}</p>
      <Button variant="outline" icon="i-mdi-arrow-left" iconProps={{class: 'rtl:rotate-180'}} onclick={onClose} class="mt-2">{$t`Back to tasks`}</Button>
    </div>
  {:else if task}
    {#if !showDone}
      <DevContent>
        <details class="max-h-30 overflow-auto">
          <summary>Completed Subjects</summary>
          <pre>{JSON.stringify(completedSubjects.map(s => ({entry: s.entry, sense: s.sense, example: s.exampleSentence, subject: s.subject})), undefined, '  ')}</pre>
        </details>
      </DevContent>
      {#if entryCount === 0}
        <div class="flex grow flex-col items-center justify-center gap-3 p-4 text-center">
          <Icon icon="i-mdi-check-circle-outline" class="text-primary size-16" />
          <h1 class="text-xl font-semibold">{$t`This task is complete`}</h1>
          <p class="text-muted-foreground max-w-sm">{pt($t`Every entry already has this field filled in.`, $t`Every word already has this field filled in.`, viewService.currentView)}</p>
          <Button variant="outline" icon="i-mdi-arrow-left" iconProps={{class: 'rtl:rotate-180'}} onclick={onClose} class="mt-2">{$t`Back to tasks`}</Button>
        </div>
      {/if}
      <div class={cn('contents', entryCount === 0 && 'hidden')}>
        <EntriesList bind:this={entriesList}
                     bind:entryCount
                     sort={TASK_SORT}
                     gridifyFilter={task?.gridifyFilter}
                     disableNewEntry
                     onSelectEntry={e => entry = e} selectedEntryId={entry?.id}/>
        <Button onclick={onDone}>{$t`Done`}</Button>
        {#if projectContext.maybeApi}
          {#key task.id}
            <SubjectPopup
              bind:entry
              {task}
              completed={completedSubjects.length}
              total={TASK_SUBJECT_COUNT}
              onNextEntry={async () => {
                const next = await entriesList?.selectNextEntry();
                if (!next) await onDone();
              }}
              onCompletedSubject={subject => {
                completedSubjects.push(subject);
                allCompletedSubjects.push(subject);
                if (completedSubjects.length === TASK_SUBJECT_COUNT) {
                  void onDone();
                }
              }}
            />
          {/key}
        {/if}
      </div>
    {:else}
      <DoneView subjects={completedSubjects.length ? completedSubjects : allCompletedSubjects}
                allSubjects={allCompletedSubjects}
                {task}
                onFinish={() => onClose()}
                {onContinue}
                {onClose}
      />
    {/if}
  {:else}
    <div class="flex flex-col gap-4">
      <div class="flex flex-col gap-4">
        <h1 class="text-2xl font-bold">{$t`Task not found: ${taskId}`}</h1>
        <p>{$t`The task you are looking for does not exist.`}</p>
      </div>
    </div>
  {/if}
</div>
