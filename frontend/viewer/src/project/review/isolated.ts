/** Keeps a text at its place in a sentence, also when it is written from right to left */
export function isolated(text: string): string {
  return `\u2068${text}\u2069`;
}
