<script lang="ts">
  import {onDestroy, tick} from 'svelte';
  import {plural, t} from 'svelte-i18n-lingui';
  import {Button} from '$lib/components/ui/button';
  import {AppNotification} from '$lib/notifications/notifications';
  import {ConnectionLostError, unlessConnectionLost} from '$lib/services/backend-connection';
  import {useMiniLcmApi} from '$lib/services/service-provider';

  let {
    count,
    unreadComments = $bindable(false),
    onMarkedRead,
  }: {
    count: number;
    unreadComments: boolean;
    onMarkedRead?: () => void;
  } = $props();

  const api = useMiniLcmApi();
  let saving = $state(false);
  let dismissUndo: (() => void) | undefined;
  let destroyed = false;
  onDestroy(() => {
    destroyed = true;
    dismissUndo?.();
  });

  async function markAllRead(): Promise<void> {
    saving = true;
    let commentIds: string[];
    try {
      commentIds = await unlessConnectionLost(() => api.markAllCommentsRead());
    } catch (error) {
      if (error instanceof ConnectionLostError) return; // the app shows that; the button works again afterwards
      throw error;
    } finally {
      saving = false;
    }
    if (destroyed) return;
    unreadComments = false;
    await tick();
    onMarkedRead?.();
    if (commentIds.length) offerUndo(commentIds);
  }

  function offerUndo(commentIds: string[]): void {
    dismissUndo?.();
    dismissUndo = AppNotification.displayAction(
      $plural(commentIds.length, {one: '# comment marked as read', other: '# comments marked as read'}),
      {
        label: $t`Undo`,
        callback: () => {
          void undo(commentIds);
          return {dismiss: true};
        },
      },
    );
  }

  async function undo(commentIds: string[]): Promise<void> {
    try {
      await unlessConnectionLost(() => api.markCommentsUnread(commentIds));
    } catch (error) {
      if (!destroyed) offerUndo(commentIds);
      if (error instanceof ConnectionLostError) return;
      throw error;
    }
    unreadComments = true;
  }
</script>

{#if unreadComments && count > 0}
  <div class="mb-2 flex flex-wrap items-center gap-x-2 gap-y-1 rounded-md border bg-muted/50 px-3 py-2 text-sm text-muted-foreground">
    <p>{$plural(count, {one: '# unread comment', other: '# unread comments'})}</p>
    <Button class="ms-auto" variant="outline" size="sm" loading={saving} onclick={markAllRead}>
      {$t`Mark all as read`}
    </Button>
  </div>
{/if}
