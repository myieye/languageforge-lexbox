import {LeftOutEditKind} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/LeftOutEditKind';
import type {ILateEdits} from '$lib/dotnet-types/generated-types/LcmCrdt/Merging/ILateEdits';
import {AppNotification} from '$lib/notifications/notifications';
import {useProjectEventBus} from '$lib/services/event-bus';
import {confirmLeave} from '$lib/utils/leave-guard';
import {entryBrowseParams} from '$lib/utils/search-params';
import {useViewService} from '$lib/views/view-service.svelte';
import {pt} from '$lib/views/view-text';
import {useProjectContext} from '$project/project-context.svelte';
import {navigate, useRouter} from 'svelte-routing';
import {gPlural, gt} from 'svelte-i18n-lingui';
import {get} from 'svelte/store';
import {useMergeLabels} from './merge-labels';

const maxMessages = 3;
const maxMissing = 5;

/**
 * Says where the texts went that somebody wrote in a word while somebody else merged it, and which had no place there.
 * Not everybody has heard of merging, so it says what that means.
 * For the component that is there as long as the project is open.
 */
export function watchLateEdits() {
  const projectContext = useProjectContext();
  const viewService = useViewService();
  const labels = useMergeLabels();
  const {base} = useRouter();

  useProjectEventBus().onLateEditsOfMerged(({edits}) => {
    const words = edits.filter((edit, i) => edits.findIndex(other => isSameWord(other, edit)) === i).map(first => edits.filter(edit => isSameWord(edit, first)));
    if (words.length > maxMessages) showTogether(words);
    else words.forEach(late => void show(late));
  });

  function isSameWord(a: ILateEdits, b: ILateEdits): boolean {
    return a.mergedEntryId === b.mergedEntryId && a.entryId === b.entryId;
  }

  /** What isn't in the other word, because that has its own */
  function leftOut(late: ILateEdits[]): string {
    return late.flatMap(edit => edit.leftOut).map(({kind, text = '?'}) => {
      switch (kind) {
        case LeftOutEditKind.LexemeForm: return pt(gt`lexeme form "${text}"`, gt`word "${text}"`, viewService.currentView);
        case LeftOutEditKind.PartOfSpeech: return pt(gt`grammatical info. "${text}"`, gt`part of speech "${text}"`, viewService.currentView);
        case LeftOutEditKind.Recording: return gt`a recording`;
      }
    }).join(', ');
  }

  async function show(late: ILateEdits[]) {
    const [{mergedEntryId, entryId, headword}] = late;
    const entry = await projectContext.api.getEntry(entryId);
    if (!entry) return;
    const into = labels.word(entry);
    const isSameWord = mergedEntryId === entryId;
    const missing = leftOut(late);
    display(
      isSameWord
        ? pt(gt`Senses of ${into} were combined`, gt`Meanings of ${into} were combined`, viewService.currentView)
        : gt`${headword} was merged into ${into}`,
      pt(gt`Go to entry`, gt`Go to word`, viewService.currentView),
      `browse?${entryBrowseParams(entryId)}`,
      !!missing,
      isSameWord
        ? gt`Somebody decided that they are the same, while they were still being edited.`
        : gt`Somebody decided that they are the same word, while ${headword} was still being edited.`,
      late.some(edit => edit.takenAlong) && gt`The new texts are in ${into} now. Please check them.`,
      missing && gt`Not added, because ${into} has its own: ${missing}`);
  }

  /** So that the messages don't cover the page. All that was added is in the history */
  function showTogether(words: ILateEdits[][]) {
    const missing = words.map(late => [late[0].headword, leftOut(late)]).filter(([, texts]) => texts).map(([headword, texts]) => `${headword} (${texts})`);
    display(
      pt(gPlural(words.length, {one: '# entry was merged into another', other: '# entries were merged into others'}),
        gPlural(words.length, {one: '# word was merged into another', other: '# words were merged into others'}), viewService.currentView),
      gt`Go to activity`,
      'activity',
      !!missing.length,
      gt`Somebody decided that they are the same as other words, while they were still being edited.`,
      words.flat().some(edit => edit.takenAlong) && gt`The new texts are in those words now. Please check them.`,
      missing.length && gt`Not added, because the other word has its own: ${[...missing.slice(0, maxMissing), ...missing.length > maxMissing ? ['...'] : []].join(', ')}`);
  }

  function display(message: string, label: string, path: string, isWarning: boolean, ...description: (string | false | 0)[]) {
    const dismiss = AppNotification.displayAction(message, {
      label,
      callback: () => void confirmLeave().then(leaves => {
        if (!leaves) return;
        dismiss();
        navigate(`${get(base).uri}/${path}`);
      }),
    }, {type: isWarning ? 'warning' : 'info', description: description.filter(Boolean).join(' ')});
  }
}
