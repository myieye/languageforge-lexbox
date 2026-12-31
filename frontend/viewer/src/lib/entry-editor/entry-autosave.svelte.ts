import {createContext, untrack} from 'svelte';
import {gt} from 'svelte-i18n-lingui';
import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
import {isMediaUri} from '$lib/activity/change-summary';
import {ReplacedTextFields, replacedTextFields} from '$lib/components/stomp/replaced-text-fields';
import {AppNotification} from '$lib/notifications/notifications';
import {useViewService} from '$lib/views/view-service.svelte';
import {useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {Autosave, type Removed} from './autosave.svelte';
import {replacedTexts, type ReplacedText} from './replaced-texts';

type EntryAutosave = Autosave<ReadonlyDeep<IEntry>>;

const [useEntryAutosave, setEntryAutosave] = createContext<EntryAutosave>();
export {useEntryAutosave};

export function initEntryAutosave(): void {
  const project = useProjectContext();
  const notifyNotSaved = useNotifyNotSaved();
  const fields = replacedTextFields.set(new ReplacedTextFields());
  const notifyReplaced = useNotifyReplaced();
  async function saveOverNewer(before: ReadonlyDeep<IEntry>, after: ReadonlyDeep<IEntry>): Promise<IEntry> {
    const {saved, replaced} = await project.api.updateEntryOverNewer(before as IEntry, after as IEntry);
    if (replaced) fields.show(replacedTexts(before, after, replaced), (texts) => notifyReplaced(after, texts));
    return saved;
  }
  const autosave = new Autosave<ReadonlyDeep<IEntry>>({
    // The type too: a FieldWorks project and its copy share their code and ids.
    storageKey: () => untrack(() => `entry:${project.projectType}:${project.projectCode}`),
    user: () => untrack(() => project.projectData?.lastUserId),
    load: (id) => project.api.getEntry(id),
    save: async (before, after, onlyIfUnchanged) => onlyIfUnchanged
      ? await project.api.updateEntryIfUnchanged(before as IEntry, after as IEntry) ?? undefined
      : saveOverNewer(before, after),
    onNotSaved: notifyNotSaved,
  });
  setEntryAutosave(autosave);
  // The view is shown before the project is open
  $effect(() => {
    if (project.maybeApi) untrack(() => autosave.start());
  });
}

/** For when a view closes that said an edit still waits for the connection. */
export function useWarnIfUnsaved(): (entry: ReadonlyDeep<IEntry>) => void {
  const autosave = useEntryAutosave();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  return (entry) => {
    if (!autosave.interrupted || !autosave.hasUnsaved(entry.id)) return;
    const title = writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) || gt`Untitled`;
    AppNotification.display(
      gt`Your last changes to "${title}" are not saved yet. They will be saved when the connection is back.`,
      {type: 'warning', timeout: 'long'},
    );
  };
}

/** For texts that no field on the screen can show, e.g. because another word was opened */
function useNotifyReplaced(): (edited: ReadonlyDeep<IEntry>, replaced: ReplacedText[]) => void {
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  const join = (texts: string[]) => texts.map((text) => (isMediaUri(text) ? gt`Recording` : text)).join('\n');
  return (edited, replaced) => {
    if (!replaced.length) return;
    const headword = writingSystemService.viewBestHeadword(edited, viewService.currentView) || gt`Untitled`;
    const text = join(replaced.map(({text}) => text).filter(Boolean));
    if (text) AppNotification.error(gt`Your changes to "${headword}" replaced something that was changed somewhere else`, text, text, `replaced-${edited.id}-${text}`);
    const kept = replaced.filter(({text}) => !text);
    if (kept.length) {
      AppNotification.display(gt`Part of "${headword}" was cleared somewhere else. Your text is kept.`, {
        type: 'warning',
        timeout: 'long',
        description: join(kept.map(({own}) => own)),
      });
    }
  };
}

export function useNotifyNotSaved(): (edited: ReadonlyDeep<IEntry>, typedTexts: string[], removed?: Removed) => () => void {
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  return (edited, typedTexts, removed) => {
    const headword = writingSystemService.viewBestHeadword(edited, viewService.currentView) || gt`Untitled`;
    const text = typedTexts.join('\n');
    const title =
      removed === 'all' ? gt`"${headword}" was deleted while you were changing it`
      : removed === 'part' ? gt`Part of "${headword}" was removed or moved while you were changing it`
      : gt`Some of your last changes to "${headword}" were not saved`;
    // A field that is removed is reported at once, and again when its text is saved.
    return AppNotification.error(title, text, text, `not-saved-${edited.id}-${text}`);
  };
}
