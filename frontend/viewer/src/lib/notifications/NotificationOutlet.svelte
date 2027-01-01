<script lang="ts">
  import {AppNotification} from './notifications';
  import {notificationOffset, watchNotifications} from './notification-offset.svelte';
  import {giveFocusBack} from './give-focus-back';
  import {useEventBus} from '$lib/services/event-bus';
  import type {IAppUpdateEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IAppUpdateEvent';
  import type {IUserNotificationEvent} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/IUserNotificationEvent';
  import {FwEventType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/FwEventType';
  import {UserNotificationType} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/UserNotificationType';
  import {UserNotificationDuration} from '$lib/dotnet-types/generated-types/FwLiteShared/Events/UserNotificationDuration';
  import {UpdateResult} from '$lib/dotnet-types/generated-types/FwLiteShared/AppUpdate/UpdateResult';
  import {t} from 'svelte-i18n-lingui';
  import {isDialogOpen} from '$lib/components/ui/dialog-shared/dialog-shared-root.svelte';
  import {Toaster} from '$lib/components/ui/sonner';
  import {openReleaseUrl} from '$lib/updates/utils';
  import {useUpdateService} from '$lib/services/service-provider';

  const notificationTypes = {
    [UserNotificationType.Plain]: 'plain',
    [UserNotificationType.Success]: 'success',
    [UserNotificationType.Error]: 'error',
    [UserNotificationType.Info]: 'info',
    [UserNotificationType.Warning]: 'warning',
  } as const;

  const notificationDurations = {
    [UserNotificationDuration.Min]: 'min',
    [UserNotificationDuration.Short]: 'short',
    [UserNotificationDuration.Long]: 'long',
    [UserNotificationDuration.Infinite]: 'infinite',
  } as const;

  let outlet = $state<HTMLElement>();
  $effect(() => outlet && watchNotifications(outlet));

  const eventBus = useEventBus();
  // A pile only opens under a mouse, and shows three. Spread out, they would lie over the buttons of a dialog.
  let isSpread = $state(false);
  $effect(() => {
    const canSpread = AppNotification.spreadCount > 1 && !isDialogOpen();
    // Only once they are back in their corner after a dialog: sonner measures them wrongly if they arrive there spread out
    const frame = canSpread ? requestAnimationFrame(() => isSpread = true) : undefined;
    return () => {
      if (frame) cancelAnimationFrame(frame);
      isSpread = false;
    };
  });

  // Only a background download we announced needs a failure toast; the update dialog reports its own
  let backgroundDownloadStarted = false;

  eventBus.onEventType<IAppUpdateEvent>(FwEventType.AppUpdate, event => {
    if (event.result == UpdateResult.Started) {
      backgroundDownloadStarted = true;
      AppNotification.display($t`Downloading update in the background. We'll let you know when it's ready.`, {
        type: 'info',
        timeout: 'long',
      });
    } else if (event.result == UpdateResult.Failed && backgroundDownloadStarted) {
      AppNotification.display($t`Update failed to install.`, 'error');
    } else if (event.result == UpdateResult.ManualUpdateRequired) {
      AppNotification.displayAction($t`A new version of FieldWorks Lite is available.`, {
        callback: () => {
          void openReleaseUrl(event.release);
        },
        label: $t`Download`
      });
    } else if (event.result == UpdateResult.Success) {
      AppNotification.displayAction(
        $t`FieldWorks Lite has been updated. Restart to finish installing.`,
        {
          label: $t`Restart`,
          callback: () => {
            void useUpdateService().restartToApplyUpdate();
          },
        },
        {type: 'info'}
      );
    }
  }, {includeLast: true});

  eventBus.onEventType<IUserNotificationEvent>(FwEventType.UserNotification, event => {
    const {message, description, notificationType, duration, clipboardText} = event;
    if (notificationType === UserNotificationType.Error && clipboardText) {
      AppNotification.error(message, description, clipboardText);
    } else {
      AppNotification.display(message, {
        type: notificationTypes[notificationType],
        timeout: notificationDurations[duration],
        description,
        // A save that fails at every edit says the same each time
        id: message,
      });
    }
  });
</script>

<!--
Notifications wait while the app is in the background and, like under the mouse, while the keyboard is in one:
sonner only knows about the mouse.

Prevent dialogs from disabling clicking on toasts
and prevent those clicks from dismissing the dialog.

Error notifications stay until they are closed, so they must not lie over a dialog's buttons,
which are at its bottom and top right. Phones show them in full width, so there they start below the close button.
-->
<div class="contents" bind:this={outlet}>
  <Toaster
    position={isDialogOpen() ? 'top-left' : 'bottom-right'}
    offset={{bottom: 24 + notificationOffset.bottom}}
    mobileOffset={isDialogOpen() ? {top: '4rem'} : {bottom: 16 + notificationOffset.bottom}}
    class="pointer-events-auto"
    expand={isSpread}
    visibleToasts={isSpread ? 6 : 3}
    onpointerdown={e => {e.stopPropagation();}}
    pauseWhenPageIsHidden
    onfocusin={e => {
      giveFocusBack(e);
      if ((e.target as Element).matches(':focus-visible')) e.currentTarget.dispatchEvent(new MouseEvent('mouseenter'));
    }}
    onfocusout={e => {
      if (!e.currentTarget.contains(e.relatedTarget as Node | null)) e.currentTarget.dispatchEvent(new MouseEvent('mouseleave', {clientX: -9}));
    }}
  />
</div>
