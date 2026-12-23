import {useEventListener} from 'runed';

// Only the web version has a connection to lose: FwLiteWeb's App.razor raises these. In the apps the backend is in-process.
const LOST = 'fwlite-connection-lost';
const RESTORED = 'fwlite-connection-restored';
const CLOSING = 'fwlite-page-closing';

let lost = false;
window.addEventListener(LOST, () => (lost = true));
window.addEventListener(RESTORED, () => (lost = false));

export function isConnectionLost(): boolean {
  return lost;
}

export class ConnectionLostError extends Error {}

/** Blazor never settles a call whose connection drops, so this rejects with ConnectionLostError then. */
export async function unlessConnectionLost<T>(call: () => Promise<T>): Promise<T> {
  if (lost) throw new ConnectionLostError();
  let onLost!: () => void;
  const connectionLost = new Promise<never>((_, reject) => {
    onLost = () => reject(new ConnectionLostError());
    window.addEventListener(LOST, onLost);
  });
  try {
    return await Promise.race([call(), connectionLost]);
  } finally {
    window.removeEventListener(LOST, onLost);
  }
}

/** The last moment to send something. By pagehide, Blazor has stopped sending. */
export function onPageClosing(callback: () => void): void {
  useEventListener(() => window, CLOSING, callback);
}

export function onConnectionLost(callback: () => void): void {
  useEventListener(() => window, LOST, callback);
}

export function onConnectionRestored(callback: () => void): void {
  useEventListener(() => window, RESTORED, callback);
}
