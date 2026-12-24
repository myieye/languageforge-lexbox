<script lang="ts">
  import * as Editor from '$lib/components/editor';
  import type {IEntry, IExampleSentence, ISense} from '$lib/dotnet-types';
  import DiffEntryPrimitive from '$lib/entry-editor/diff-view/DiffEntryPrimitive.svelte';
  import DiffSensePrimitive from '$lib/entry-editor/diff-view/DiffSensePrimitive.svelte';
  import DiffExamplePrimitive from '$lib/entry-editor/diff-view/DiffExamplePrimitive.svelte';
  import {cn} from '$lib/utils';

  const {before, after}: {before?: IEntry; after?: IEntry} = $props();

  type Pair<T> = {id: string; before?: T; after?: T};
  function pairs<T extends {id: string}>(was: T[] = [], is: T[] = []): Pair<T>[] {
    const ids = [...new Set([...was, ...is].map(item => item.id))];
    return ids.map(id => ({id, before: was.find(w => w.id === id), after: is.find(i => i.id === id)}))
      .filter(pair => JSON.stringify(pair.before) !== JSON.stringify(pair.after));
  }
  const withoutChildren = (entry?: IEntry) => entry && JSON.stringify({...entry, senses: []});
  const senseItself = (sense?: ISense) => sense && JSON.stringify({...sense, exampleSentences: []});

  const entryChanged = $derived(withoutChildren(before) !== withoutChildren(after));
  const senses = $derived(pairs<ISense>(before?.senses, after?.senses));

  function edge(pair: Pair<unknown>) {
    return cn('col-span-full @container/editor', !pair.before && 'border-s-2 border-emerald-500/60 ps-3', !pair.after && 'border-s-2 border-destructive/60 ps-3');
  }
  function heading(pair: Pair<unknown>, name: string) {
    return !pair.before ? `New ${name}` : !pair.after ? `Removed ${name}` : `Changed ${name}`;
  }
</script>

<Editor.Root>
  <Editor.Grid class="gap-y-3">
    {#if entryChanged}
      <DiffEntryPrimitive mode="changes" anchor={false} noVisibleChangesNote={false} {before} {after} />
    {/if}
    {#each senses as sense (sense.id)}
      <section class={edge(sense)}>
        <h4 class="mb-1 text-sm font-medium text-muted-foreground">{heading(sense, 'meaning')}</h4>
        <Editor.Grid class="gap-y-2">
          {#if senseItself(sense.before) !== senseItself(sense.after)}
            <DiffSensePrimitive mode="changes" anchor={!!sense.before && !!sense.after} noVisibleChangesNote={false} before={sense.before} after={sense.after} />
          {/if}
          {#each pairs<IExampleSentence>(sense.before?.exampleSentences, sense.after?.exampleSentences) as example (example.id)}
            <div class={edge(example)}>
              <h5 class="mb-1 text-sm font-medium text-muted-foreground">{heading(example, 'example')}</h5>
              <Editor.Grid class="gap-y-2">
                <DiffExamplePrimitive mode="changes" anchor={false} noVisibleChangesNote={false} before={example.before} after={example.after} />
              </Editor.Grid>
            </div>
          {/each}
        </Editor.Grid>
      </section>
    {/each}
  </Editor.Grid>
</Editor.Root>
