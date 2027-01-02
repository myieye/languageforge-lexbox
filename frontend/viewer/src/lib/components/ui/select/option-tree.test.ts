import {describe, expect, test} from 'vitest';
import {ancestorsOf, groupByParent, visibleRows} from './option-tree';

const PARENTS: Record<string, string> = {'1.1': '1', '1.1.1': '1.1', '1.2': '1', '2.5.1': '2'};
const OPTIONS = ['1', '1.1', '1.1.1', '1.2', '2', '2.5.1', 'X'];
const parent = (option: string): string | undefined => PARENTS[option];

function rows(expanded: string[]) {
  return visibleRows(groupByParent(OPTIONS, parent), (option) => expanded.includes(option));
}

describe('visibleRows', () => {
  test('starts with the top level', () => {
    expect(rows([])).toEqual([
      {option: '1', level: 1, position: 1, setSize: 3, expanded: false},
      {option: '2', level: 1, position: 2, setSize: 3, expanded: false},
      {option: 'X', level: 1, position: 3, setSize: 3, expanded: undefined},
    ]);
  });

  test('shows the children of an expanded option below it', () => {
    expect(rows(['1'])).toMatchObject([
      {option: '1', level: 1, expanded: true},
      {option: '1.1', level: 2, position: 1, setSize: 2, expanded: false},
      {option: '1.2', level: 2, position: 2, setSize: 2, expanded: undefined},
      {option: '2', level: 1},
      {option: 'X', level: 1},
    ]);
  });

  test('hides expanded options below a collapsed one', () => {
    expect(rows(['1.1']).map(({option}) => option)).toEqual(['1', '2', 'X']);
  });

  test('loses nothing when everything is expanded', () => {
    expect(rows(OPTIONS).map(({option}) => option)).toEqual(OPTIONS);
  });
});

test('ancestorsOf starts at the top', () => {
  expect(ancestorsOf('1.1.1', parent)).toEqual(['1', '1.1']);
  expect(ancestorsOf('X', parent)).toEqual([]);
});
