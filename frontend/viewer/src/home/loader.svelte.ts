/** After this long a server gets a sentence and a way to try again instead of placeholders. */
export const SLOW_AFTER_MS = 10_000;

/** Loads a value again and again. The last value stays until a new one arrives, and only the newest request counts. */
export class Loader<T, Args extends unknown[] = []> {
  value = $state.raw<T>();
  loading = $state(false);
  /** Still waiting after SLOW_AFTER_MS */
  slow = $state(false);
  failed = $state(false);

  #newest = 0;
  #newestLoad: Promise<void> | undefined;

  constructor(private readonly fetch: (...args: Args) => Promise<T>) {}

  /** Done when the newest request is, so that the caller finds its result in here. */
  load(...args: Args): Promise<void> {
    return this.#newestLoad = this.#load(++this.#newest, args);
  }

  async #load(request: number, args: Args): Promise<void> {
    const isNewest = () => request === this.#newest;
    this.loading = true;
    this.slow = false;
    const timer = setTimeout(() => { if (isNewest()) this.slow = true; }, SLOW_AFTER_MS);
    try {
      const value = await this.fetch(...args);
      if (!isNewest()) return this.#newestLoad;
      this.value = value;
      this.failed = false;
    } catch (error) {
      if (!isNewest()) return this.#newestLoad;
      this.failed = true;
      throw error;
    } finally {
      clearTimeout(timer);
      if (isNewest()) this.loading = this.slow = false;
    }
  }
}
