import type {NavigationEvent} from '@sveltejs/kit';
import type {Span} from '@opentelemetry/api';
import {afterEach, expect, test, vi} from 'vitest';
import {readable} from 'svelte/store';
import {traceEventAttributes, traceFetch} from '.';

vi.mock('$app/environment', () => ({browser: true, dev: false}));
vi.mock('$app/stores', () => ({page: readable({data: {user: null}})}));

const attributes: Record<string, unknown> = {};
const span = {
  setAttribute: (key: string, value: unknown) => attributes[key] = value,
  setAttributes: (values: Record<string, unknown>) => Object.assign(attributes, values),
  end: () => {},
} as unknown as Span;

vi.mock('@opentelemetry/api', async (original) => ({
  ...await original<object>(),
  trace: {getTracer: () => ({startActiveSpan: (_name: string, action: (span: Span) => unknown) => action(span)})},
}));

afterEach(() => {
  vi.unstubAllGlobals();
  for (const key of Object.keys(attributes)) delete attributes[key];
});

const address = 'https://lexbox.test/some/page?query=1#hash';

test('a browser trace records only the path of the page', async () => {
  vi.stubGlobal('window', {location: new URL(address), navigator: {languages: []}});

  await traceFetch(['https://lexbox.test/api/x'], () => Promise.resolve(new Response()));

  expect(attributes['window.location.href']).toBe('https://lexbox.test/some/page');
  expect(JSON.stringify(attributes)).not.toMatch(/query=1|hash/);
});

test('a trace of a navigation records only the path of the page', () => {
  traceEventAttributes(span, {route: {id: '/some/page'}, url: new URL(address), params: {}} as unknown as NavigationEvent);

  expect(attributes['http.url']).toBe('https://lexbox.test/some/page');
  expect(JSON.stringify(attributes)).not.toMatch(/query=1|hash/);
});
