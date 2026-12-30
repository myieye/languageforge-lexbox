<script lang="ts" module>
  export type DeleteDialogOptions = {
    details?: string;
    /** Plain text, so it can hold headwords */
    warning?: string;
    isDangerous?: boolean;
    /** What gets the focus after a delete. Without it, the focus is lost if the button that opened the dialog is deleted too. */
    focusAfterDelete?: () => HTMLElement | null | undefined;
  }
</script>

<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import * as AlertDialog from '$lib/components/ui/alert-dialog';
  import {t} from 'svelte-i18n-lingui';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {Switch} from '$lib/components/ui/switch';
  import FwMarkdown from '$lib/markdown/FwMarkdown.svelte';

  let subject = $state('');
  let description = $state<string>();
  let details = $state<string>();
  let warning = $state<string>();
  let dangerous = $state(false);
  let confirmed = $state(false);
  let focusAfterDelete: DeleteDialogOptions['focusAfterDelete'];
  let deleting = false;
  const subjectWithDescription = $derived(description ? `${subject}: ${description}` : subject);

  let open = $state(false);
  useBackHandler({addToStack: () => open, onBack: () => open = false, key: 'delete-dialog'});
  let requester: {
    resolve: (result: boolean) => void
  } | undefined = undefined;
  $effect(() => {
    if (!open && requester) resolve(false);
  });

  function confirm() {
    resolve(true);
  }

  function cancel() {
    resolve(false);
  }

  function resolve(shouldDelete: boolean) {
    deleting = shouldDelete;
    requester?.resolve(shouldDelete);
    requester = undefined;
    open = false;
  }

  function onCloseAutoFocus(event: Event) {
    if (!deleting || !focusAfterDelete) return;
    event.preventDefault();
    // the dialog closes before whoever opened it deletes the object
    setTimeout(() => focusAfterDelete?.()?.focus());
  }

  export function prompt(promptSubject: string, subjectDescription?: string, options?: DeleteDialogOptions): Promise<boolean> {
    if (requester) throw new Error('already prompting for a delete');
    return new Promise((resolve) => {
      requester = { resolve };
      subject = promptSubject;
      description = subjectDescription;
      details = options?.details;
      warning = options?.warning;
      dangerous = !!options?.isDangerous;
      confirmed = false;
      focusAfterDelete = options?.focusAfterDelete;
      deleting = false;
      open = true;
    });
  }
</script>

<AlertDialog.Root bind:open={open}>
  <AlertDialog.Content {onCloseAutoFocus}>
    <AlertDialog.Header>
      <AlertDialog.Title>{$t`Delete ${subject}`}</AlertDialog.Title>
    </AlertDialog.Header>
    <AlertDialog.Description>
      <div class="space-y-2">
        <p>
          {$t`Are you sure you want to delete ${subjectWithDescription}?`}
        </p>
        {#if warning}
          <p class="wrap-break-word font-medium text-foreground">{warning}</p>
        {/if}
        {#if details}
          <FwMarkdown md={details} />
        {/if}
      </div>
    </AlertDialog.Description>
    {#if dangerous}
      <div class="mt-4">
        <Switch label={$t`I understand that this can't be undone`} bind:checked={confirmed} />
      </div>
    {/if}
    <AlertDialog.Footer>
      <Button onclick={() => cancel()} variant="secondary">{$t`Don't delete`}</Button>
      <Button icon="i-mdi-trash-can-outline" variant="destructive" onclick={_ => confirm()} disabled={dangerous && !confirmed}>{$t`Delete ${subject}`}</Button>
    </AlertDialog.Footer>
  </AlertDialog.Content>
</AlertDialog.Root>
