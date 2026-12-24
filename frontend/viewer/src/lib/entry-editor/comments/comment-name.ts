import {createContext} from 'svelte';

/** Asks for a name if comments would be sent without one. Resolves false when the user cancels. */
export const [useEnsureName, provideEnsureName] = createContext<() => Promise<boolean>>();
