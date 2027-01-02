<script lang="ts">
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import {onDestroy, tick, type Snippet} from 'svelte';
  import {ConnectionLostError} from '$lib/services/backend-connection';
  import {t} from 'svelte-i18n-lingui';
  import {Button} from '$lib/components/ui/button';
  import * as Dialog from '$lib/components/ui/dialog';
  import * as Editor from '$lib/components/editor';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {useIdleService} from '$lib/services/idle-service.svelte';
  import {watch} from 'runed';
  import {isSubmitEnter} from '$lib/utils/submit-on-enter';

  type Props = {
    open: boolean;
    title: string;
    description?: string;
    submitLabel: string;
    /** Messages for what is missing; the draft is only added when there are none */
    validate: () => string[];
    /** The dialog stays open until it is done, and when it throws */
    onsubmit: () => void | Promise<void>;
    /** Closed without a decision, or the page may close: keep what was typed for the next time */
    onkeep: () => void;
    ondiscard: () => void;
    children: Snippet;
  };

  let {open = $bindable(), title, description, submitLabel, validate, onsubmit, onkeep, ondiscard, children}: Props = $props();

  useBackHandler({addToStack: () => open, onBack: close, key: 'add-object-dialog'});

  let editor = $state<Editor.Root>();

  function keep() {
    if (!open) return;
    editor?.commitFields();
    onkeep();
  }
  useIdleService().onLeaving(keep);
  onDestroy(keep); // e.g. the word is only shown beside the list, and the device is turned

  function close() {
    keep();
    open = false;
  }

  function discard() {
    ondiscard();
    open = false;
  }

  let errors = $state<string[]>([]);
  watch(() => open, () => { if (open) errors = []; });

  // guards against a second Enter/click while the commit below is awaited, which would add the draft twice
  let submitting = $state(false);

  async function submit(e: Event) {
    e.preventDefault();
    e.stopPropagation();
    if (!open || submitting) return;
    const focused = document.activeElement as HTMLElement | null;
    submitting = true;
    try {
      // flush blur-only change handlers (stomp guards, rich-string WS) before reading the draft
      await editor?.commit();
      errors = validate();
      if (errors.length) return;
      await onsubmit();
      open = false;
    } catch (error) {
      if (!(error instanceof ConnectionLostError)) throw error;
      errors = [error.message];
    } finally {
      submitting = false;
      if (open) {
        await tick();
        focused?.focus(); // the commit took it
      }
    }
  }

  function handleKeydown(event: KeyboardEvent) {
    if (isSubmitEnter(event)) void submit(event);
  }
</script>

<Dialog.Root bind:open={() => open, (value) => { if (!value) close(); }}>
  <Dialog.DialogContent onkeydown={handleKeydown} class="sm:w-[min(calc(100%-32px),50rem)] max-md:px-2">
    <Dialog.DialogHeader>
      <Dialog.DialogTitle>{title}</Dialog.DialogTitle>
      {#if description}
        <Dialog.DialogDescription>{description}</Dialog.DialogDescription>
      {/if}
    </Dialog.DialogHeader>
    <Editor.Root bind:this={editor} class="min-w-0">
      <Editor.Grid>
        {@render children()}
      </Editor.Grid>
      <SpecialLetterRow class="sticky -bottom-6 mt-2" />
    </Editor.Root>
    {#if errors.length}
      <div class="text-end space-y-2" role="alert">
        {#each errors as error (error)}
          <p class="text-destructive">{error}</p>
        {/each}
      </div>
    {/if}
    <Dialog.DialogFooter>
      <Button onclick={discard} variant="secondary">{$t`Cancel`}</Button>
      <Button onclick={(e) => submit(e)} loading={submitting}>{submitLabel}</Button>
    </Dialog.DialogFooter>
  </Dialog.DialogContent>
</Dialog.Root>
