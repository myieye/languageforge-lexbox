import type {DotNet} from '@microsoft/dotnet-js-interop';
import {flushSync} from 'svelte';
import {afterEach, beforeEach, expect, it, vi} from 'vitest';
import {featureFlags} from '$lib/feature-flags/feature-flags.svelte';
import {DotnetService} from '$lib/dotnet-types';
import {wrapInProxy} from './service-provider-dotnet';

const answer = [{id: 'a word'}];
const api = wrapInProxy({invokeMethodAsync: () => Promise.resolve(answer)} as unknown as DotNet.DotNetObject, DotnetService.MiniLcmApi);
const debug = vi.spyOn(console, 'debug');

beforeEach(() => debug.mockReset());
afterEach(() => {
  vi.unstubAllEnvs();
  featureFlags.channel = '';
});

it('gives the console nothing to keep in a release', async () => {
  vi.stubEnv('DEV', false);
  expect(await api.getEntries()).toBe(answer);
  expect(debug).toHaveBeenCalledTimes(2);
  expect(debug.mock.calls.flat().filter((x) => typeof x !== 'string')).toEqual([]);
});

it('shows what was sent and returned on the dev channel', async () => {
  vi.stubEnv('DEV', false);
  featureFlags.channel = 'dev';
  await api.getEntries();
  expect(debug.mock.calls.map(([, value]) => value as unknown)).toEqual([[], answer]);
});

it('does not run an effect again when the channel changes', () => {
  vi.stubEnv('DEV', false);
  let runs = 0;
  const stop = $effect.root(() => {
    $effect(() => {
      runs++;
      void api.getEntries();
    });
  });
  flushSync();
  featureFlags.channel = 'dev';
  flushSync();
  stop();
  expect(runs).toBe(1);
});
