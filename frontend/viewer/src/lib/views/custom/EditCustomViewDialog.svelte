<script lang="ts">
  import * as Dialog from '$lib/components/ui/dialog';
  import {t} from 'svelte-i18n-lingui';
  import CustomViewForm from './CustomViewForm.svelte';
  import type {ICustomView} from '$lib/dotnet-types';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';

  interface Props {
    open: boolean;
    value: ICustomView;
    onSave: (result: ICustomView) => void | Promise<void>;
  }

  let {open = $bindable(), value, onSave}: Props = $props();
  let form = $state<CustomViewForm>();
  // Back takes this dialog off the back stack, so it goes on again if the user keeps editing
  useBackHandler({
    addToStack: () => open && !form?.isConfirmingLeave(),
    onBack: () => form?.leave(),
    key: 'edit-custom-view-dialog',
  });

  async function handleSave(result: ICustomView) {
    await onSave(result);
    open = false;
  }

  function handleCancel() {
    open = false;
  }
</script>

<Dialog.Root bind:open={() => open, (value) => { if (value) open = true; else form?.leave(); }}>
  <Dialog.Content class="max-w-5xl" interactOutsideBehavior="ignore" escapeKeydownBehavior="ignore">
    <Dialog.Header>
      <Dialog.Title>{$t`Edit custom view`}</Dialog.Title>
    </Dialog.Header>
    <CustomViewForm
      bind:this={form}
      {value}
      submitLabel={$t`Save view`}
      onSubmit={handleSave}
      onCancel={handleCancel}
    />
  </Dialog.Content>
</Dialog.Root>
