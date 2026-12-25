import type {ICustomFieldDefinition} from '$lib/dotnet-types';
import type {EntityType, FieldData} from './entity-config';

/** A field that is only known at run time: the project defines it, so its label is never translated */
export interface CustomField {
  /** The definition's id, which is also the key of its values and its id in a saved view */
  fieldId: string;
  label: string;
  help?: string;
  text: NonNullable<FieldData['text']>;
  /** One text in one writing system, instead of one per writing system */
  single: boolean;
}

const CLASSES: Record<EntityType, string> = {entry: 'LexEntry', sense: 'LexSense', example: 'LexExampleSentence'};
const TEXT_TYPES = ['String', 'MultiUnicode', 'MultiString'];
// FieldWorks's numbers for "first vernacular", "all vernacular" and "vernacular, then analysis"
const VERNACULAR_SELECTORS = [-2, -4, -6];

/** Only fields whose values are here: the others look empty, but FieldWorks has texts for them. */
export function toCustomFields(definitions: ICustomFieldDefinition[], entity: EntityType): CustomField[] {
  return definitions
    .filter((d) => d.class === CLASSES[entity] && d.valuesAreSynced && TEXT_TYPES.includes(d.type))
    .map((d) => ({
      fieldId: d.id,
      label: d.label || d.name,
      help: d.help,
      text: {ws: VERNACULAR_SELECTORS.includes(d.wsSelector) ? 'vernacular' as const : 'analysis' as const, rich: d.type !== 'MultiUnicode'},
      single: d.type === 'String',
    }))
    .toSorted((a, b) => a.label.localeCompare(b.label));
}
