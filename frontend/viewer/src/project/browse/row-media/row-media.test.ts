import {beforeEach, describe, expect, it, vi} from 'vitest';
import type {IMiniLcmJsInvokable} from '$lib/dotnet-types';
import {RowPhotos} from './row-photos.svelte';
import {RowPlayer} from './row-player.svelte';

vi.mock('$lib/components/audio/media-url', () => ({createMediaUrl: (blob: Blob) => Promise.resolve(URL.createObjectURL(blob))}));

const revoked: string[] = [];

beforeEach(() => {
  revoked.length = 0;
  let made = 0;
  URL.createObjectURL = () => `blob:${++made}`;
  URL.revokeObjectURL = (url) => void revoked.push(url);
});

describe('RowPhotos', () => {
  function setup() {
    const reads: string[] = [];
    const getFileStream = (uri: string, download: boolean) => {
      expect(download).toBe(false);
      reads.push(uri);
      return Promise.resolve(uri === 'elsewhere' ? {} : {stream: {stream: () => Promise.resolve(new Response('x').body)}});
    };
    return {reads, photos: new RowPhotos(() => ({getFileStream}) as unknown as IMiniLcmJsInvokable)};
  }
  const {signal} = new AbortController();

  it('reads a photo once, and asks again for one that was not on this device', async () => {
    const {photos, reads} = setup();
    expect(await photos.load('a', signal)).toBe(await photos.load('a', signal));
    expect(await photos.load('elsewhere', signal)).toBeUndefined();
    await photos.load('elsewhere', signal);
    expect(reads).toEqual(['a', 'elsewhere', 'elsewhere']);
  });

  it('never reads for a row that went away while it waited', async () => {
    const {photos, reads} = setup();
    const gone = new AbortController();
    const waiting = ['a', 'b', 'c'].map((uri) => photos.load(uri, signal));
    const late = photos.load('d', gone.signal);
    gone.abort();
    await Promise.all(waiting);
    expect(await late).toBeUndefined();
    expect(reads).toEqual(['a', 'b', 'c']);
  });

  it('forgets the photos that were not shown for longest', async () => {
    const {photos} = setup();
    const first = await photos.load('photo 0', signal);
    const second = await photos.load('photo 1', signal);
    for (let i = 2; i < 200; i++) await photos.load(`photo ${i}`, signal);
    expect(photos.kept('photo 0')).toBe(first);
    await photos.load('one more', signal);
    expect(revoked).toEqual([second]);
    expect(photos.kept('photo 0')).toBe(first);
    expect(photos.kept('photo 1')).toBeUndefined();
  });
});

describe('RowPlayer', () => {
  it('does not play what was stopped or replaced while it was loading', async () => {
    const play = vi.spyOn(HTMLMediaElement.prototype, 'play').mockResolvedValue();
    vi.spyOn(HTMLMediaElement.prototype, 'pause').mockReturnValue();
    const loads = new Map<string, () => void>();
    const player = new RowPlayer((uri) => new Promise((resolve) => loads.set(uri, () => resolve(new Blob()))));
    async function arrives(uri: string) {
      loads.get(uri)!();
      await new Promise((resolve) => setTimeout(resolve, 20));
    }

    player.toggle('a');
    expect(player.stateOf('a')).toBe('loading');
    player.stop('a');
    await arrives('a');
    expect(play).not.toHaveBeenCalled();

    player.toggle('a');
    player.toggle('b');
    await arrives('b');
    await arrives('a');
    expect(play).toHaveBeenCalledTimes(1);
    expect([player.stateOf('a'), player.stateOf('b')]).toEqual([undefined, 'playing']);
    player.stop('a'); // a row that went away stops only its own
    expect(player.stateOf('b')).toBe('playing');
  });
});
