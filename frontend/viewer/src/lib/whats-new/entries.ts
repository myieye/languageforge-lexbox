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
  {id: 'photo-and-sound-in-list', headline: msg`Find a word by its photo or its sound, right in the word list`, docs: 'fw-lite/add-words#find-a-word-again'},
  {id: 'special-letters', headline: msg`Type letters that your keyboard doesn't have, like ŋ or ɓ, with a tap`, docs: 'fw-lite/special-letters'},
  {id: 'collect-from-list', headline: msg`Collect words from your own list of meanings, one after another`, showMe: 'add-words', docs: 'fw-lite/add-words#go-through-a-word-list'},
  {id: 'review-words', headline: msg`Mark the words you have checked, and see which ones still need checking`, docs: 'fw-lite/review-words'},
  {id: 'meaning-index', headline: msg`Find a word by its meaning, with an index made in FieldWorks Classic`, showMe: 'reversal', docs: 'fw-lite/meaning-index'},
  {id: 'default-view', headline: msg`Managers: choose the view that your whole team starts with`, docs: 'fw-lite/views#default-view'},
  {id: 'restore', headline: msg`Get back a word you deleted, or an older version of a text`, docs: 'fw-lite/faq#i-deleted-a-word-by-mistake-can-i-get-it-back'},
  {id: 'turn-on-audio', headline: msg`Record how words sound. A project manager can now turn this on in the app`, docs: 'fw-lite/record-audio'},
  {id: 'search-more', headline: msg`Search definitions, examples and notes too, with matches highlighted`, docs: 'fw-lite/getting-started#search-your-words'},
  {id: 'word-list', headline: msg`Go to a letter in the word list, or sort the words by meaning`, docs: 'fw-lite/getting-started#work-through-the-list'},
  {id: 'sync-status', headline: msg`See if your changes were sent, and if FieldWorks Classic has them`, docs: 'fw-lite/how-sync-works'},
  {id: 'custom-fields', headline: msg`See and change the text fields that your team added in FieldWorks Classic`, docs: 'fw-lite/custom-fields'},
  {id: 'comments', headline: msg`Write comments and questions about a word for your team`, docs: 'fw-lite/comments'},
  {id: 'pictures', headline: msg`Add pictures to a meaning`},
  {id: 'dashboard', headline: msg`See how complete your dictionary is, and what is still missing`, showMe: 'dashboard'},
  {id: 'tasks', headline: msg`Fill in what is missing, one word after another`, showMe: 'tasks', docs: 'fw-lite/tasks'},
];

/** Released before the app had this list, so they are never announced as new. Don't add to it. */
export const releasedBefore: readonly string[] = ['comments', 'pictures', 'dashboard', 'tasks'];
