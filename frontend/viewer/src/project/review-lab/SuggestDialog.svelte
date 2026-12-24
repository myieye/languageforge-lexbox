<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Checkbox} from '$lib/components/ui/checkbox';
  import {Textarea} from '$lib/components/ui/textarea';
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import EntryEditor from '$lib/entry-editor/object-editors/EntryEditor.svelte';
  import type {IEntry} from '$lib/dotnet-types';
  import {watch} from 'runed';
  import {reviewLab, wordOf} from './review-lab.svelte';

  let {open = $bindable(false), entry}: {open: boolean; entry: IEntry} = $props();

  const mine = $derived(reviewLab.mine.find(i => i.entryId === entry.id && i.status === 'waiting'));
  let draft = $state<IEntry>();
  let note = $state('');
  let remove = $state(false);
  let editor = $state<EntryEditor>();

  watch(() => open, (isOpen) => {
    if (!isOpen) return;
    draft = JSON.parse(JSON.stringify(mine?.after ?? entry)) as IEntry;
    note = mine?.note ?? '';
    remove = !!mine && !mine.after;
  });
  const changed = $derived(remove || (!!draft && JSON.stringify(draft) !== JSON.stringify(entry)));

  async function send() {
    await editor?.commit();
    reviewLab.suggest(entry.id, remove ? undefined : $state.snapshot(draft), note.trim() || undefined);
    open = false;
  }
</script>

<ResponsiveDialog bind:open title={`Suggest a change to “${wordOf(entry)}”`} contentProps={{class: 'sm:max-w-3xl'}}>
  <p class="text-sm text-muted-foreground">The dictionary stays as it is until a manager approves this.</p>
  {#if draft && !remove}
    <div class="max-h-[50vh] overflow-y-auto rounded-md border p-3">
      <EntryEditor bind:this={editor} bind:entry={draft} modalMode />
    </div>
  {/if}
  <label class="flex items-center gap-2 text-sm"><Checkbox bind:checked={remove} /> This word should be deleted</label>
  <label class="block text-sm">
    Why? (optional)
    <Textarea class="mt-1" rows={2} bind:value={note} />
  </label>
  <div class="flex justify-end gap-2">
    <Button variant="ghost" onclick={() => open = false}>Cancel</Button>
    <Button disabled={!changed} onclick={send}>Send suggestion</Button>
  </div>
</ResponsiveDialog>
