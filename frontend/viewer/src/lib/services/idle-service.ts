import {IsIdle, useEventListener, watch} from 'runed';
import {getContext, hasContext, setContext} from 'svelte';

const symbol = Symbol.for('fw-lite-idle-service');
const IDLE_TIMEOUT_MS = 5 * 60 * 1000;

export function useIdleService(): IdleService {
  if (hasContext(symbol)) return getContext(symbol);
  const service = new IdleService();
  setContext(symbol, service);
  return service;
}

/**
 * For fields that hold back the save while the user is typing: calls commit when the user goes idle, hides the page
 * or closes it. A hidden app can be killed without its fields ever losing focus (e.g. on Android).
 * Commit runs inside the event, because nothing deferred is sure to run once the page is closing. It can run more than
 * once, so it must do nothing when there's nothing new.
 */
export function commitWhenAway(commit: () => void): void {
  const idleService = useIdleService();
  watch(
    () => idleService.isIdle,
    (isIdle) => {
      if (isIdle) commit();
    },
  );
  useEventListener(
    () => document,
    'visibilitychange',
    () => {
      if (document.visibilityState === 'hidden') commit();
    },
  );
  // Not pagehide: in the browser version Blazor drops the connection to .NET in its own, earlier pagehide listener,
  // and the page only becomes hidden after that.
  useEventListener(() => window, 'beforeunload', commit);
}

export class IdleService {
  constructor() {
    this.#isIdle = new IsIdle({ timeout: IDLE_TIMEOUT_MS });
  }

  #isIdle: IsIdle;

  get isIdle() { return this.#isIdle.current; }
}
