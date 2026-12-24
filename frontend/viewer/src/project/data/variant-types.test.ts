import {readFileSync} from 'node:fs';
import {dirname, join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {expect, it} from 'vitest';
import {standardVariantTypes, unspecifiedVariantTypeId} from './variant-types';

it('gives an old project the same types as the template for new ones', () => {
  const path = join(dirname(fileURLToPath(import.meta.url)), '../../../../../backend/FwLite/LcmCrdt/Templates/blank-project-template.json');
  const template = JSON.parse(readFileSync(path, 'utf8')) as Record<string, Record<string, unknown>[]>;
  expect(standardVariantTypes).toEqual(template.VariantTypes.map(type => ({id: type.Id, name: type.Name})));
  expect(standardVariantTypes[0].id).toBe(unspecifiedVariantTypeId);
});
