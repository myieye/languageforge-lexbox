/* eslint-disable @typescript-eslint/naming-convention -- the keys are CommitHelpers.PluginIdProp and PluginNameProp on the .NET side */
import {describe, expect, it} from 'vitest';
import {pluginOf} from './utils';

describe('pluginOf', () => {
  it('is undefined for a commit no plugin made', () => {
    expect(pluginOf({extraMetadata: {SyncDate: '2026-01-01'}})).toBeUndefined();
  });

  it('reads the plugin id and name', () => {
    expect(pluginOf({extraMetadata: {PluginId: 'p1', PluginName: 'Word importer'}})).toEqual({id: 'p1', name: 'Word importer'});
  });

  it('keeps a plugin that has no name', () => {
    expect(pluginOf({extraMetadata: {PluginId: 'p1'}})).toEqual({id: 'p1', name: undefined});
  });
});
