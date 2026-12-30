import type {IEntry} from '$lib/dotnet-types';
import {flushSync} from 'svelte';
import {expect, it, vi} from 'vitest';
import {useLinkedEntries} from './linked-entries.svelte';

const getEntriesByIds = vi.fn((ids: string[]) => Promise.resolve(ids.map(id => ({id}) as IEntry)));
vi.mock('$lib/services/service-provider', () => ({useMiniLcmApi: () => ({getEntriesByIds})}));
vi.mock('$lib/services/event-bus', () => ({useProjectEventBus: () => ({onEntriesChanged: vi.fn()})}));

it('shows thousands of links without every loaded entry updating every link', async () => {
  const ids = Array.from({length: 5000}, (_, i) => `entry-${i}`);
  const shown = new Set<string>();
  const cleanup = $effect.root(() => {
    const entries = useLinkedEntries(() => ids);
    for (const id of ids) {
      $effect(() => {
        if (entries.get(id)) shown.add(id);
      });
    }
  });
  flushSync();
  const start = performance.now();
  await vi.waitFor(() => expect(shown.size).toBe(ids.length), {timeout: 60_000});
  const duration = performance.now() - start;
  cleanup();
  // About 100 ms, against 5 seconds when each entry is announced on its own
  expect(duration).toBeLessThan(1000);
}, 90_000);
