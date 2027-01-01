import type {IPartOfSpeech, IPublication, ISemanticDomain, ViewBase} from '$lib/dotnet-types';
import type {WritingSystemSelection} from '$project/data';
import {isCustomFieldId, type CustomField, type CustomFieldId} from '$lib/views/custom-fields';
import {customFieldClause, emptyFilterClause, fieldFilterClause, isEmptyOp, semanticDomainFilterClause, type Op} from './filter/field-filter';
import {FILTER_FIELDS, type FilterField} from './filter/filter-fields';
import {isNoFilter, sameFilter, toGridify, viewDefaultMorphTypeFilter, type MorphTypeFilter} from './filter/morph-type-filter';
import type {SortChoice} from './sort/options';

const MISSING_CLAUSES = {
  semanticDomains: 'Senses.SemanticDomains=null',
  partOfSpeech: 'Senses.PartOfSpeechId=',
  publication: 'PublishIn=null',
  senses: 'Senses=null',
  examples: 'Senses.ExampleSentences=null',
  translations: 'Senses.ExampleSentences.Translations=null',
  pictures: 'Senses.Pictures=null',
} as const;
export type MissingOption = keyof typeof MISSING_CLAUSES;

const COMMENT_CLAUSES = {
  any: 'CommentThreads!=null',
  unread: 'UnreadComments!=null',
  unresolved: 'OpenCommentThreads!=null',
} as const;
export type CommentFilter = keyof typeof COMMENT_CLAUSES;

/** What the user narrowed the word list to. */
export interface ListFilters {
  missing?: MissingOption;
  semanticDomain?: ISemanticDomain;
  includeSubDomains: boolean;
  partOfSpeech?: IPartOfSpeech;
  publication?: IPublication;
  comments?: CommentFilter;
  /** Only words that nobody reviewed, or that changed since. A query option of its own, not a part of the gridify filter. */
  needsReview?: boolean;
  field: FilterField | CustomFieldId;
  /** Left out: all writing systems of the field. Not used for custom fields, which are always searched in all of them. */
  fieldWs?: string[];
  fieldOp: Op;
  fieldText: string;
  /** Left out: the view's own choice. It counts only in views with this base, so switching view brings that view's choice. */
  morphTypes?: {base: ViewBase, filter: MorphTypeFilter};
}

/** Everything that decides what the word list shows. Plain data, so it can be saved and compared. */
export interface ListQuery {
  search: string;
  /** Also search definitions, examples, notes and custom fields, for this search only. */
  moreFields: boolean;
  /** Left out: the best match while searching, else the headword. */
  sort?: SortChoice;
  /** Writing system to sort and display by. Left out: the current view's first vernacular. */
  sortWs?: string;
  /** Analysis writing system for the order by gloss. Left out: the current view's first. */
  glossWs?: string;
  filters: ListFilters;
}

export function noFilters(): ListFilters {
  return {includeSubDomains: false, field: 'lexemeForm', fieldOp: 'contains', fieldText: ''};
}

/**
 * What "Clear filters" leaves: the view's own choice of morph types, or all of them once the user made another choice,
 * so that clearing always brings back every entry it took away.
 */
export function clearedFilters(filters: ListFilters): ListFilters {
  return {...noFilters(), morphTypes: filters.morphTypes && {base: filters.morphTypes.base, filter: 'all'}};
}

export function emptyListQuery(): ListQuery {
  return {search: '', moreFields: false, filters: noFilters()};
}

export function morphTypesOf(filters: ListFilters, base: ViewBase): MorphTypeFilter {
  return filters.morphTypes?.base === base ? filters.morphTypes.filter : viewDefaultMorphTypeFilter(base);
}

interface FilterContext {
  base: ViewBase;
  matchDiacritics: boolean;
  wsIds: (selection: WritingSystemSelection) => string[];
  /** Those that can be filtered by. A filter on any other, such as a deleted one, does nothing. */
  customFields: readonly CustomField[];
}

function fieldClause({field, fieldWs, fieldOp, fieldText}: ListFilters, {matchDiacritics, wsIds, customFields}: Omit<FilterContext, 'base'>): string | undefined {
  if (isCustomFieldId(field)) {
    const customField = customFields.find(({fieldId}) => fieldId === field);
    return customField && customFieldClause(customField, fieldOp, fieldText, matchDiacritics);
  }
  const usedWs = fieldWs ?? wsIds(FILTER_FIELDS[field].ws);
  if (!usedWs.length) return undefined;
  if (isEmptyOp(fieldOp)) return emptyFilterClause(field, usedWs, fieldOp);
  if (!fieldText) return undefined;
  return fieldFilterClause(field, usedWs, fieldOp, fieldText, matchDiacritics);
}

function missingClause(missing: MissingOption, wsIds: FilterContext['wsIds']): string {
  const analysis = wsIds('analysis');
  // Also finds translations whose text was taken out
  if (missing === 'translations' && analysis.length) return emptyFilterClause('senses.exampleSentences.translations.text', analysis, 'empty');
  return MISSING_CLAUSES[missing];
}

function userClauses(filters: ListFilters, context: Omit<FilterContext, 'base'>): string[] {
  const clauses: string[] = [];
  if (filters.missing) clauses.push(missingClause(filters.missing, context.wsIds));
  const field = fieldClause(filters, context);
  if (field) clauses.push(field);
  if (filters.semanticDomain) clauses.push(semanticDomainFilterClause(filters.semanticDomain, filters.includeSubDomains));
  if (filters.partOfSpeech) clauses.push(`Senses.PartOfSpeechId=${filters.partOfSpeech.id}`);
  if (filters.publication) clauses.push(`PublishIn.Id=${filters.publication.id}`);
  if (filters.comments) clauses.push(COMMENT_CLAUSES[filters.comments]);
  return clauses;
}

/** The filters as the backend reads them. Undefined when nothing narrows the list. */
export function toGridifyFilter(filters: ListFilters, context: FilterContext): string | undefined {
  const morphTypes = toGridify(morphTypesOf(filters, context.base));
  const clauses = [...userClauses(filters, context), ...morphTypes ? [morphTypes] : []];
  return clauses.length ? clauses.join(', ') : undefined;
}

/** The user narrowed the list. A view's own default (its morph type preset) does not count. */
export function hasUserFilters(filters: ListFilters, context: FilterContext): boolean {
  const morphTypes = morphTypesOf(filters, context.base);
  return userClauses(filters, context).length > 0 || !!filters.needsReview
    || (!isNoFilter(morphTypes) && !sameFilter(morphTypes, viewDefaultMorphTypeFilter(context.base)));
}
