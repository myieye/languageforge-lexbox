import type {IEntryOutline, IMiniLcmJsInvokable} from '$lib/dotnet-types';

const PAGE_SIZE = 2000;

/** All words of the project, by id */
export async function readEntryOutlines(
  api: Pick<IMiniLcmJsInvokable, 'countEntries' | 'getEntryOutlines'>,
  onProgress?: (progress: {done: number; total: number}) => void,
): Promise<Map<string, IEntryOutline>> {
  const outlines = new Map<string, IEntryOutline>();
  const total = await api.countEntries(undefined, undefined);
  let last = '';
  for (let done = 0; ;) {
    onProgress?.({done, total});
    // Each page begins with the last word of the one before
    const page = await api.getEntryOutlines(done, PAGE_SIZE + 1);
    // They are sorted by id. After a delete the rest moves up, so go back, or some would be skipped.
    if (done && (!page.length || page[0].id > last)) {
      done -= PAGE_SIZE;
      continue;
    }
    page.forEach(outline => outlines.set(outline.id, outline));
    if (page.length <= PAGE_SIZE) return outlines;
    last = page[PAGE_SIZE].id;
    done += PAGE_SIZE;
  }
}
