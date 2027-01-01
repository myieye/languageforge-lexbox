import {on} from 'svelte/events';
import {createMediaUrl} from '$lib/components/audio/media-url';
import {loadRecording} from '$lib/components/audio/load-recording';
import {useProjectContext} from '$project/project-context.svelte';

type LoadRecording = (mediaUri: string) => Promise<Blob | undefined>;

/** Plays the recordings of rows, one at a time and only when asked. Nothing is read or downloaded before that. */
export class RowPlayer {
  readonly #load: LoadRecording;
  readonly #audio = new Audio();
  #asked = $state<string>();
  #state = $state<'loading' | 'playing' | 'failed'>();

  constructor(load: LoadRecording) {
    this.#load = load;
    this.#audio.onended = () => this.stop();
  }

  stateOf(mediaUri: string): 'loading' | 'playing' | 'failed' | undefined {
    return this.#asked === mediaUri ? this.#state : undefined;
  }

  toggle(mediaUri: string): void {
    const state = this.stateOf(mediaUri);
    this.stop();
    if (!state || state === 'failed') void this.#play(mediaUri);
  }

  /** Also gives up what is still being loaded. With an address only if that is the one. */
  stop(mediaUri?: string): void {
    if (mediaUri && this.#asked !== mediaUri) return;
    this.#asked = this.#state = undefined;
    this.#release();
  }

  #release(): void {
    this.#audio.pause();
    if (!this.#audio.src) return;
    URL.revokeObjectURL(this.#audio.src);
    this.#audio.removeAttribute('src');
  }

  #attempt = 0;
  async #play(mediaUri: string): Promise<void> {
    const attempt = ++this.#attempt;
    const isWanted = () => attempt === this.#attempt && this.#asked === mediaUri;
    this.#asked = mediaUri;
    this.#state = 'loading';
    let started = false;
    try {
      const recording = await this.#load(mediaUri);
      if (!recording || !isWanted()) return;
      const url = await createMediaUrl(recording);
      if (!isWanted()) return URL.revokeObjectURL(url);
      this.#audio.src = url;
      await this.#audio.play();
      started = true;
    } catch (error) {
      if (isWanted()) throw error; // stopping while it starts is no fault
    } finally {
      if (isWanted()) this.#state = started ? 'playing' : 'failed';
    }
  }
}

const symbol = Symbol.for('fw-lite-row-player');
export function useRowPlayer(): RowPlayer {
  const project = useProjectContext();
  return project.getOrAdd(symbol, () => {
    const player = new RowPlayer((mediaUri) => loadRecording(project.api, mediaUri));
    $effect(() => {
      const stopWhenHidden = on(document, 'visibilitychange', () => document.hidden && player.stop()); // not into a phone call
      return () => {
        stopWhenHidden();
        player.stop();
      };
    });
    return player;
  });
}
