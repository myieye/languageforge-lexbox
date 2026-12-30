import type {IPreferencesService} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {logError} from '$lib/errors/global-errors';
import {unlessConnectionLost} from '$lib/services/backend-connection';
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
    const header = await this.#readHeader();
    if (!header) return undefined;
    const parts = await Promise.all(Array.from({length: header.parts}, (_, i) => this.#get(this.#partKey(header, i))));
    const prompts = parts.join('').split('\n').filter(line => line);
    const place = parse<WordListPlace>(await this.#get(this.#placeKey(header)));
    this.#header = header;
    return {language: header.language, prompts, index: place?.index ?? 0, open: place?.open ?? false};
  }

  /** The old list counts until the new one is there as a whole */
  async replace({language, prompts}: WordListContent): Promise<void> {
    const old = await this.#readHeader(); // another window may have replaced it
    const parts = splitText(prompts.join('\n'));
    const header: Header = {id: randomId(), language, parts: parts.length};
    try {
      for (const [i, part] of parts.entries()) await this.#set(this.#partKey(header, i), part);
      await this.#set(this.key, JSON.stringify(header));
    } catch (error) {
      await this.#remove(header).catch(() => undefined);
      throw error;
    }
    this.#header = header;
    if (old) await this.#remove(old).catch(logError);
  }

  async setPlace({index, open}: WordListPlace): Promise<void> {
    if (this.#header) await this.#set(this.#placeKey(this.#header), JSON.stringify({index, open}));
  }

  #partKey({id}: Header, i: number): string {
    return `${this.key}:${id}:${i}`;
  }

  /** Of each list its own: a window that still goes through an older one would lose the place in this one */
  #placeKey({id}: Header): string {
    return `${this.key}:${id}:place`;
  }

  async #readHeader(): Promise<Header | undefined> {
    return parse<Header>(await this.#get(this.key));
  }

  async #remove(header: Header): Promise<void> {
    const keys = [...Array.from({length: header.parts}, (_, i) => this.#partKey(header, i)), this.#placeKey(header)];
    for (const key of keys) await unlessConnectionLost(() => this.backend.remove(key));
  }

  #get(key: string): Promise<string | undefined> {
    return unlessConnectionLost(async () => (await this.backend.get(key)) ?? undefined);
  }

  #set(key: string, value: string): Promise<void> {
    return unlessConnectionLost(() => this.backend.set(key, value));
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
