import type {RequestEvent} from './$types';
import {logout} from '$lib/user';
import {getReturnUrl, returnUrlQuery} from '$lib/util/returnUrl';
import {redirect} from '@sveltejs/kit';

export function GET({cookies, url}: RequestEvent): void {
  logout(cookies);

  redirect(303, `/login${returnUrlQuery(getReturnUrl(url))}`);
}
