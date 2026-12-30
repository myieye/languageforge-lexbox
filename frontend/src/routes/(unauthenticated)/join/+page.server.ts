import type {PageServerLoad} from './$types';

export const load = (({setHeaders}) => {
  // the Join button must not be shown inside another site
  setHeaders({'content-security-policy': 'frame-ancestors \'none\''});
}) satisfies PageServerLoad;
