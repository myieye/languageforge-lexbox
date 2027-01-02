import type {ISemanticDomain} from '$lib/dotnet-types';
import type {CustomField} from '$lib/views/custom-fields';
import type {EntityType} from '$lib/views/entity-config';

export type TextOp = 'starts-with' | 'contains' | 'ends-with' | 'equals' | 'not-equals';
export type EmptyOp = 'empty' | 'not-empty';
export type Op = TextOp | EmptyOp;

export function isEmptyOp(op: Op): op is EmptyOp {
  return op === 'empty' || op === 'not-empty';
}

/**
 * A Gridify clause like (LexemeForm[en fr]#di*value).
 * Partial matches compare like the search box; equality stays exact. Only != works on one writing system at a time.
 * Not = for equality: an example with two translations has both in one text there, which equals neither.
 */
export function fieldFilterClause(fieldId: string, wsIds: string[], op: TextOp, value: string, matchDiacritics: boolean): string {
  const ignore = matchDiacritics ? 'i' : 'di';
  const operators: Record<TextOp, string> = {
    'starts-with': `#${ignore}^`,
    'contains': `#${ignore}*`,
    'ends-with': `#${ignore}$`,
    'equals': '#=',
    'not-equals': '!=',
  };
  const escapedValue = escapeGridifyValue(value);
  const wsIndexes = operators[op].startsWith('#') ? [wsIds.join(' ')] : wsIds;
  return '(' + wsIndexes.map(ws => `${fieldId}[${ws}]${operators[op]}${escapedValue}`).join('|') + ')';
}

/**
 * One clause for all writing systems: a sense lacks its definition only when it has none in any of them.
 * One sense or example is enough, like in "Entries missing...".
 */
export function emptyFilterClause(fieldId: string, wsIds: string[], op: EmptyOp): string {
  return `${fieldId}[${wsIds.join(' ')}]${op === 'empty' ? '=' : '!='}`;
}

/** Subdomains are found by their code, so a domain without one is only found itself */
export function semanticDomainFilterClause(domain: Pick<ISemanticDomain, 'id' | 'code'>, includeSubDomains: boolean): string {
  if (!domain.code) return `Senses.SemanticDomains.Id=${domain.id}`;
  return `Senses.SemanticDomains.Code${includeSubDomains ? '^' : '='}${domain.code}`;
}

const CUSTOM_FIELD_PATHS: Record<EntityType, string> = {
  entry: 'CustomFields',
  sense: 'Senses.CustomFields',
  example: 'Senses.ExampleSentences.CustomFields',
};

/** Looks in every writing system of the field. Undefined when it asks for nothing yet. */
export function customFieldClause({entity, id}: Pick<CustomField, 'entity' | 'id'>, op: Op, value: string, matchDiacritics: boolean): string | undefined {
  const path = CUSTOM_FIELD_PATHS[entity];
  if (isEmptyOp(op)) return emptyFilterClause(path, [id], op);
  return value ? fieldFilterClause(path, [id], 'contains', value, matchDiacritics) : undefined;
}

export function escapeGridifyValue(value: string): string {
  // https://alirezanet.github.io/Gridify/guide/filtering#escaping
  // plus every character that starts an operator: Gridify looks for one before it reads a value
  return value.replace(/([(),|\\#=!^$<>*]|\/i)/g, '\\$1');
}
