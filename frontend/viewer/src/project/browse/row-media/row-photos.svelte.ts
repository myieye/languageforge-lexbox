import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {guessMimeType} from '$lib/media-manager/media-file-utils';
import {useProjectContext} from '$project/project-context.svelte';

/** Sharp at 48px on a phone, and some 10 kB instead of the megabytes of the photo */
const THUMBNAIL_WIDTH = 192;
const MAX_KEPT = 200;
const MAX_AT_ONCE = 3;

/** Small versions of the photos of the rows on screen. Only of those that are on this device: a list never downloads anything. */
export class RowPhotos {
  readonly #getApi: () => IMiniLcmJsInvokable;
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- each row keeps its own address
  readonly #urls = new Map<string, string>();
  readonly #waiting: {signal: AbortSignal; start: () => void}[] = [];
  #running = 0;

  constructor(getApi: () => IMiniLcmJsInvokable) {
    this.#getApi = getApi;
  }

  kept(mediaUri: string): string | undefined {
    const url = this.#urls.get(mediaUri);
    if (!url) return undefined;
    this.#urls.delete(mediaUri);
    this.#urls.set(mediaUri, url); // the last ones used are kept
    return url;
  }

  /** The address of the small photo, or undefined if it isn't on this device or the row went away before its turn. */
  async load(mediaUri: string, signal: AbortSignal): Promise<string | undefined> {
    await this.#turn(signal);
    try {
      return signal.aborted ? undefined : (this.kept(mediaUri) ?? (await this.#load(mediaUri)));
    } finally {
      this.#running--;
      this.#next();
    }
  }

  dispose(): void {
    for (const url of this.#urls.values()) URL.revokeObjectURL(url);
    this.#urls.clear();
  }

  #turn(signal: AbortSignal): Promise<void> {
    return new Promise((resolve) => {
      this.#waiting.push({signal, start: resolve});
      this.#next();
    });
  }

  #next(): void {
    while (this.#running < MAX_AT_ONCE && this.#waiting.length) {
      this.#running++;
      this.#waiting.pop()!.start(); // the last row that appeared is the one that is looked at
    }
  }

  async #load(mediaUri: string): Promise<string | undefined> {
    const file = await this.#getApi().getFileStream(mediaUri, false);
    if (!file.stream) return undefined;
    const headers = file.fileName ? {'Content-Type': guessMimeType(file.fileName)} : undefined;
    const photo = await new Response(await file.stream.stream(), {headers}).blob();
    const url = this.kept(mediaUri) ?? URL.createObjectURL(await shrink(photo));
    this.#urls.set(mediaUri, url);
    if (this.#urls.size > MAX_KEPT) {
      const [oldest, oldUrl] = this.#urls.entries().next().value!;
      URL.revokeObjectURL(oldUrl);
      this.#urls.delete(oldest);
    }
    return url;
  }
}

async function shrink(photo: Blob): Promise<Blob> {
  try {
    const bitmap = await createImageBitmap(photo, {resizeWidth: THUMBNAIL_WIDTH, resizeQuality: 'medium'});
    const canvas = new OffscreenCanvas(bitmap.width, bitmap.height);
    canvas.getContext('2d')!.drawImage(bitmap, 0, 0);
    bitmap.close();
    return await canvas.convertToBlob({type: 'image/webp', quality: 0.8});
  } catch {
    return photo; // such as an SVG
  }
}

const symbol = Symbol.for('fw-lite-row-photos');
export function useRowPhotos(): RowPhotos {
  const project = useProjectContext();
  return project.getOrAdd(symbol, () => {
    const photos = new RowPhotos(() => project.api);
    $effect(() => () => photos.dispose());
    return photos;
  });
}
