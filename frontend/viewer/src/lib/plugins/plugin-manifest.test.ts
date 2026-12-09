import {describe, expect, it} from 'vitest';
import {PLUGIN_API_VERSION} from './plugin-api-types';
import {compareManifests, manifestFromStored, manifestToStored, needsNewerApp, parsePluginManifest} from './plugin-manifest';

function html(head: string): string {
  return `<html><head>${head}</head><body></body></html>`;
}

function apiMeta(content: string): string {
  return `<meta name="fwlite-plugin-api" content="${content}">`;
}

describe('parsePluginManifest', () => {
  it('reads declared permissions, contexts, and requirements', () => {
    const manifest = parsePluginManifest(html(
      '<meta name="fwlite-plugin-permissions" content="internet edit">' +
      '<meta name="fwlite-plugin-contexts" content="entry">' +
      '<meta name="fwlite-plugin-requires" content="comments history">'));
    expect(manifest.permissions).toEqual(['internet', 'edit']);
    expect(manifest.contexts).toEqual(['entry']);
    expect(manifest.requires).toEqual(['comments', 'history']);
  });

  it('reads the microphone permission alongside others', () => {
    expect(parsePluginManifest(html('<meta name="fwlite-plugin-permissions" content="microphone internet">')).permissions)
      .toEqual(['internet', 'microphone']);
  });

  it('accepts comma-separated tokens', () => {
    expect(parsePluginManifest(html('<meta name="fwlite-plugin-permissions" content="internet,edit">')).permissions)
      .toEqual(['internet', 'edit']);
  });

  it('keeps unknown and miscased permissions and requirements apart, as declared', () => {
    const manifest = parsePluginManifest(html(
      '<meta name="fwlite-plugin-permissions" content="teleport internet Edit teleport">' +
      '<meta name="fwlite-plugin-contexts" content="entry galaxy">' +
      '<meta name="fwlite-plugin-requires" content="history blockchain">'));
    expect(manifest.permissions).toEqual(['internet']);
    expect(manifest.unknownPermissions).toEqual(['teleport', 'Edit']);
    expect(manifest.contexts).toEqual(['entry']);
    expect(manifest.requires).toEqual(['history']);
    expect(manifest.unknownRequires).toEqual(['blockchain']);
  });

  it('treats missing metas as declaring nothing, for plugin API 1', () => {
    expect(parsePluginManifest(html(''))).toEqual({
      apiVersion: 1,
      permissions: [],
      contexts: [],
      requires: [],
      unknownPermissions: [],
      unknownRequires: [],
    });
  });

  it.each([
    ['1', 1],
    [' 2 ', 2],
    ['2.0', 2],
    ['', 1],
    ['two', 0],
    ['0', 0],
    ['-1', 0],
    ['20261209153000', 0],
  ])('reads plugin API version %j as %d', (content, expected) => {
    expect(parsePluginManifest(html(apiMeta(content))).apiVersion).toBe(expected);
  });
});

describe('needsNewerApp', () => {
  it('runs a plugin that declares nothing unusual', () => {
    expect(needsNewerApp(parsePluginManifest(html(
      apiMeta(String(PLUGIN_API_VERSION)) + '<meta name="fwlite-plugin-permissions" content="edit internet microphone">')))).toBe(false);
  });

  it('refuses a newer plugin API', () => {
    expect(needsNewerApp(parsePluginManifest(html(apiMeta(String(PLUGIN_API_VERSION + 1)))))).toBe(true);
  });

  it('refuses a plugin API version that is not a number', () => {
    expect(needsNewerApp(parsePluginManifest(html(apiMeta('latest'))))).toBe(true);
  });

  it.each(['camera', 'Edit'])('refuses the unknown permission %s rather than dropping it', (token) => {
    expect(needsNewerApp(parsePluginManifest(html(`<meta name="fwlite-plugin-permissions" content="edit ${token}">`)))).toBe(true);
  });

  it('only warns about unknown requirements: they don\'t block', () => {
    expect(needsNewerApp(parsePluginManifest(html('<meta name="fwlite-plugin-requires" content="blockchain">')))).toBe(false);
  });
});

describe('stored manifests', () => {
  it('store unknown permissions and requirements so other devices see them', () => {
    const manifest = parsePluginManifest(html(
      apiMeta('3') +
      '<meta name="fwlite-plugin-permissions" content="edit camera">' +
      '<meta name="fwlite-plugin-contexts" content="entry sense">' +
      '<meta name="fwlite-plugin-requires" content="history blockchain">'));
    const stored = manifestToStored(manifest);
    expect(stored).toEqual({
      apiVersion: 3,
      permissions: ['edit', 'camera'],
      contexts: ['entry'],
      requires: ['history', 'blockchain'],
    });
    expect(manifestFromStored(stored)).toEqual(manifest);
  });

  it('trim unknown tokens to what the backend accepts', () => {
    const long = 'x'.repeat(80);
    const many = Array.from({length: 30}, (_, i) => `token${i}`);
    const manifest = parsePluginManifest(html(
      `<meta name="fwlite-plugin-permissions" content="edit ${long}">` +
      `<meta name="fwlite-plugin-requires" content="history ${many.join(' ')}">`));
    const stored = manifestToStored(manifest);
    expect(stored.permissions).toEqual(['edit', 'x'.repeat(50)]);
    expect(stored.requires).toEqual(['history', ...many.slice(0, 5)]);
    expect(needsNewerApp(manifestFromStored(stored))).toBe(true);
  });

  it('reads an entity a newer client wrote as needing a newer app', () => {
    const manifest = manifestFromStored({
      apiVersion: 1,
      permissions: ['edit', 'time-travel'],
      contexts: ['entry', 'sense'],
      requires: ['history'],
    });
    expect(manifest.permissions).toEqual(['edit']);
    expect(manifest.unknownPermissions).toEqual(['time-travel']);
    expect(manifest.contexts).toEqual(['entry']);
    expect(needsNewerApp(manifest)).toBe(true);
  });
});

describe('compareManifests', () => {
  it('flags what a new version adds and drops', () => {
    const before = parsePluginManifest(html('<meta name="fwlite-plugin-permissions" content="edit"><meta name="fwlite-plugin-contexts" content="entry">'));
    const after = parsePluginManifest(html('<meta name="fwlite-plugin-permissions" content="edit internet"><meta name="fwlite-plugin-requires" content="history">'));
    expect(compareManifests(before, after)).toEqual({
      added: {permissions: ['internet'], contexts: [], requires: ['history']},
      removed: {permissions: [], contexts: ['entry'], requires: []},
    });
  });

  it('reports nothing for the same declarations', () => {
    const manifest = parsePluginManifest(html('<meta name="fwlite-plugin-permissions" content="edit">'));
    const none = {permissions: [], contexts: [], requires: []};
    expect(compareManifests(manifest, manifest)).toEqual({added: none, removed: none});
  });
});
