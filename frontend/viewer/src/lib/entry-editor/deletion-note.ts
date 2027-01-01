import type {LexboxFeatures} from '$lib/services/feature-service';
import {gt} from 'svelte-i18n-lingui';

/** For a part of a word. Without a history, as in a FieldWorks project opened directly, nothing brings it back. */
export function deletionNote(features: Pick<LexboxFeatures, 'history'>): string | undefined {
  return features.history ? undefined : gt`This can't be undone in this project.`;
}
