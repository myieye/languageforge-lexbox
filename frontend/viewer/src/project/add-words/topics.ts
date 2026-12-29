import type {ISemanticDomain} from '$lib/dotnet-types';

/** Pictures for the two top levels of SIL's semantic domains. Old emojis only, so that old phones have them. */
const pictures: Record<string, string> = {
  '1': '🌍', '1.1': '☀️', '1.2': '⛰️', '1.3': '💧', '1.4': '🐾', '1.5': '🌳', '1.6': '🐄', '1.7': '🏞️',
  '2': '🧍', '2.1': '✋', '2.2': '😴', '2.3': '👁️', '2.4': '💪', '2.5': '🤒', '2.6': '👶',
  '3': '🗣️', '3.1': '😇', '3.2': '🧠', '3.3': '👉', '3.4': '😢', '3.5': '💬', '3.6': '📚',
  '4': '👥', '4.1': '👪', '4.2': '🎉', '4.3': '😠', '4.4': '🌧️', '4.5': '👮', '4.6': '👑', '4.7': '⚖️', '4.8': '⚔️', '4.9': '🙏',
  '5': '🏠', '5.1': '🪑', '5.2': '🍲', '5.3': '👕', '5.4': '💍', '5.5': '🔥', '5.6': '🧹', '5.7': '🛏️',
  '6': '🔨', '6.1': '👷', '6.2': '🌽', '6.3': '🐐', '6.4': '🎣', '6.5': '🧱', '6.6': '🧵', '6.7': '🔧', '6.8': '💰', '6.9': '🛒',
  '7': '🏃', '7.1': '🤸', '7.2': '🚶', '7.3': '📦', '7.4': '🤲', '7.5': '🧺', '7.6': '🙈', '7.7': '👊', '7.8': '✂️', '7.9': '💥',
  '8': '📏', '8.1': '🔢', '8.2': '🐘', '8.3': '🎨', '8.4': '⏰', '8.5': '🧭', '8.6': '🔝',
  '9': '🔤',
};

/** Its own picture, or that of the closest topic above it */
export function topicPicture(code: string): string {
  for (let known = code; known; known = known.slice(0, Math.max(0, known.lastIndexOf('.')))) {
    if (pictures[known]) return pictures[known];
  }
  return '🏷️';
}

/** How deep it is */
function level(code: string): number {
  return code.split('.').length;
}

/** The topics with a picture of their own: the top ones, or those one level below `parent` */
export function pictureTopics<T extends Pick<ISemanticDomain, 'code'>>(topics: readonly T[], parent?: T): T[] {
  return topics
    .filter(({code}) => code !== '9' && (parent
      ? level(code) === 2 && code.startsWith(`${parent.code}.`) && !!pictures[code]
      : level(code) === 1))
    .sort((a, b) => a.code.localeCompare(b.code, 'en', {numeric: true}));
}
