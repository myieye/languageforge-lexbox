import type {IEntry, IMiniLcmJsInvokable} from '$lib/dotnet-types';

type Api = Pick<IMiniLcmJsInvokable, 'getEntriesByIds'>;

function linksUp(entry: IEntry): string[] {
  return [...entry.components.map(c => c.componentEntryId), ...entry.variantOf.map(v => v.mainEntryId)];
}

async function leadsTo(api: Api, from: IEntry, to: IEntry): Promise<boolean> {
  const seen = new Set([from.id]);
  // The direct link between the two goes away, so it doesn't count
  let next = linksUp(from).filter(id => id !== to.id);
  while (next.length) {
    if (next.includes(to.id)) return true;
    next.forEach(id => seen.add(id));
    const entries = await api.getEntriesByIds(next);
    next = [...new Set(entries.flatMap(linksUp))].filter(id => !seen.has(id));
  }
  return false;
}

/** Whether one is a part or variant of the other through any number of other words. The backend refuses to merge those. */
export async function areLinkedThroughOthers(api: Api, a: IEntry, b: IEntry): Promise<boolean> {
  return await leadsTo(api, a, b) || await leadsTo(api, b, a);
}
