/** Returns a path that's safe to redirect to (pathname + search), or an empty string. */
export function parseReturnUrl(value: string | null, origin: string): string {
  if (!value) return '';
  let url: URL;
  let route: string;
  try {
    url = new URL(value, origin);
    route = decodeURI(url.pathname); // SvelteKit also matches routes on the decoded path
  } catch {
    return '';
  }
  if (url.origin !== origin) return '';
  // a same-origin url like `/.//evil.com` has the pathname `//evil.com`, which would redirect to another host
  if (!url.pathname.startsWith('/') || url.pathname.startsWith('//')) return '';
  if (/^\/(login|logout|register)(\/|$)/.test(route)) return '';
  return url.pathname + url.search;
}

/** Expects a result of `parseReturnUrl`. Decodes the path, because the server does too (e.g. `/%61pi/`). */
export function isApiUrl(path: string): boolean {
  return /^(\/|%2f)api(\/|%2f)/i.test(decodeURI(path.split('?')[0]));
}

/** The return url of the login or register page. `returnTo` is what the api adds when it sends a new Google user to register. */
export function getReturnUrl({searchParams, origin}: URL): string {
  return parseReturnUrl(searchParams.get('ReturnUrl') ?? searchParams.get('returnTo'), origin);
}

/**
 * The page to continue to after verifying an email address, which often happens in another browser.
 * An app's login (`/api/oauth`) can't be resumed there.
 */
export function getContinueUrl(returnUrl: string): string | undefined {
  return returnUrl && !isApiUrl(returnUrl) && !/^\/(home|user)?([?]|$)/.test(returnUrl) ? returnUrl : undefined;
}

/** Query string for links between the login and register pages, so that they keep the return url. */
export function returnUrlQuery(returnUrl: string): `?ReturnUrl=${string}` | '' {
  return returnUrl ? `?ReturnUrl=${encodeURIComponent(returnUrl)}` : '';
}
