import {IsIdle, useEventListener} from 'runed';
import {getContext, hasContext, setContext, untrack} from 'svelte';

import {onConnectionLost, onPageClosing} from './backend-connection';

const symbol = Symbol.for('fw-lite-idle-service');
const IDLE_TIMEOUT_MS = 5 * 60 * 1000;

export function useIdleService(): IdleService {
  if (hasContext(symbol)) return getContext(symbol);
  const service = new IdleService();
  setContext(symbol, service);
  return service;
}

export class IdleService {
  constructor() {
    this.#isIdle = new IsIdle({ timeout: IDLE_TIMEOUT_MS });
  }

  #isIdle: IsIdle;

  /**
   * Calls back when the user goes idle and when the page is hidden, reloaded, closed or cut off. A hidden page can be
   * killed without its focused field ever blurring (e.g. on Android). Synchronous, as a closing page runs nothing later.
   */
  onLeaving(callback: () => void): void {
    $effect(() => {
      if (this.#isIdle.current) untrack(callback);
    });
    useEventListener(() => document, 'visibilitychange', () => {
      if (document.visibilityState === 'hidden') callback();
    });
    useEventListener(() => window, ['beforeunload', 'pagehide'], callback);
    onPageClosing(callback);
    onConnectionLost(callback);
  }
}
