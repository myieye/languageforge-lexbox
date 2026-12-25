import {expect, it} from 'vitest';
import {readFileSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {dirname, join} from 'node:path';
import {entityFieldIds, entityTypes, type EntityType} from '$lib/views/entity-config';

const here = dirname(fileURLToPath(import.meta.url));

const EDITORS: Record<EntityType, string> = {
  entry: 'EntryEditorPrimitive.svelte',
  sense: 'SenseEditorPrimitive.svelte',
  example: 'ExampleEditorPrimitive.svelte',
};

// A view can show any field in entityConfig, so one without a row would never appear
it.each(entityTypes)('the %s editor has a row for each of its fields', (entity) => {
  const source = readFileSync(join(here, EDITORS[entity]), 'utf8');
  const rows = [...source.matchAll(/<Editor\.Field\.Root fieldId="(\w+)"/g)].map((m) => m[1]);
  expect(rows.sort()).toEqual(entityFieldIds(entity).sort());
});
