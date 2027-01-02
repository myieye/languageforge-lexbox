import {gt} from 'svelte-i18n-lingui';
import type {IEntry, IExampleSentence, ISense} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useHistoryService} from '$lib/services/history-service';
import {pt} from '$lib/views/view-text';
import {useViewService} from '$lib/views/view-service.svelte';
import {useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {sayRestored, useReportLeftOut} from './report-left-out';
import {useRestoreEntry} from './use-restore-entry';
import {useOpenNotice} from './open-notice';

/** For a deletion that leaves nothing on the screen: says what was deleted, and offers to restore it. */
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
        sayRestored(headword);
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
        ? gt`Restore adds what FieldWorks Lite shows, except allomorphs. Information that only exists in FieldWorks Classic, such as pronunciations, the creation date and links from texts, can't come back.`
        : isOnlyWay ? undefined : gt`You can also restore it later in Activity.`,
      timeout: isOnlyWay ? 'infinite' : 'long',
      spread: isOnlyWay,
    }), {isOnlyWay});
  }
}

/** The same for a sense or an example, which is only gone from its entry. Without a history it can't be restored, so nothing is said. */
export function useDeletedPartNotice() {
  const historyService = useHistoryService();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const reportLeftOut = useReportLeftOut();
  const openNotice = useOpenNotice();

  /** Call it when the deletion is saved */
  return ({entry, sense, example}: {entry: IEntry, sense?: ISense, example?: IExampleSentence}): void => {
    const part = example ?? sense;
    if (!part || !historyService.loaded) return;
    let restoring = false;

    async function restore(partId: string) {
      if (restoring) return;
      restoring = true;
      try {
        reportLeftOut((await historyService.restorePart(partId)).leftOut);
        if (name) sayRestored(name);
        openNotice.dismiss(partId);
      } finally {
        restoring = false;
      }
    }

    const title = example ? gt`Example deleted` : pt(gt`Sense deleted`, gt`Meaning deleted`, viewService.currentView);
    const name = example ? writingSystemService.firstSentenceOrTranslationVal(example) : writingSystemService.firstDefOrGlossVal(sense);
    openNotice.show(entry.id, () => AppNotification.displayAction(title, {
      label: gt`Restore`,
      callback: () => void restore(part.id),
    }, {description: [name, gt`You can also restore it later in Activity.`].filter(Boolean).join('\n'), timeout: 'long'}), {partId: part.id});
  };
}
