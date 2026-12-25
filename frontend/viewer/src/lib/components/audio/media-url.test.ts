import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {FwLitePlatform} from '$lib/dotnet-types/generated-types/FwLiteShared/FwLitePlatform';

describe('blobMediaUrlsWork', () => {
  beforeEach(() => {
    vi.resetModules(); // the answer is kept for the session
    vi.useFakeTimers();
    vi.stubGlobal(
      'Audio',
      class {
        removeAttribute() {}
      },
    ); // never answers, like the Mac app
    URL.createObjectURL = () => 'blob:probe';
    URL.revokeObjectURL = () => {};
  });
  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  async function msUntilAnswer(os: FwLitePlatform) {
    // eslint-disable-next-line @typescript-eslint/naming-convention
    vi.stubGlobal('lexbox', {ServiceProvider: {tryGetService: () => ({os})}});
    const {blobMediaUrlsWork} = await import('./media-url');
    const start = Date.now();
    let answer: boolean | undefined;
    void blobMediaUrlsWork().then((works) => (answer = works));
    for (let ms = 0; answer === undefined && ms < 5000; ms += 100) await vi.advanceTimersByTimeAsync(ms ? 100 : 0);
    expect(answer).toBe(false);
    return Date.now() - start;
  }

  it('answers at once in the Mac app', async () => {
    expect(await msUntilAnswer(FwLitePlatform.Mac)).toBe(0);
  });

  it('gives a blob time to load everywhere else', async () => {
    expect(await msUntilAnswer(FwLitePlatform.iOS)).toBe(1500);
  });
});
