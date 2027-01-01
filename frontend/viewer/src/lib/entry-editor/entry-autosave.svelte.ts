import {createContext, untrack} from 'svelte';
import {gt} from 'svelte-i18n-lingui';
import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useSaveHandler} from '$lib/services/save-event-service.svelte';
import {useViewService} from '$lib/views/view-service.svelte';
import {useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {Autosave} from './autosave.svelte';
import {changedTexts} from './merge-edit';

type EntryAutosave = Autosave<ReadonlyDeep<IEntry>>;

const [useEntryAutosave, setEntryAutosave] = createContext<EntryAutosave>();
export {useEntryAutosave};

export function initEntryAutosave(): void {
  const project = useProjectContext();
  const notifyNotSaved = useNotifyNotSaved();
  const saveHandler = useSaveHandler();
  const autosave = new Autosave<ReadonlyDeep<IEntry>>({
    // The type too: a FieldWorks project and its copy share their code and ids.
    storageKey: () => untrack(() => `entry:${project.projectType}:${project.projectCode}`),
    load: (id) => project.api.getEntry(id),
    // Merging waits for running saves
    save: (before, after) => saveHandler.handleSave(() => project.api.updateEntry(before as IEntry, after as IEntry)),
    onNotSaved: notifyNotSaved,
  });
  setEntryAutosave(autosave);
  // The view is shown before the project is open
  $effect(() => {
    if (project.maybeApi) untrack(() => autosave.start());
  });
}

export function useNotifyNotSaved(): (edited: ReadonlyDeep<IEntry>, typedTexts: string[]) => () => void {

let notSaved: {id: string, texts: string[], dismiss: () => void}[] = [];

  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  return (edited, typedTexts) => {
    const headword = writingSystemService.viewBestHeadword(edited, viewService.currentView);
    const text = typedTexts.join('\n');
    return AppNotification.error(gt`Some of your last changes to "${headword}" were not saved`, text, text);
    notSaved.push({id: edited.id, texts: typedTexts, dismiss});
    const dismiss = AppNotification.error(gt`Some of your last changes to "${headword}" were not saved`, text, text);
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
