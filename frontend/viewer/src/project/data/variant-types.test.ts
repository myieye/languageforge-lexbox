import {readFileSync} from 'node:fs';
import {dirname, join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {expect, it} from 'vitest';
import {lacksStandardTypes, standardVariantTypes, unspecifiedVariantTypeId} from './variant-types';

it('gives an old project the same types as the template for new ones', () => {
  const path = join(dirname(fileURLToPath(import.meta.url)), '../../../../../backend/FwLite/LcmCrdt/Templates/blank-project-template.json');
  const template = JSON.parse(readFileSync(path, 'utf8')) as Record<string, Record<string, unknown>[]>;
  expect(standardVariantTypes).toEqual(template.VariantTypes.map(type => ({id: type.Id, name: type.Name})));
  expect(standardVariantTypes[0].id).toBe(unspecifiedVariantTypeId);
});

it('completes the standard types when adding them stopped halfway, but leaves a project\'s own list alone', () => {
  const [unspecified, ...others] = standardVariantTypes;
  expect(lacksStandardTypes([])).toBe(true);
  expect(lacksStandardTypes(others.slice(3))).toBe(true);
  expect(lacksStandardTypes([unspecified, others[0]])).toBe(false);
  expect(lacksStandardTypes([{id: 'own', name: {en: 'Whispered'}}])).toBe(false);
});
