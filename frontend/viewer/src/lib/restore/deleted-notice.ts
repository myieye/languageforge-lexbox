import {gt} from 'svelte-i18n-lingui';
import type {IEntry} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useHistoryService} from '$lib/services/history-service';
import {useProjectContext} from '$project/project-context.svelte';
import {useRestoreEntry} from './use-restore-entry';
import {useOpenNotice} from './open-notice';

/** For a deletion that leaves nothing on the screen: says what was deleted, and offers to restore it until it is closed. If Activity can restore it too, also only until another entry is deleted. */
export function useDeletedNotice() {
  const projectContext = useProjectContext();
  const historyService = useHistoryService();
  const restoreEntry = useRestoreEntry();
  const openNotice = useOpenNotice();

  return {
    /** Call it before the deletion. Without a history, the entry can only be added again from what is known of it now. */
    async prepare(entryId: string, headword: string): Promise<() => void> {
      const {api} = projectContext;
      const known = historyService.loaded ? undefined : await api.getEntry(entryId);
      return () => show(entryId, headword, known);
    },
  };

  function show(entryId: string, headword: string, known: IEntry | undefined) {
    // Keeps a right-to-left word from reordering the sentence around it
    const name = `\u2068${headword}\u2069`;
    let restoring = false;

    async function restore() {
      if (restoring) return;
      restoring = true;
      try {
        await restoreEntry(entryId, known);
        AppNotification.display(gt`${name} was restored`, {type: 'success', timeout: 'short'});
      } finally {
        restoring = false;
      }
    }

    const isOnlyWay = !historyService.loaded;
    openNotice.show(entryId, () => AppNotification.displayAction(gt`${name} was deleted`, {
      label: gt`Restore`,
      callback: () => void restore(),
    }, {
      // The same text as in RestoreNote. Once is enough: several notices have to fit on a phone
      description: projectContext.projectType === 'fwdata' && AppNotification.spreadCount === 0
        ? gt`Restore adds what FieldWorks Lite shows. Information that only exists in FieldWorks Classic, such as pronunciations, the creation date and links from texts, can't come back.`
        : undefined,
      spread: isOnlyWay,
    }), {isOnlyWay});
  }
}
