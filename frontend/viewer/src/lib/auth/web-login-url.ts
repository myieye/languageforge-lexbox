import type {ILexboxServer} from '$lib/dotnet-types';

/**
 * The web login leaves the app, so it's told where to come back to. The Referer doesn't say:
 * Blazor handles link clicks itself and changes the page's address to the login first.
 */
export function webLoginUrl(server: ILexboxServer): string {
  const returnUrl = encodeURIComponent(location.pathname + location.search);
  return `/api/auth/login/${server.id}?returnUrl=${returnUrl}`;
}
