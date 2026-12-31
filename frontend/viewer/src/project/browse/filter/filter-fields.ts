import {msg} from 'svelte-i18n-lingui';
import {entityConfig, type EntityType, type FieldId} from '$lib/views/entity-config';
import type {CustomFieldId} from '$lib/views/custom-fields';
import type {ViewText} from '$lib/views/view-text';
import type {WritingSystemSelection} from '$project/data';
import type {Op} from './field-filter';

interface FilterFieldConfig {
  entity: EntityType;
  /** The field of a view that shows it */
  viewField: Exclude<FieldId, CustomFieldId>;
  label: ViewText;
  ws: WritingSystemSelection;
  ops: readonly Op[];
}

const OPS: readonly Op[] = ['starts-with', 'contains', 'ends-with', 'equals', 'empty', 'not-empty'];
const OPS_AND_NOT_EQUALS: readonly Op[] = [...OPS, 'not-equals'];
export const CUSTOM_FIELD_OPS: readonly Op[] = ['contains', 'empty', 'not-empty'];

/** The texts of a word that the list can be filtered by, in the order of the menu. The ids are paths in the backend's filter. */
export const FILTER_FIELDS = {
  'lexemeForm': {entity: 'entry', viewField: 'lexemeForm', label: entityConfig.entry.lexemeForm.label, ws: 'vernacular-no-audio', ops: OPS_AND_NOT_EQUALS},
  'citationForm': {entity: 'entry', viewField: 'citationForm', label: entityConfig.entry.citationForm.label, ws: 'vernacular-no-audio', ops: OPS_AND_NOT_EQUALS},
  'senses.gloss': {entity: 'sense', viewField: 'gloss', label: entityConfig.sense.gloss.label, ws: 'analysis-no-audio', ops: OPS_AND_NOT_EQUALS},
  'senses.definition': {entity: 'sense', viewField: 'definition', label: entityConfig.sense.definition.label, ws: 'analysis-no-audio', ops: OPS},
  'senses.exampleSentences.sentence': {entity: 'example', viewField: 'sentence', label: msg`Example sentence`, ws: 'vernacular-no-audio', ops: OPS},
  'senses.exampleSentences.translations.text': {entity: 'example', viewField: 'translations', label: msg`Example translation`, ws: 'analysis-no-audio', ops: OPS},
  'note': {entity: 'entry', viewField: 'note', label: entityConfig.entry.note.label, ws: 'analysis-no-audio', ops: OPS},
} as const satisfies Record<string, FilterFieldConfig>;
export type FilterField = keyof typeof FILTER_FIELDS;
export const filterFieldIds = Object.keys(FILTER_FIELDS) as FilterField[];

export function filterFieldConfig(field: FilterField): FilterFieldConfig {
  return FILTER_FIELDS[field];
}
