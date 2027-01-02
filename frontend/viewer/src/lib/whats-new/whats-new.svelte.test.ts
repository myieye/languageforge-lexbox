import {existsSync, readFileSync} from 'node:fs';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {PreferenceKey} from '$lib/dotnet-types/generated-types/FwLiteShared/Services';
import {releasedBefore, whatsNewEntries, type WhatsNewEntry} from './entries';
import {seenKey, WhatsNew} from './whats-new.svelte';

const preferences = vi.hoisted(() => ({get: vi.fn(), set: vi.fn()}));
vi.mock('$lib/services/service-provider', () => ({tryUseService: () => preferences}));

let stored: Record<string, string>;
function version(...ids: string[]): WhatsNewEntry[] {
  return ids.map(id => ({id, headline: id}));
}

async function start(...entries: WhatsNewEntry[]): Promise<WhatsNew> {
  const whatsNew = new WhatsNew(entries);
  await whatsNew.load();
  return whatsNew;
}

function ids(entries: readonly WhatsNewEntry[]): string[] {
  return entries.map(entry => entry.id);
}

beforeEach(() => {
  stored = {[PreferenceKey.AppLastUrl]: '/project/abc/browse'};
  // null and not undefined, as the .NET host answers
  preferences.get.mockImplementation((key: string) => Promise.resolve(stored[key] ?? null));
  preferences.set.mockImplementation((key: string, value: string) => {
    stored[key] = value;
    return Promise.resolve();
  });
});

afterEach(() => {
  history.replaceState(null, '', '/');
  vi.restoreAllMocks();
});

describe('WhatsNew', () => {
  it('is quiet on the first start ever, and announces only what comes later', async () => {
    delete stored.AppLastUrl;
    const first = await start(...version('b', 'a'));
    expect(first.announce).toBe(false);
    expect(first.new).toEqual([]);
    expect(ids(first.earlier)).toEqual(['b', 'a']);

    stored.AppLastUrl = '/';
    expect((await start(...version('b', 'a'))).announce).toBe(false);
    expect(ids((await start(...version('c', 'b', 'a'))).new)).toEqual(['c']);
  });

  it('announces to people who used a version without this feature', async () => {
    const whatsNew = await start(...version('b', 'a'));
    expect(whatsNew.announce).toBe(true);
    expect(ids(whatsNew.new)).toEqual(['b', 'a']);
  });

  it('does not call new what these people already had', async () => {
    const whatsNew = await start(...version('new', ...releasedBefore));
    expect(ids(whatsNew.new)).toEqual(['new']);
    expect(ids(whatsNew.earlier)).toEqual(releasedBefore);
  });

  it('keeps announcing until the user looks, then stops for good', async () => {
    await start(...version('a'));
    const whatsNew = await start(...version('a'));
    expect(whatsNew.announce).toBe(true);

    await whatsNew.markSeen();
    whatsNew.stopAnnouncing();
    expect(whatsNew.announce).toBe(false);
    expect(ids(whatsNew.new)).toEqual(['a']);

    const next = await start(...version('a'));
    expect(next.announce).toBe(false);
    expect(next.new).toEqual([]);
  });

  it('collects everything from skipped versions, then fills up with earlier headlines to ten', async () => {
    stored[seenKey] = 'a b c d e f g h i';
    const whatsNew = await start(...version('n3', 'n2', 'n1', 'i', 'h', 'g', 'f', 'e', 'd', 'c', 'b', 'a'));
    expect(ids(whatsNew.new)).toEqual(['n3', 'n2', 'n1']);
    expect(ids(whatsNew.earlier)).toEqual(['i', 'h', 'g', 'f', 'e', 'd', 'c']);
  });

  it('shows every new headline, even more than ten', async () => {
    const many = Array.from({length: 12}, (_, i) => `n${i}`);
    stored[seenKey] = 'old';
    const whatsNew = await start(...version(...many, 'old'));
    expect(ids(whatsNew.new)).toEqual(many);
    expect(whatsNew.earlier).toEqual([]);
  });

  it('is quiet after going back to an older version, and after returning', async () => {
    stored[seenKey] = 'a b';
    const older = await start(...version('a'));
    expect(older.announce).toBe(false);
    await older.markSeen();
    expect((await start(...version('b', 'a'))).announce).toBe(false);
  });

  it('finds an entry that was added between or below seen ones', async () => {
    stored[seenKey] = 'c a';
    expect(ids((await start(...version('c', 'b', 'a'))).new)).toEqual(['b']);
  });

  it('is quiet when a release adds no entry, or when there are none at all', async () => {
    stored[seenKey] = 'a';
    expect((await start(...version('a'))).announce).toBe(false);
    const empty = await start();
    expect(empty.announce).toBe(false);
    expect(empty.earlier).toEqual([]);
  });

  it('shows and stores nothing in Paratext', async () => {
    history.replaceState(null, '', '/paratext/project/abc/browse');
    expect((await start(...version('a'))).announce).toBe(false);
    expect(stored[seenKey]).toBeUndefined();
  });

  it('is quiet when the preferences fail', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {});
    preferences.get.mockRejectedValue(new Error('no host'));
    const whatsNew = await start(...version('a'));
    expect(whatsNew.announce).toBe(false);
    preferences.set.mockRejectedValue(new Error('no host'));
    await expect(whatsNew.markSeen()).resolves.toBeUndefined();
  });
});

describe('whatsNewEntries', () => {
  it('has unique ids without spaces', () => {
    const all = ids(whatsNewEntries);
    expect(new Set(all).size).toBe(all.length);
    for (const id of all) expect(id).toMatch(/^[a-z0-9-]+$/);
  });

  it('has short headlines', () => {
    for (const {headline} of whatsNewEntries) expect(headline.length, headline).toBeLessThanOrEqual(75);
  });

  it('links to pages that exist', () => {
    for (const {docs} of whatsNewEntries) {
      if (!docs) continue;
      const [page, heading] = docs.split('#');
      const file = ['md', 'mdx'].map(ext => `../../docs/site/${page}.${ext}`).find(path => existsSync(path));
      expect(file, docs).toBeDefined();
      if (!heading) continue;
      const anchors = [...readFileSync(file!, 'utf8').matchAll(/^#+ (.+)$/gm)]
        .map(([, text]) => /\{\/\* #([\w-]+) \*\/\}/.exec(text)?.[1] ?? text.toLowerCase().replace(/[^\p{L}\p{N}\s-]/gu, '').trim().replace(/\s/g, '-'));
      expect(anchors, docs).toContain(heading);
    }
  });
});
