import {gt} from 'svelte-i18n-lingui';
import type {IEntry, ILeftOutPart} from '$lib/dotnet-types';
import {LeftOutPartKind} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useHistoryService} from '$lib/services/history-service';
import {useViewService} from '$lib/views/view-service.svelte';
import {pt} from '$lib/views/view-text';

/** Restores a deleted entry and tells the user about anything that could not come back. */
export function useRestoreEntry(): (entryId: string) => Promise<IEntry> {
  const historyService = useHistoryService();
  const viewService = useViewService();

  function describe({kind, name}: ILeftOutPart): string {
    const view = viewService.currentView;
    const labels: Record<LeftOutPartKind, string> = {
      [LeftOutPartKind.PartOfSpeech]: pt(gt`Grammatical info.`, gt`Part of speech`, view),
      [LeftOutPartKind.SemanticDomain]: gt`Semantic domain`,
      [LeftOutPartKind.Publication]: gt`Publication`,
      [LeftOutPartKind.ComplexFormType]: gt`Complex form type`,
      [LeftOutPartKind.Component]: gt`Component`,
      [LeftOutPartKind.ComplexForm]: pt(gt`Complex form`, gt`Part of`, view),
      [LeftOutPartKind.VariantOf]: gt`Variant of`,
      [LeftOutPartKind.Variant]: gt`Variant`,
    };
    return `${labels[kind]}: ${name || gt`Untitled`}`;
  }

  return async (entryId) => {
    const {entry, leftOut} = await historyService.restoreEntry(entryId);
    if (leftOut.length) {
      AppNotification.display(gt`Restored without these, because they no longer exist:`, {
        type: 'warning',
        timeout: 'long',
        description: leftOut.map(describe).join('\n'),
      });
    }
    return entry;
  };
}
