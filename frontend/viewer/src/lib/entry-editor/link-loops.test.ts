import {describe, expect, it} from 'vitest';
import type {IComplexFormComponent, IVariant} from '$lib/dotnet-types';
import {closesLoop} from './link-loops';

type Links = Record<string, {components?: string[]; variantOf?: string[]}>;

function check(links: Links, from: string, to: string): Promise<boolean> {
  return closesLoop(from, to, ids => Promise.resolve(ids.filter(id => links[id]).map(id => ({
    components: (links[id].components ?? []).map(componentEntryId => ({componentEntryId}) as IComplexFormComponent),
    variantOf: (links[id].variantOf ?? []).map(mainEntryId => ({mainEntryId}) as IVariant),
  }))));
}

describe('closesLoop', () => {
  it('refuses a link to itself, and one in the opposite direction', async () => {
    expect(await check({}, 'a', 'a')).toBe(true);
    expect(await check({b: {variantOf: ['a']}}, 'a', 'b')).toBe(true);
  });
  it('allows a chain, and two ways to the same entry', async () => {
    const links: Links = {b: {variantOf: ['c']}, d: {components: ['c']}};
    expect(await check(links, 'a', 'b')).toBe(false);
    expect(await check(links, 'b', 'd')).toBe(false);
  });
  it('finds a loop over several entries that mixes variants and components', async () => {
    const links: Links = {b: {components: ['x', 'c']}, c: {variantOf: ['d']}, d: {components: ['a']}};
    expect(await check(links, 'a', 'b')).toBe(true);
    expect(await check(links, 'b', 'a')).toBe(false);
  });
  it('ends when the entries already hold a loop, as FieldWorks allows through a sense', async () => {
    expect(await check({b: {variantOf: ['c']}, c: {variantOf: ['b']}}, 'a', 'b')).toBe(false);
  });
});
