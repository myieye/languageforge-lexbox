/** On the next day it would quietly go onto words about something else */
const KEPT_MS = 12 * 60 * 60 * 1000;

/** What is kept on the device, so that a phone call or a flat battery doesn't take the topic off */
export function storeTopic(topicId: string, user: string | undefined): string {
  return `${topicId} ${user ?? ''} ${Date.now()}`;
}

/** The id of the topic that `user` chose a short time ago. Before somebody signs in, it is nobody's in particular. */
export function restoreTopic(stored: string, user: string | undefined): string | undefined {
  const [topicId, chosenBy, chosenAt] = stored.split(' ');
  const age = Date.now() - Number(chosenAt);
  return (!chosenBy || chosenBy === user) && age >= 0 && age < KEPT_MS ? topicId : undefined;
}
