import {forgetDrafts, hasDrafts} from '$lib/utils/try-storage';

interface Place {
  has: (project: string) => boolean | Promise<boolean>;
  forget: (project: string) => void | Promise<void>;
}

/** Everything that was typed or recorded and isn't in its project yet, whoever it is from. A new place that keeps such things belongs in here. */
const places: Place[] = [
  {has: hasDrafts, forget: forgetDrafts},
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
