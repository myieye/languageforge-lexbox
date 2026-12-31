import type {ProjectContext} from '$project/project-context.svelte';
import {describe, expect, it} from 'vitest';

import {semanticDomainLabel} from './semantic-domains';
import type {MorphTypesService} from './morph-types.svelte';
import {WritingSystemService} from './writing-system-service.svelte';

describe('semanticDomainLabel', () => {
  const analysis = [{wsId: 'en', isAudio: false}];
  const projectContext = {apiResource: () => ({current: {analysis, vernacular: []}})} as unknown as ProjectContext;
  const service = new WritingSystemService(projectContext, {} as MorphTypesService);

  it.each([
    ['1.1', {en: 'Sky'}, '1.1 Sky'],
    ['1.1', {}, '1.1'],
    ['', {en: 'Sky'}, 'Sky'],
    // the lists show "Untitled" for an empty label, but not for a space
    ['', {}, ''],
  ])('code "%s" and name %o make "%s"', (code, name, expected) => {
    expect(semanticDomainLabel({code, name}, service)).toBe(expected);
  });
});
