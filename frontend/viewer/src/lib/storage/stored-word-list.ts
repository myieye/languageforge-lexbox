import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {randomId} from '$lib/utils';

/** Below what a setting of the installed Windows app can hold: 8 KB, at two bytes a character */
const MAX_PART_LENGTH = 3500;

export interface WordListContent {
  /** The writing system of the prompts */
  language: string;
  prompts: string[];
}

export interface WordListPlace {
  index: number;
  open: boolean;
}

interface Header {
  id: string;
  language: string;
  parts: number;
}

/**
 * A list of words to collect and the place in it. In the preferences, because the web version has a new address, and so
 * an empty browser storage, at every start.
 */
export class StoredWordList {
  #header?: Header;

  constructor(private readonly key: string, private readonly backend: IPreferencesService) {}

  async load(): Promise<(WordListContent & WordListPlace) | undefined> {
    const header = this.#header = parse<Header>(await this.backend.get(this.key));
    if (!header) return undefined;
    const parts: string[] = [];
    for (let i = 0; i < header.parts; i++) parts.push((await this.backend.get(this.#partKey(header, i))) ?? '');
    const prompts = parts.join('').split('\n').filter(line => line);
    const place = parse<WordListPlace & {id: string}>(await this.backend.get(`${this.key}:place`));
    const isPlaceInThis = place?.id === header.id;
    return {language: header.language, prompts, index: isPlaceInThis ? place.index : 0, open: isPlaceInThis && place.open};
  }

  /** The old list counts until the new one is there as a whole */
  async replace({language, prompts}: WordListContent): Promise<void> {
    const old = this.#header;
    const parts = splitText(prompts.join('\n'));
    const header: Header = {id: randomId(), language, parts: parts.length};
    try {
      for (const [i, part] of parts.entries()) await this.backend.set(this.#partKey(header, i), part);
      await this.backend.set(this.key, JSON.stringify(header));
    } catch (error) {
      await this.#removeParts(header).catch(() => undefined);
      throw error;
    }
    this.#header = header;
    if (old) await this.#removeParts(old);
  }

  async setPlace({index, open}: WordListPlace): Promise<void> {
    if (this.#header) await this.backend.set(`${this.key}:place`, JSON.stringify({id: this.#header.id, index, open}));
  }

  #partKey({id}: Header, i: number): string {
    return `${this.key}:${id}:${i}`;
  }

  async #removeParts(header: Header): Promise<void> {
    for (let i = 0; i < header.parts; i++) await this.backend.remove(this.#partKey(header, i));
  }
}

function splitText(text: string): string[] {
  const parts: string[] = [];
  for (let start = 0; start < text.length;) {
    let end = start + MAX_PART_LENGTH;
    // Half a letter wouldn't survive the way to the backend
    if (/[\uD800-\uDBFF]/.test(text.charAt(end - 1))) end--;
    parts.push(text.slice(start, end));
    start = end;
  }
  return parts;
}

function parse<T>(json: string | undefined | null): T | undefined {
  try {
    return json ? JSON.parse(json) as T : undefined;
  } catch {
    return undefined;
  }
}
