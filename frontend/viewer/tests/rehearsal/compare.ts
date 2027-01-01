import type {IEntry, IReversalEntry} from '../../src/lib/dotnet-types';

const lists = ['entries?count=1000000', 'parts-of-speech', 'semantic-domains', 'publications', 'complex-form-types', 'morph-types'];
/** What only release 2 has. The last two are routes of the rehearsal branch. */
const newLists = ['variant-types', 'rehearsal/custom-fields', 'rehearsal/reversal-entries'];
const newKeys = ['variantOf', 'variants', 'customFields'];

/** Every object of a project, by its list and id */
export type Content = Map<string, unknown>;

/** Reads a whole project, from a url like http://localhost:5000/api/mini-lcm/Harmony/sena-3 */
export async function readContent(url: string, all: boolean): Promise<Content> {
  const content: Content = new Map();
  for (const list of all ? [...lists, ...newLists] : lists) {
    for (const item of await getJson(`${url}/${list}`) as {id: string}[]) {
      const key = `${list.split('?')[0].replace('rehearsal/', '')} ${item.id}`;
      if (content.has(key)) throw new Error(`${url} has ${key} twice`);
      content.set(key, item);
    }
  }
  const writingSystems = await getJson(`${url}/writing-systems`) as Record<string, {wsId: string}[]>;
  for (const [kind, all] of Object.entries(writingSystems)) {
    all.forEach((ws, index) => content.set(`${kind} ${ws.wsId}`, {...ws, index}));
  }
  if (content.size < 100) throw new Error(`${url} has only ${content.size} objects`);
  return content;
}

async function getJson(url: string): Promise<unknown> {
  const response = await fetch(url);
  if (!response.ok) throw new Error(`${url}: ${response.status} ${(await response.text()).slice(0, 500)}`);
  // The ids of files come from their path, which differs in a copy
  return JSON.parse((await response.text()).replaceAll(/sil-media:\/\/[^"]+/g, 'sil-media')) as unknown;
}

export function entriesOf(content: Content): IEntry[] {
  return [...content].filter(([key]) => key.startsWith('entries ')).map(([, entry]) => entry as IEntry);
}

export function reversalsOf(content: Content): IReversalEntry[] {
  return [...content].filter(([key]) => key.startsWith('reversal-entries ')).map(([, entry]) => entry as IReversalEntry);
}

/** What an app from before release 2 can show of it */
export function withoutRelease2(content: Content): Content {
  const old: Content = new Map();
  for (const [key, value] of content) {
    if (newLists.some(list => key.startsWith(`${list.replace('rehearsal/', '')} `))) continue;
    old.set(key, JSON.parse(JSON.stringify(value, (k, v: unknown) => newKeys.includes(k) ? undefined : v)));
  }
  return old;
}

/** One line per value that differs */
export function differences(a: Content, b: Content): string[] {
  const found: string[] = [];
  for (const key of new Set([...a.keys(), ...b.keys()])) compare(key, a.get(key), b.get(key), found);
  return found.sort();
}

function compare(path: string, a: unknown, b: unknown, found: string[]): void {
  if (a === b) return;
  if (isObject(a) && isObject(b) && Array.isArray(a) === Array.isArray(b)) {
    for (const key of new Set([...Object.keys(a), ...Object.keys(b)])) compare(`${path}.${key}`, a[key], b[key], found);
    return;
  }
  found.push(`${path}: ${short(a)} | ${short(b)}`);
}

function isObject(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function short(value: unknown): string {
  return (JSON.stringify(value) ?? 'nothing').slice(0, 160);
}
