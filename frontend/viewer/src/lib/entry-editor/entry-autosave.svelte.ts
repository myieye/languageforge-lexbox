import {createContext} from 'svelte';
import {gt} from 'svelte-i18n-lingui';
import type {ReadonlyDeep} from 'type-fest';

import type {IEntry} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useMiniLcmApi} from '$lib/services/service-provider';
import {useViewService} from '$lib/views/view-service.svelte';
import {useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {Autosave} from './autosave.svelte';

type EntryAutosave = Autosave<ReadonlyDeep<IEntry>>;

const [useEntryAutosave, setEntryAutosave] = createContext<EntryAutosave>();
export {useEntryAutosave};

export function initEntryAutosave(): void {
  const api = useMiniLcmApi();
  const {projectType, projectCode} = useProjectContext();
  const notifyNotSaved = useNotifyNotSaved();
  setEntryAutosave(new Autosave<ReadonlyDeep<IEntry>>({
    // The type too: a FieldWorks project and its copy share their code and ids.
    storageKey: `entry:${projectType}:${projectCode}`,
    load: (id) => api.getEntry(id),
    save: (before, after) => api.updateEntry(before as IEntry, after as IEntry),
    onNotSaved: notifyNotSaved,
  }));
}

export function useNotifyNotSaved(): (edited: ReadonlyDeep<IEntry>, typedTexts: string[]) => void {
  const writingSystemService = useWritingSystemService();
  const viewService = useViewService();
  return (edited, typedTexts) => {
    const headword = writingSystemService.viewBestHeadword(edited, viewService.currentView);
    const text = typedTexts.join('\n');
    AppNotification.error(gt`Some of your last changes to "${headword}" were not saved`, text, text);
  };
}
