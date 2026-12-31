import type {IExampleSentence} from '$lib/dotnet-types';

/**
 * Whether there is a sentence, or a recording of one, in any writing system. An example without one doesn't count as an example:
 * FieldWorks makes empty ones easily. The filter Senses.ExampleSentences=null goes by the same rule.
 */
export function hasSentence({sentence}: Pick<IExampleSentence, 'sentence'>): boolean {
  return Object.values(sentence).some(text => text.spans.some(span => span.text.trim()));
}
