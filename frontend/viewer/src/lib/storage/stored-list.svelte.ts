import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';

/** Below what a setting of the installed Windows app can hold: 8 KB, at two bytes a character */
const MAX_PART_LENGTH = 3500;

/** Many short texts without spaces. Kept in numbered parts, because one setting can't hold them all. */
export class StoredList {
  #parts = $state.raw<string[][]>([]);
  #loaded = $state(false);
  #queue: Promise<unknown>;

  readonly items = $derived(this.#parts.flat());

  constructor(private readonly key: string, private readonly backend: IPreferencesService) {
    this.#queue = this.#load().finally(() => this.#loaded = true);
  }

  get loaded(): boolean {
    return this.#loaded;
  }

  add(item: string): Promise<void> {
    return this.#change(parts => {
      if (parts.some(part => part.includes(item))) return [];
      const last = parts.length - 1;
      if (last >= 0 && [...parts[last], item].join(' ').length <= MAX_PART_LENGTH) parts[last] = [...parts[last], item];
      else parts.push([item]);
      return [parts.length - 1];
    });
  }

  remove(items: readonly string[]): Promise<void> {
    return this.#change(parts => parts.flatMap((part, i) => {
      if (!part.some(item => items.includes(item))) return [];
      parts[i] = part.filter(item => !items.includes(item));
      return [i];
    }));
  }

  /** One after the other, and each on what is stored now, because another window may have written too */
  #change(change: (parts: string[][]) => number[]): Promise<void> {
    const done = this.#queue.catch(() => undefined).then(async () => {
      await this.#load();
      const parts = [...this.#parts];
      const changed = change(parts);
      // An empty part stays, as a space: reading stops at the first one that isn't there
      for (const i of changed) await this.backend.set(`${this.key}:${i}`, parts[i].join(' ') || ' ');
      this.#parts = parts;
    });
    this.#queue = done;
    return done;
  }

  async #load(): Promise<void> {
    const parts: string[][] = [];
    for (let i = 0; ; i++) {
      const value = await this.backend.get(`${this.key}:${i}`);
      if (!value) break;
      parts.push(value.split(' ').filter(item => item));
    }
    this.#parts = parts;
  }
}
