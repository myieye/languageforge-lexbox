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
  {id: 'search-highlight', headline: msg`See the text you searched for highlighted in the word list`},
  {id: 'comments', headline: msg`Write comments and questions about a word for your team`},
  {id: 'pictures', headline: msg`Add pictures to a meaning`},
  {id: 'dashboard', headline: msg`See how complete your dictionary is, and what is still missing`, showMe: 'dashboard'},
  {id: 'tasks', headline: msg`Fill in what is missing, one word after another`, showMe: 'tasks'},
];

/** Released before the app had this list, so they are never announced as new. Don't add to it. */
export const releasedBefore: readonly string[] = ['comments', 'pictures', 'dashboard', 'tasks'];
