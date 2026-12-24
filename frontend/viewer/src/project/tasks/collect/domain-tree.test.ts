import {describe, expect, it} from 'vitest';
import {coverage, DomainTree, type Domain} from './domain-tree';

function tree(...codes: string[]) {
  return new DomainTree(codes.map(code => ({id: `id-${code}`, code, name: {}}) as unknown as Domain));
}

describe('DomainTree', () => {
  it('sorts by number and keeps parents before children', () => {
    const nodes = tree('10', '2', '1.10', '1.2', '1').nodes;
    expect(nodes.map(node => node.domain.code)).toEqual(['1', '1.2', '1.10', '2', '10']);
  });

  it('hangs a domain without its parent on the closest one', () => {
    const node = tree('1', '1.2.3').get('id-1.2.3')!;
    expect(node.parent?.domain.code).toBe('1');
  });

  it('finds the next domain and starts over', () => {
    const t = tree('1', '1.1', '2');
    expect(t.next('id-1')?.domain.code).toBe('1.1');
    expect(t.next('id-2')?.domain.code).toBe('1');
    expect(t.next('id-1.1', node => node.domain.code === '1')?.domain.code).toBe('1');
    expect(t.next(undefined)?.domain.code).toBe('1');
    expect(t.next('id-1', () => false)).toBeUndefined();
  });

  it('counts domains with words, the parent included', () => {
    expect(coverage(tree('1', '1.1', '1.2', '2').roots.slice(0, 1), id => id !== 'id-1.2')).toEqual({covered: 2, total: 3});
  });
});
