import type {View} from '$project/ProjectSidebar.svelte';
import {msg} from 'svelte-i18n-lingui';

export interface WhatsNewEntry {
  /** Unique, without spaces. Devices remember the ids they have shown, so never change or reuse one. */
  id: string;
  /** What people can do now, in a few plain words. It has to make sense without the links. */
  headline: string;
  /** The view that "Show me" opens. */
  showMe?: View;
  /** The page that "Read more" opens, as a path in docs/site, such as `fw-lite/faq#what-is-lexbox`. */
  docs?: string;
}

/**
 * The headlines in "What's new", newest release first and the most useful one first within a release.
 * Add one only for something that many people will want to know, in the change that finishes the feature.
 * A release without a new entry shows nothing. Delete the oldest ones when there are more than about 20.
 */
export const whatsNewEntries: readonly WhatsNewEntry[] = [
  {id: 'add-words', headline: msg`Add many words quickly: say them, take photos or type`, showMe: 'add-words', docs: 'fw-lite/add-words'},
  {id: 'restore', headline: msg`Get back a deleted word, or an older version of your text`, showMe: 'activity', docs: 'fw-lite/faq#i-deleted-a-word-by-mistake-can-i-get-it-back'},
  {id: 'turn-on-audio', headline: msg`Record how words sound. A manager can now turn this on here`, docs: 'fw-lite/record-audio'},
  {id: 'search-more', headline: msg`Search now looks in definitions, examples and translations too`, docs: 'fw-lite/getting-started#search-your-words'},
  {id: 'word-list', headline: msg`Jump to a letter, sort by gloss, or list words that are incomplete`, docs: 'fw-lite/getting-started#work-through-the-list'},
  {id: 'custom-fields', headline: msg`See and edit the custom fields that your team made in FieldWorks`, docs: 'fw-lite/custom-fields'},
  {id: 'variants', headline: msg`Link the variants of a word, such as other spellings`, docs: 'fw-lite/variants'},
  {id: 'find-topics', headline: msg`Find the right topic for a word by its meaning`, docs: 'fw-lite/semantic-domains'},
  {id: 'sync-status', headline: msg`See if all your changes were sent, and if FieldWorks has them`, docs: 'fw-lite/how-sync-works'},
  {id: 'dashboard', headline: msg`See how complete your dictionary is, and what is still missing`, showMe: 'dashboard'},
  {id: 'tasks', headline: msg`Fill in what is missing, one word after another`, showMe: 'tasks'},
  {id: 'comments', headline: msg`Write comments and questions about a word for your team`},
  {id: 'pictures', headline: msg`Add pictures to a meaning`},
  {id: 'search-highlight', headline: msg`See the text you searched for highlighted in the word list`},
];
