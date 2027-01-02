import type {IProjectModel} from '$lib/dotnet-types';
import type {ICombinedProjectsService} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/ICombinedProjectsService';
import {forgetKeptAudio, hasKeptAudio} from '$lib/components/audio/kept-audio';
import {forgetKeptDrafts, hasKeptDrafts} from '$lib/entry-editor/kept-drafts';
import {forgetDrafts, hasDrafts} from '$lib/utils/try-storage';
import {forgetWords, hasUnsavedWords} from '$project/add-words/unsaved-words';

interface Place {
  has: (project: string) => boolean | Promise<boolean>;
  forget: (project: string) => void | Promise<void>;
}

/** Everything that was typed or recorded and isn't in its project yet, whoever it is from. A new place that keeps such things belongs in here. */
const places: Place[] = [
  {has: hasDrafts, forget: forgetDrafts},
  {has: hasKeptDrafts, forget: forgetKeptDrafts},
  {has: hasUnsavedWords, forget: forgetWords},
  {has: hasKeptAudio, forget: forgetKeptAudio},
];

type ProjectType = 'crdt' | 'fwdata';

/** Its deletion takes this away too, so ask before. */
export async function hasUnsavedOnDevice(type: ProjectType, code: string): Promise<boolean> {
  return (await Promise.all(places.map(async ({has}) => await has(`${type}:${code}`)))).some(Boolean);
}

/** Once a project is deleted, or it would turn up in the next one with this code. */
export async function forgetUnsavedOnDevice(type: ProjectType, code: string): Promise<void> {
  await Promise.all(places.map(async ({forget}) => await forget(`${type}:${code}`)));
}

type ProjectsService = Pick<ICombinedProjectsService, 'deleteProject' | 'localProjects'>;

/** What isn't saved goes with the project, also if only the rest of its files can't be deleted. If the project stays, that stays too. */
export async function deleteProjectAndUnsaved(service: ProjectsService, code: string): Promise<void> {
  noteDeletion(code);
  try {
    await service.deleteProject(code);
  } catch (error) {
    if ((await localProjects(service)).some((project) => project.crdt && project.code === code)) forgetDeletion(code);
    throw error;
  }
  await finishDeletion(code);
}

/** The window can be closed before a deletion is done. So whoever lists the projects does the rest, before one can be downloaded again. */
export async function localProjects(service: Pick<ProjectsService, 'localProjects'>): Promise<IProjectModel[]> {
  const projects = await service.localProjects();
  const deleted = notedDeletions().filter((code) => !projects.some((project) => project.crdt && project.code === code));
  await Promise.all(deleted.map(finishDeletion));
  return projects;
}

async function finishDeletion(code: string): Promise<void> {
  await forgetUnsavedOnDevice('crdt', code);
  forgetDeletion(code);
}

const NOTE = 'deleting-project:';

function notedDeletions(): string[] {
  return inLocalStorage((storage) => Array.from({length: storage.length}, (_, i) => storage.key(i)!).filter((key) => key.startsWith(NOTE)).map((key) => key.slice(NOTE.length))) ?? [];
}

function noteDeletion(code: string): void {
  inLocalStorage((storage) => storage.setItem(NOTE + code, ''));
}

/** Also for a project that is opened: it wasn't deleted after all */
export function forgetDeletion(code: string): void {
  inLocalStorage((storage) => storage.removeItem(NOTE + code));
}

function inLocalStorage<R>(action: (storage: Storage) => R): R | undefined {
  try {
    return action(localStorage);
  } catch (error) {
    console.warn('Local storage is full or blocked', error);
  }
}
