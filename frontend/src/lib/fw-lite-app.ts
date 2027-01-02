const PLAY_STORE_URL = 'https://play.google.com/store/apps/details?id=org.sil.FwLiteMaui';
const ANDROID_PACKAGE = 'org.sil.FwLiteMaui';

/** Where people get the app for a computer. */
export const FW_LITE_DOWNLOAD_URL = 'https://lexbox.org/fw-lite';

/** What the app gets to know about a project: nothing but its id. */
export function openProjectUrl(host: string, projectId: string): string {
  return `https://${host}/open/${encodeURIComponent(projectId)}`;
}

/** Google Play passes the project on to the app when it is installed from here. */
export function playStoreUrl(host: string, projectId: string): string {
  const referrer = new URLSearchParams({open: openProjectUrl(host, projectId)}).toString();
  return `${PLAY_STORE_URL}&referrer=${encodeURIComponent(referrer)}`;
}

/** Opens the app, or Google Play when it isn't installed. See https://developer.chrome.com/docs/android/intents */
export function androidAppUrl(host: string, projectId: string): string {
  const address = openProjectUrl(host, projectId).replace(/^https:/, '');
  const fallback = encodeURIComponent(playStoreUrl(host, projectId));
  return `intent:${address}#Intent;scheme=https;package=${ANDROID_PACKAGE};S.browser_fallback_url=${fallback};end`;
}

export type Device = 'android' | 'ios' | 'computer';

export function getDevice({userAgent, maxTouchPoints}: Pick<Navigator, 'userAgent' | 'maxTouchPoints'>): Device {
  if (/android/i.test(userAgent)) return 'android';
  // an iPad says it is a Mac, but Macs have no touch screen
  if (/iphone|ipad|ipod/i.test(userAgent) || (/macintosh/i.test(userAgent) && maxTouchPoints > 1)) return 'ios';
  return 'computer';
}
