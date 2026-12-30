import {error} from '@sveltejs/kit';
import type {PageServerLoad} from './$types';

const UUID = /^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

/** Says nothing about the project, not even whether it exists. */
export const load = (async ({params, fetch, setHeaders}) => {
  if (!UUID.test(params.id)) error(404);
  const response = await fetch('/api/project-link/enabled');
  if (!response.ok) error(404);
  setHeaders({'content-security-policy': 'frame-ancestors \'none\''});
  return {projectId: params.id.toLowerCase()};
}) satisfies PageServerLoad;
