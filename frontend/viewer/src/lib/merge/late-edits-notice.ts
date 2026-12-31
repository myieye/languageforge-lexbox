import {LeftOutEditKind} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/LeftOutEditKind';
import type {ILateEdits} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/ILateEdits';
import {AppNotification} from '$lib/notifications/notifications';
import {useProjectEventBus} from '$lib/services/event-bus';
import {entryBrowseParams} from '$lib/utils/search-params';
import {useViewService} from '$lib/views/view-service.svelte';
import {pt} from '$lib/views/view-text';
import {useProjectContext} from '$project/project-context.svelte';
import {navigate, useRouter} from 'svelte-routing';
import {gt} from 'svelte-i18n-lingui';
import {get} from 'svelte/store';
import {useMergeLabels} from './merge-labels';

/**
 * Says where the texts went that somebody wrote in a word while somebody else merged it, and which had no place there.
 * For the component that is there as long as the project is open.
 */
export function watchLateEdits() {
  const projectContext = useProjectContext();
  const viewService = useViewService();
  const labels = useMergeLabels();
  const {base} = useRouter();

  useProjectEventBus().onLateEditsOfMerged(({edits}) => {
    const isSameWord = (a: ILateEdits, b: ILateEdits) => a.mergedEntryId === b.mergedEntryId && a.entryId === b.entryId;
    edits.filter((edit, i) => edits.findIndex(other => isSameWord(other, edit)) === i)
      .forEach(first => void show(edits.filter(edit => isSameWord(edit, first))));
  });

  async function show(late: ILateEdits[]) {
    const [{mergedEntryId, entryId, headword}] = late;
    const entry = await projectContext.api.getEntry(entryId);
    if (!entry) return;
    const into = labels.word(entry);
    const leftOut = late.flatMap(edit => edit.leftOut).map(({kind, text = '?'}) => {
      switch (kind) {
        case LeftOutEditKind.LexemeForm: return pt(gt`lexeme form "${text}"`, gt`word "${text}"`, viewService.currentView);
        case LeftOutEditKind.PartOfSpeech: return pt(gt`grammatical info. "${text}"`, gt`part of speech "${text}"`, viewService.currentView);
        case LeftOutEditKind.Recording: return gt`a recording`;
      }
    });
    AppNotification.displayAction(
      mergedEntryId === entryId
        ? pt(gt`Senses of ${into} were combined while somebody edited them`, gt`Meanings of ${into} were combined while somebody edited them`, viewService.currentView)
        : gt`${headword} was merged into ${into} while somebody edited it`,
      {
        label: gt`Go to ${into}`,
        callback: () => {
          navigate(`${get(base).uri}/browse?${entryBrowseParams(entryId)}`);
          return {dismiss: true};
        },
      },
      {
        type: leftOut.length ? 'warning' : 'info',
        description: [
          late.some(edit => edit.takenAlong) && gt`The new texts are in ${into} now.`,
          leftOut.length && gt`Not taken over, because ${into} has its own: ${leftOut.join(', ')}`,
        ].filter(Boolean).join(' '),
      });
  }
}
