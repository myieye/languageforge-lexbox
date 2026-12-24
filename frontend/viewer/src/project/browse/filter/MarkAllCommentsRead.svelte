<script lang="ts">
  import {tick} from 'svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import {resource} from 'runed';
  import * as AlertDialog from '$lib/components/ui/alert-dialog';
  import {Button} from '$lib/components/ui/button';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useProjectEventBus} from '$lib/services/event-bus';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {useBackHandler} from '$lib/utils/back-handler.svelte';
  import {findFirstTabbable} from '$lib/utils/tabbable';

  const {onDone}: {onDone: () => void} = $props();

  const api = useMiniLcmApi();
  const unreadCount = resource(() => api, () => api.countUnreadComments(undefined), {initialValue: 0});
  const eventBus = useProjectEventBus();
  eventBus.onCommentsChanged(() => void unreadCount.refetch());

  let root = $state<HTMLElement>();
  let open = $state(false);
  let saving = $state(false);
  useBackHandler({addToStack: () => open, onBack: () => open = false, key: 'mark-all-comments-read'});

  async function ask() {
    // opening a conversation marks it read without an event, so the count can be too high
    await unreadCount.refetch();
    // refetch() doesn't throw, and the old number may say that nothing is left
    if (unreadCount.error) throw unreadCount.error;
    if (unreadCount.current) {
      open = true;
      return;
    }
    // Only the count above the list is out of date. Nothing is written, as a comment could have arrived since.
    eventBus.notifyCommentsChanged();
    await finish();
  }

  async function markAllRead() {
    saving = true;
    try {
      await api.markAllCommentsRead();
      open = false;
      await finish();
      AppNotification.display($t`All comments marked as read`, {type: 'success', timeout: 'short'});
    } finally {
      saving = false;
    }
  }

  /** This button disappears, so the focus goes to the first control of the toolbar above it. */
  async function finish() {
    const toolbar = root?.previousElementSibling;
    onDone();
    await tick();
    findFirstTabbable(toolbar)?.focus();
  }
</script>

<div bind:this={root} class="-mt-1 mb-2 flex justify-end">
  <Button variant="ghost" size="xs" icon="i-mdi-check-all" onclick={ask}>{$t`Mark all as read`}</Button>
</div>

<AlertDialog.Root bind:open>
  <AlertDialog.Content>
    <AlertDialog.Header>
      <AlertDialog.Title>{$t`Mark all comments as read?`}</AlertDialog.Title>
    </AlertDialog.Header>
    <AlertDialog.Description>
      {$plural(unreadCount.current, {
        one: 'This marks # unread comment in the whole project as read, on this device only. You can\'t undo this.',
        other: 'This marks # unread comments in the whole project as read, on this device only. You can\'t undo this.',
      })}
    </AlertDialog.Description>
    <AlertDialog.Footer>
      <Button variant="secondary" onclick={() => open = false} disabled={saving}>{$t`Cancel`}</Button>
      <Button onclick={markAllRead} loading={saving}>{$t`Mark all as read`}</Button>
    </AlertDialog.Footer>
  </AlertDialog.Content>
</AlertDialog.Root>
