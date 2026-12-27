/* eslint-disable @typescript-eslint/naming-convention -- .NET writes the project template with these names */
import {describe, expect, test} from 'vitest';
import {readFileSync} from 'node:fs';
import {compareDomainCodes, findDomainParents} from './domain-tree';

function parentCodes(codes: string[]) {
  const parents = findDomainParents(codes.map((code, i) => ({id: `${i}`, code})));
  return codes.map((code, i) => [code, parents.get(`${i}`)?.code]);
}

describe('findDomainParents', () => {
  test('takes the parent from the code', () => {
    expect(parentCodes(['1', '1.2', '1.2.3', '2'])).toEqual([['1', undefined], ['1.2', '1'], ['1.2.3', '1.2'], ['2', undefined]]);
  });

  test("doesn't depend on the order of the domains", () => {
    expect(parentCodes(['1.2.3', '1.2', '1'])).toEqual([['1.2.3', '1.2'], ['1.2', '1'], ['1', undefined]]);
  });

  test('puts a domain whose parent is missing under its nearest ancestor', () => {
    expect(parentCodes(['1', '1.2.3.4'])).toEqual([['1', undefined], ['1.2.3.4', '1']]);
  });

  test('a longer number is not a child', () => {
    expect(parentCodes(['1', '10', '1.1', '1.10'])).toEqual([['1', undefined], ['10', undefined], ['1.1', '1'], ['1.10', '1']]);
  });

  test.each(['', '.', '.5', '9.1', 'X', 'Bark cloth', '..'])('a domain with the code "%s" is at the top level', (code) => {
    expect(parentCodes(['', '1', code]).at(-1)).toEqual([code, undefined]);
  });

  test("finds the parent of a team's own codes", () => {
    expect(parentCodes(['A', 'A.1', '1', '1.x'])).toEqual([['A', undefined], ['A.1', 'A'], ['1', undefined], ['1.x', '1']]);
  });

  test('two domains with the same code are siblings, and their children go under the first', () => {
    const parents = findDomainParents([{id: 'a', code: '1'}, {id: 'b', code: '1.1'}, {id: 'c', code: '1.1'}, {id: 'd', code: '1.1.1'}]);
    expect(['a', 'b', 'c', 'd'].map((id) => parents.get(id)?.id)).toEqual([undefined, 'a', 'a', 'b']);
  });

  test('every standard domain with a parent finds it', () => {
    const template = JSON.parse(
      readFileSync('../../backend/FwLite/LcmCrdt/Templates/blank-project-template.json', 'utf8').replace(/^\uFEFF/, ''),
    ) as Record<'SemanticDomains', Record<'Id' | 'Code', string>[]>;
    const domains = template.SemanticDomains.map(({Id, Code}) => ({id: Id, code: Code}));
    const parents = findDomainParents(domains);
    expect(domains).toHaveLength(1792);
    for (const {id, code} of domains) {
      expect(parents.get(id)?.code).toBe(code.includes('.') ? code.slice(0, code.lastIndexOf('.')) : undefined);
    }
  });
});

test.each([
  [['1.10', '1.9', '1.1.1', '1.1', '10', '2', '1'], ['1', '1.1', '1.1.1', '1.9', '1.10', '2', '10']],
  [['B', '1.b', '1.a', '1.2', ''], ['', '1.2', '1.a', '1.b', 'B']],
  // The children of 1 stay together
  [['1-a', '1.1', '1', '1 x'], ['1', '1.1', '1 x', '1-a']],
])('sorts %j by number', (codes, sorted) => {
  expect(codes.toSorted(compareDomainCodes)).toEqual(sorted);
});
