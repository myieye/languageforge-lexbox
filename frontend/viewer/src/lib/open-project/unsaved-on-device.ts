import type {ICombinedProjectsService} from '$lib/dotnet-types/generated-types/FwLiteShared/Projects/ICombinedProjectsService';
import {forgetKeptAudio, hasKeptAudio} from '$lib/components/audio/kept-audio';
import {forgetDrafts, hasDrafts} from '$lib/utils/try-storage';
import {forgetWords, hasUnsavedWords} from '$project/add-words/unsaved-words';

interface Place {
  has: (project: string) => boolean | Promise<boolean>;
  forget: (project: string) => void | Promise<void>;
}

/** Everything that was typed or recorded and isn't in its project yet, whoever it is from. A new place that keeps such things belongs in here. */
const places: Place[] = [
  {has: hasDrafts, forget: forgetDrafts},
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

/** What isn't saved goes with the project, also if only the rest of its files can't be deleted. If the project stays, that stays too. */
export async function deleteProjectAndUnsaved(service: Pick<ICombinedProjectsService, 'deleteProject' | 'localProjects'>, code: string): Promise<void> {
  try {
    await service.deleteProject(code);
  } catch (error) {
    if (!(await service.localProjects()).some((project) => project.crdt && project.code === code)) await forgetUnsavedOnDevice('crdt', code);
    throw error;
  }
  await forgetUnsavedOnDevice('crdt', code);
}
