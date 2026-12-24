import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {Loader, SLOW_AFTER_MS} from './loader.svelte';

function deferredLoader() {
  const requests: PromiseWithResolvers<string>[] = [];
  const loader = new Loader(() => {
    const request = Promise.withResolvers<string>();
    requests.push(request);
    return request.promise;
  });
  return {loader, requests};
}

describe('Loader', () => {
  beforeEach(() => void vi.useFakeTimers());
  afterEach(() => void vi.useRealTimers());

  it('keeps the old value while it loads again', async () => {
    const {loader, requests} = deferredLoader();
    const first = loader.load();
    requests[0].resolve('one');
    await first;

    const second = loader.load();
    expect(loader).toMatchObject({value: 'one', loading: true});
    requests[1].resolve('two');
    await second;
    expect(loader).toMatchObject({value: 'two', loading: false});
  });

  it('ignores the answer to an older request', async () => {
    const {loader, requests} = deferredLoader();
    const older = loader.load();
    const newer = loader.load();
    requests[0].resolve('old');
    await vi.advanceTimersByTimeAsync(0);
    expect(loader).toMatchObject({value: undefined, loading: true});
    requests[1].resolve('new');
    await Promise.all([older, newer]);
    expect(loader.value).toBe('new');
  });

  it.each(['resolve', 'reject'] as const)('an older request is done when the newest one is (%s)', async (settle) => {
    const {loader, requests} = deferredLoader();
    const valueWhenDone = loader.load().then(() => loader.value);
    const newer = loader.load();
    requests[0][settle]('old');
    await vi.advanceTimersByTimeAsync(0);
    requests[1].resolve('new');
    await newer;
    expect(await valueWhenDone).toBe('new');
    expect(loader.failed).toBe(false);
  });

  it('turns slow, and takes a late answer all the same', async () => {
    const {loader, requests} = deferredLoader();
    const loading = loader.load();
    vi.advanceTimersByTime(SLOW_AFTER_MS - 1);
    expect(loader.slow).toBe(false);
    vi.advanceTimersByTime(1);
    expect(loader.slow).toBe(true);
    requests[0].resolve('late');
    await loading;
    expect(loader).toMatchObject({value: 'late', slow: false, loading: false});
  });

  it('waits the full time again after another try', () => {
    const {loader} = deferredLoader();
    void loader.load();
    vi.advanceTimersByTime(SLOW_AFTER_MS);
    void loader.load();
    expect(loader.slow).toBe(false);
    vi.advanceTimersByTime(SLOW_AFTER_MS);
    expect(loader.slow).toBe(true);
  });

  it('reports a failure, passes the error on and recovers', async () => {
    const {loader, requests} = deferredLoader();
    const failing = loader.load();
    requests[0].reject(new Error('broken'));
    await expect(failing).rejects.toThrow('broken');
    expect(loader).toMatchObject({failed: true, loading: false});

    const retry = loader.load();
    expect(loader.failed).toBe(true);
    requests[1].resolve('ok');
    await retry;
    expect(loader).toMatchObject({failed: false, value: 'ok'});
  });
});
