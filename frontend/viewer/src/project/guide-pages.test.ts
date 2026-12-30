import {describe, expect, it} from 'vitest';
import {existsSync} from 'node:fs';
import {resolve} from 'node:path';
import {guidePageFor, guidePages, guideStartPage} from './guide-pages';

const docsDir = resolve(import.meta.dirname, '../../../../docs/site');

describe('the page of the guide for a view', () => {
  it('is the page about that view', () => {
    expect(guidePageFor('/project/example/tasks')).toBe('fw-lite/tasks');
    expect(guidePageFor('/fwdata/tasks/tasks')).toBe('fw-lite/tasks');
  });

  it('is the start of the guide when there is none', () => {
    expect(guidePageFor('/fwdata/tasks/browse')).toBe(guideStartPage);
    expect(guidePageFor(undefined)).toBe(guideStartPage);
  });

  it.each([`${guideStartPage}index`, ...Object.values(guidePages)])('exists: %s', page => {
    expect(['md', 'mdx'].some(ext => existsSync(resolve(docsDir, `${page}.${ext}`)))).toBe(true);
  });
});
