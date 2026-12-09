import {
  KNOWN_PLUGIN_CONTEXTS,
  KNOWN_PLUGIN_HOST_FEATURES,
  KNOWN_PLUGIN_PERMISSIONS,
  PLUGIN_API_VERSION,
  type PluginContext,
  type PluginHostFeature,
  type PluginPermission,
} from './plugin-api-types';

/**
 * What a plugin declares about itself in its HTML `<meta name="fwlite-plugin-*">` tags.
 * The manifest lives in the HTML (single file stays the whole truth); it's extracted into the
 * Plugin entity when saved — so lists and menus never need the file — and re-parsed from the
 * actual HTML whenever it matters for safety (consent screen, sandbox CSP, {@link needsNewerApp}).
 */
export interface PluginManifest {
  /** The plugin API version it was written for: 1 when it doesn't say, 0 when the value isn't a number. */
  apiVersion: number;
  permissions: PluginPermission[];
  contexts: PluginContext[];
  requires: PluginHostFeature[];
  /** Exactly as declared. A newer FieldWorks Lite may know them, or they're mistakes (e.g. `Edit`). */
  unknownPermissions: string[];
  unknownRequires: string[];
}

export type StoredManifest = {apiVersion: number; permissions: string[]; contexts: string[]; requires: string[]};

export function parsePluginManifest(html: string): PluginManifest {
  const doc = new DOMParser().parseFromString(html, 'text/html');
  const permissions = splitTokens(metaTokens(doc, 'fwlite-plugin-permissions'), KNOWN_PLUGIN_PERMISSIONS);
  const requires = splitTokens(metaTokens(doc, 'fwlite-plugin-requires'), KNOWN_PLUGIN_HOST_FEATURES);
  return {
    apiVersion: parseApiVersion(metaContent(doc, 'fwlite-plugin-api')),
    permissions: permissions.known,
    contexts: splitTokens(metaTokens(doc, 'fwlite-plugin-contexts'), KNOWN_PLUGIN_CONTEXTS).known,
    requires: requires.known,
    unknownPermissions: permissions.unknown,
    unknownRequires: requires.unknown,
  };
}

/**
 * Unknown permissions and requirements are stored too, so an app that doesn't know them can still
 * list the plugin as needing a newer FieldWorks Lite. Unknown contexts are dropped: a plugin is
 * simply not offered where this app doesn't know to offer it.
 */
export function manifestToStored(manifest: PluginManifest): StoredManifest {
  return {
    apiVersion: manifest.apiVersion,
    permissions: [...manifest.permissions, ...fitForStorage(manifest.unknownPermissions)],
    contexts: manifest.contexts,
    requires: [...manifest.requires, ...fitForStorage(manifest.unknownRequires)],
  };
}

// PluginValidator caps a list at 20 tokens of 50 characters. One unknown token is enough to flag the plugin.
function fitForStorage(unknownTokens: string[]): string[] {
  return [...new Set(unknownTokens.map(token => token.slice(0, 50)))].slice(0, 5);
}

/** Reads a manifest off a saved plugin entity, which a newer FieldWorks Lite may have written. */
export function manifestFromStored(stored: StoredManifest): PluginManifest {
  const permissions = splitTokens(stored.permissions, KNOWN_PLUGIN_PERMISSIONS);
  const requires = splitTokens(stored.requires, KNOWN_PLUGIN_HOST_FEATURES);
  return {
    apiVersion: stored.apiVersion,
    permissions: permissions.known,
    contexts: splitTokens(stored.contexts, KNOWN_PLUGIN_CONTEXTS).known,
    requires: requires.known,
    unknownPermissions: permissions.unknown,
    unknownRequires: requires.unknown,
  };
}

/**
 * True when this app must not run the plugin: it targets a newer plugin API, or asks for a
 * permission this app doesn't know, which running would silently drop. Unknown requirements don't
 * block; like unmet ones, they're a warning on the consent card.
 */
export function needsNewerApp(manifest: PluginManifest): boolean {
  return !isSupportedApiVersion(manifest.apiVersion) || manifest.unknownPermissions.length > 0;
}

export function isSupportedApiVersion(apiVersion: number): boolean {
  return apiVersion >= 1 && apiVersion <= PLUGIN_API_VERSION;
}

function parseApiVersion(content: string): number {
  if (!content.trim()) return 1;
  // parseInt, so a "2.0" still reads as 2 and is refused rather than run as 1.
  const version = Number.parseInt(content, 10);
  // The entity stores an int.
  return Number.isNaN(version) || version < 1 || version > 0x7fffffff ? 0 : version;
}

function metaContent(doc: Document, metaName: string): string {
  return doc.querySelector(`meta[name="${metaName}"]`)?.getAttribute('content') ?? '';
}

function metaTokens(doc: Document, metaName: string): string[] {
  return metaContent(doc, metaName).split(/[\s,]+/).filter(Boolean);
}

function splitTokens<T extends string>(tokens: string[], known: readonly T[]): {known: T[]; unknown: string[]} {
  return {
    known: known.filter(token => tokens.includes(token)),
    unknown: [...new Set(tokens.filter(token => !(known as readonly string[]).includes(token)))],
  };
}

type ManifestTokens = Pick<PluginManifest, 'permissions' | 'contexts' | 'requires'>;

export interface ManifestChanges {
  added: ManifestTokens;
  removed: ManifestTokens;
}

/** What a new version of a plugin declares that the old one didn't, and the reverse. */
export function compareManifests(before: PluginManifest, after: PluginManifest): ManifestChanges {
  function difference<T extends string>(from: T[], without: T[]): T[] {
    return from.filter(token => !without.includes(token));
  }
  return {
    added: {
      permissions: difference(after.permissions, before.permissions),
      contexts: difference(after.contexts, before.contexts),
      requires: difference(after.requires, before.requires),
    },
    removed: {
      permissions: difference(before.permissions, after.permissions),
      contexts: difference(before.contexts, after.contexts),
      requires: difference(before.requires, after.requires),
    },
  };
}
