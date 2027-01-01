import {createContext, untrack} from 'svelte';
import {gt} from 'svelte-i18n-lingui';
import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
import {isMediaUri} from '$lib/activity/change-summary';
import {ReplacedTextFields, replacedTextFields} from '$lib/components/stomp/replaced-text-fields';
import {AppNotification} from '$lib/notifications/notifications';
import {findMergedInto} from '$lib/merge/merge-undo.svelte';
import {useSaveHandler} from '$lib/services/save-event-service.svelte';
import {useViewService} from '$lib/views/view-service.svelte';
import {useCustomFieldService, useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {Autosave, type Removed} from './autosave.svelte';
import {changedTexts} from './merge-edit';
import {replacedTexts, type ReplacedText} from './replaced-texts';

type EntryAutosave = Autosave<ReadonlyDeep<IEntry>>;

const [useEntryAutosave, setEntryAutosave] = createContext<EntryAutosave>();
export {useEntryAutosave};

type SaveOverNewer = (before: ReadonlyDeep<IEntry>, after: ReadonlyDeep<IEntry>) => Promise<IEntry>;
/** Saves an edit that wins over what somebody else wrote since `before`, and shows the user the texts that it replaced */
const [useSaveOverNewer, setSaveOverNewer] = createContext<SaveOverNewer>();
export {useSaveOverNewer};

export function initEntryAutosave(): void {
  const project = useProjectContext();
  const notifyNotSaved = useNotifyNotSaved();
  const saveHandler = useSaveHandler();
  const fields = replacedTextFields.set(new ReplacedTextFields());
  const notifyReplaced = useNotifyReplaced();
  const customFields = useCustomFieldService();
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  async function saveOverNewer(before: ReadonlyDeep<IEntry>, after: ReadonlyDeep<IEntry>): Promise<IEntry> {
    const {saved, replaced} = await project.api.updateEntryOverNewer(before as IEntry, after as IEntry);
    const isSingle = (fieldId: string) => !!customFields.find(fieldId)?.single;
    if (replaced) fields.show(replacedTexts(before, after, replaced, isSingle), (texts) => notifyReplaced(after, texts));
    return saved;
  }
  setSaveOverNewer(saveOverNewer);
  const autosave = new Autosave<ReadonlyDeep<IEntry>>({
    // The type too: a FieldWorks project and its copy share their code and ids.
    storageKey: () => untrack(() => `entry:${project.projectType}:${project.projectCode}`),
    user: () => untrack(() => project.projectData?.lastUserId),
    load: (id) => project.api.getEntry(id),
    mergedInto: async (id) => {
      const into = await findMergedInto(project.api, id);
      return into?.entry && (writingSystemService.viewBestHeadwordWithHomograph(into.entry, viewService.currentView)
        || unwrittenName(into.entry, writingSystemService.vernacular));
    },
    // Merging waits for running saves
    save: (before, after, onlyIfUnchanged) => saveHandler.handleSave(async () => onlyIfUnchanged
      ? await project.api.updateEntryIfUnchanged(before as IEntry, after as IEntry) ?? undefined
      : saveOverNewer(before, after)),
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
    const title = writingSystemService.viewBestHeadwordWithHomograph(entry, viewService.currentView) || unwrittenName(entry, writingSystemService.vernacular);
    AppNotification.display(
      gt`Your last changes to "${title}" are not saved yet. They will be saved when the connection is back. Don't close this page until then.`,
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
    const headword = writingSystemService.viewBestHeadword(edited, viewService.currentView) || unwrittenName(edited, writingSystemService.vernacular);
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

let notSaved: {id: string, texts: string[], dismiss: () => void}[] = [];

export function useNotifyNotSaved(): (edited: ReadonlyDeep<IEntry>, typedTexts: string[], removed?: Removed) => () => void {
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  return (edited, typedTexts, removed) => {
    const headword = writingSystemService.viewBestHeadword(edited, viewService.currentView) || unwrittenName(edited, writingSystemService.vernacular);
    const text = typedTexts.join('\n');
    const title =
      typeof removed === 'object' ? gt`"${headword}" was merged into "${removed.mergedInto}" while you were changing it`
      : removed === 'all' ? gt`"${headword}" was deleted while you were changing it. Your last changes were not saved.`
      : removed === 'part' ? gt`Part of "${headword}" was removed or moved while you were changing it. Your changes to that part were not saved.`
      : gt`Some of your last changes to "${headword}" were not saved`;
    // A field that is removed is reported at once, and again when its text is saved.
    const dismiss = AppNotification.error(title, text, text, `not-saved-${edited.id}-${text}`);
    const message = {id: edited.id, texts: typedTexts, dismiss};
    notSaved.push(message);
    return () => {
      notSaved = notSaved.filter(other => other !== message);
      dismiss();
    };
  };
}

/** Closes the messages about text that has been saved after all. */
export function dismissNotSaved(saved: ReadonlyDeep<IEntry>): void {
  const savedTexts = changedTexts(undefined, saved);
  notSaved = notSaved.filter(({id, texts, dismiss}) => {
    if (id !== saved.id || !texts.every(text => savedTexts.includes(text))) return true;
    dismiss();
    return false;
  });
}
