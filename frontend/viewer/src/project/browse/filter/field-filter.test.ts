import {describe, expect, it} from 'vitest';
import {escapeGridifyValue, fieldFilterClause, semanticDomainFilterClause} from './field-filter';

describe('semanticDomainFilterClause', () => {
  it.each([
    ['5.2', false, 'Senses.SemanticDomains.Code=5.2'],
    ['5.2', true, 'Senses.SemanticDomains.Code^5.2'],
    ['', false, 'Senses.SemanticDomains.Id=some-id'],
    ['', true, 'Senses.SemanticDomains.Id=some-id'],
  ])('code "%s" with subdomains %s', (code, includeSubDomains, expected) => {
    expect(semanticDomainFilterClause({id: 'some-id', code}, includeSubDomains)).toBe(expected);
  });
});

describe('fieldFilterClause', () => {
  it.each([
    ['starts-with', false, 'LexemeForm[en]#di^ab'],
    ['contains', false, 'LexemeForm[en]#di*ab'],
    ['ends-with', false, 'LexemeForm[en]#di$ab'],
    ['starts-with', true, 'LexemeForm[en]#i^ab'],
    ['contains', true, 'LexemeForm[en]#i*ab'],
    ['ends-with', true, 'LexemeForm[en]#i$ab'],
    ['equals', false, 'LexemeForm[en]#=ab'],
    ['equals', true, 'LexemeForm[en]#=ab'],
    ['not-equals', false, 'LexemeForm[en]!=ab'],
    ['not-equals', true, 'LexemeForm[en]!=ab'],
  ] as const)('%s with matchDiacritics %s', (op, matchDiacritics, expected) => {
    expect(fieldFilterClause('LexemeForm', ['en'], op, 'ab', matchDiacritics)).toBe(`(${expected})`);
  });

  it('looks in each writing system', () => {
    expect(fieldFilterClause('Senses.Gloss', ['en', 'fr'], 'contains', 'ab', false)).toBe('(Senses.Gloss[en fr]#di*ab)');
    expect(fieldFilterClause('Senses.Gloss', ['en', 'fr'], 'equals', 'ab', false)).toBe('(Senses.Gloss[en fr]#=ab)');
    expect(fieldFilterClause('Senses.Gloss', ['en', 'fr'], 'not-equals', 'ab', false)).toBe('(Senses.Gloss[en]!=ab|Senses.Gloss[fr]!=ab)');
  });

  it('escapes the value', () => {
    expect(fieldFilterClause('LexemeForm', ['en'], 'equals', '*kata', false)).toBe('(LexemeForm[en]#=\\*kata)');
  });
});

describe('escapeGridifyValue', () => {
  it.each([
    ['a(b)c', 'a\\(b\\)c'],
    ['a,b|c', 'a\\,b\\|c'],
    ['a\\b', 'a\\\\b'],
    ['#*starred', '\\#\\*starred'],
    ['=PL', '\\=PL'],
    ['<archaic>', '\\<archaic\\>'],
    ['!^$', '\\!\\^\\$'],
    ['word/i', 'word\\/i'],
    ['plain text', 'plain text'],
  ])('%s', (value, expected) => {
    expect(escapeGridifyValue(value)).toBe(expected);
  });
});
