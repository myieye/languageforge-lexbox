<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import ListItem from '$lib/components/ListItem.svelte';
  import EditEntryDialog from '$lib/entry-editor/EditEntryDialog.svelte';
  import type {TaskSubject} from './subject.svelte';
  import {useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt} from '$lib/views/view-text';
  import {directionFor} from '$lib/writing-system/text-direction';
  import {moveBetweenRows} from '$lib/utils/move-between-rows';
  import HomographNumber from '$lib/components/dictionary/HomographNumber.svelte';

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();

  let {
    subjects,
    onFinish = () => {}
  }: {
    subjects: TaskSubject[];
    onFinish: () => void;
  } = $props();
  /** Which meaning or example of the word it is, unless that is what was filled in */
  function about({sense, exampleSentence, subject}: TaskSubject): string {
    const text = exampleSentence
      ? writingSystemService.firstSentenceOrTranslationVal(exampleSentence)
      : sense ? writingSystemService.viewFirstGlossOrDef(sense, viewService.currentView) : '';
    return text === subject ? '' : text;
  }
  let selectedSubject = $state<TaskSubject>();
  let editOpen = $state(false);
  function editSubject(subject: TaskSubject) {
    selectedSubject = subject;
    editOpen = true;
  }
</script>
<div class="flex flex-col">
  <!-- svelte-ignore a11y_interactive_supports_focus -->
  <div role="grid" onkeydown={moveBetweenRows} aria-label={pt($t`Entries`, $t`Words`, viewService.currentView)}>
  {#each subjects as subject (subject)}
    <ListItem class="my-2" onclick={() => editSubject(subject)} icon="i-mdi-book-open-page-variant">
      {@const headword = writingSystemService.viewBestHeadwordIn(subject.entry, viewService.currentView)}
      <p dir={directionFor(headword?.ws)} data-ws={headword?.ws.wsId}>{headword?.value}<HomographNumber homographNumber={subject.entry.homographNumber} /></p>
      {@const context = about(subject)}
      {#if context}<p class="text-muted-foreground" dir="auto">{context}</p>{/if}
      <p dir="auto">{subject.subject}</p>
    </ListItem>
  {/each}
  </div>
  <Button class="m-2" onclick={() => onFinish()}>{$t`Finish`}</Button>
</div>
<EditEntryDialog bind:open={editOpen} entryId={selectedSubject?.entry.id}/>
