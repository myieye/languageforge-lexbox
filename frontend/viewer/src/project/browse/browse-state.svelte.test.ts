import {beforeEach, describe, expect, it} from 'vitest';
import type {IMiniLcmJsInvokable, IPartOfSpeech, IPublication, ISemanticDomain} from '$lib/dotnet-types';
import {BrowseState} from './browse-state.svelte';
import {noFilters} from './list-query';

const key = 'browse-state:crdt:project';
const domain = {id: 'domain', code: '1.2', name: {en: 'World'}} as unknown as ISemanticDomain;
const noun = {id: 'noun', name: {en: 'Noun'}} as unknown as IPartOfSpeech;
const main = {id: 'main', name: {en: 'Main'}} as unknown as IPublication;

function project(domains = [domain], partsOfSpeech = [noun], publications = [main]) {
  return {
    getSemanticDomains: () => Promise.resolve(domains),
    getPartsOfSpeech: () => Promise.resolve(partsOfSpeech),
    getPublications: () => Promise.resolve(publications),
  } as unknown as IMiniLcmJsInvokable;
}

function saveFilters() {
  const state = new BrowseState(key);
  state.query.search = 'kept';
  Object.assign(state.query.filters, {semanticDomain: domain, partOfSpeech: noun, publication: main, missing: 'senses'});
  state.save();
}

describe('BrowseState after a reload', () => {
  beforeEach(() => sessionStorage.clear());

  it('has nothing to look up without such a filter', () => {
    const state = new BrowseState(key);
    state.query.search = 'kept';
    state.save();
    expect(new BrowseState(key).filtersReady).toBe(true);
  });

  it('saves only ids, and brings the filters back as the project has them now', async () => {
    saveFilters();
    expect(sessionStorage.getItem(key)).not.toMatch(/World|Noun|Main/);

    const state = new BrowseState(key);
    expect(state.filtersReady).toBe(false);
    const renamed = {...domain, code: '1.3'};
    await state.lookUpFilters(project([renamed]));
    expect(state.filtersReady).toBe(true);
    expect(state.query.search).toBe('kept');
    expect(state.query.filters).toEqual({...noFilters(), missing: 'senses', semanticDomain: renamed, partOfSpeech: noun, publication: main});
  });

  it('drops a filter whose item was deleted', async () => {
    saveFilters();
    const state = new BrowseState(key);
    await state.lookUpFilters(project([domain], [], []));
    expect(state.query.filters).toEqual({...noFilters(), missing: 'senses', semanticDomain: domain});
  });

  it('keeps the filters when it is saved before they were looked up', async () => {
    saveFilters();
    new BrowseState(key).save();
    const state = new BrowseState(key);
    await state.lookUpFilters(project());
    expect(state.query.filters.publication).toEqual(main);
  });

  it('leaves alone what the user did meanwhile', async () => {
    saveFilters();
    const other = {...main, id: 'other'};
    const picked = new BrowseState(key);
    let lookup = picked.lookUpFilters(project());
    picked.query.filters.publication = other;
    await lookup;
    expect(picked.query.filters).toMatchObject({publication: other, partOfSpeech: noun});

    const reset = new BrowseState(key);
    lookup = reset.lookUpFilters(project());
    reset.query.filters = noFilters();
    await lookup;
    expect(reset.query.filters).toEqual(noFilters());
  });

  it('shows the list without the filters when they cannot be looked up', async () => {
    saveFilters();
    const state = new BrowseState(key);
    const offline = {...project(), getPublications: () => Promise.reject(new Error('offline'))};
    await expect(state.lookUpFilters(offline)).rejects.toThrow('offline');
    expect(state.filtersReady).toBe(true);
  });
});
