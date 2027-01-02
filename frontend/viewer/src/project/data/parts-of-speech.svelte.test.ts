import {readFileSync} from 'node:fs';
import type {IPartOfSpeech, IWritingSystem} from '$lib/dotnet-types';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import type {ProjectContext} from '$project/project-context.svelte';
import {describe, expect, it, vi} from 'vitest';
import type {MorphTypesService} from './morph-types.svelte';
import {PartOfSpeechService} from './parts-of-speech.svelte';
import {STANDARD_PARTS_OF_SPEECH} from './standard-parts-of-speech';
import {WritingSystemService} from './writing-system-service.svelte';

const NOUN = 'a8e41fd3-e343-4c7c-aa05-01ea3dd5cfb5';
const ADVERB = '46e4fe08-ffa0-4c8b-bf98-2c56f38904d9';
const CONNECTIVE = '6e0682a7-efd4-43c9-b083-22c4ce245419';

function pos(id: string, name: Record<string, string>): IPartOfSpeech {
  return {id, name, predefined: false};
}

/** `synced` arrive with the next fetch, like changes from another device */
function setup({project = [], synced = [], analysis = ['en'], role, write = true}: {
  project?: IPartOfSpeech[];
  synced?: IPartOfSpeech[];
  analysis?: string[];
  role?: UserProjectRole;
  write?: boolean;
} = {}) {
  let stored = [...project];
  const resource = $state({current: stored});
  const api = {
    createPartOfSpeech: vi.fn((created: IPartOfSpeech) => {
      stored = [...stored, created];
      return Promise.resolve(created);
    }),
    updatePartOfSpeech: vi.fn((_before: IPartOfSpeech, after: IPartOfSpeech) => {
      stored = stored.map(p => p.id === after.id ? after : p);
      return Promise.resolve(after);
    }),
  };
  const projectContext = {
    api,
    features: {write},
    projectData: role && {role},
    apiResource: () => ({
      get current() { return resource.current; },
      refetch: () => {
        stored = [...stored, ...synced.splice(0)];
        resource.current = stored;
        return Promise.resolve();
      },
    }),
  } as unknown as ProjectContext;
  const wsContext = {
    apiResource: () => ({current: {vernacular: [], analysis: analysis.map(wsId => ({wsId}) as IWritingSystem)}}),
  } as unknown as ProjectContext;
  const service = new PartOfSpeechService(projectContext, new WritingSystemService(wsContext, {} as MorphTypesService));
  return {service, api};
}

function standard(service: PartOfSpeechService, id: string) {
  return service.missingStandard.find(p => p.id === id);
}

describe('standard parts of speech', () => {
  it('has the same ids as the backend', () => {
    const backend = readFileSync('../../backend/FwLite/MiniLcm/Validators/CanonicalGuidsPartOfSpeech.cs', 'utf8');
    const ids = [...backend.matchAll(/\/\/ ([0-9a-f-]{36})$/gm)].map(match => match[1]);
    expect(ids).toHaveLength(58);
    expect(STANDARD_PARTS_OF_SPEECH.map(p => p.id).sort()).toEqual(ids.sort());
  });

  it('leaves out what the project has, by id or by name', () => {
    const {service} = setup({project: [pos(NOUN, {en: 'Nomina'}), pos('custom', {en: ' adverb'})]});
    expect(standard(service, NOUN)).toBeUndefined();
    expect(standard(service, ADVERB)).toBeUndefined();
    expect(service.missingStandard).toHaveLength(56);
  });

  it('is named in the analysis writing systems of the project', () => {
    const {service} = setup({analysis: ['fr-CA', 'en', 'en-fonipa', 'pt']});
    expect(standard(service, NOUN)!.name).toEqual({'fr-CA': 'Nom', en: 'Noun'});
  });

  it('is named in English when the list has none of the languages of the project', () => {
    const {service} = setup({analysis: ['swh', 'pt']});
    expect(standard(service, NOUN)).toMatchObject({name: {swh: 'Noun'}, label: 'Noun'});
  });
});

describe('finding near duplicates', () => {
  it('counts a name in any writing system, whatever its case, as taken', () => {
    const {service} = setup({project: [pos('custom', {en: 'Ideophone', pt: 'Ideofone'})], analysis: ['en', 'pt']});
    expect(service.isTaken(' ideofone ')).toBe(true);
    expect(service.isTaken('Ideo')).toBe(false);
    expect(service.isTaken('Ideófone')).toBe(false);
  });

  it('counts a standard name in any language as taken', () => {
    expect(setup().service.isTaken('Adverbe')).toBe(true);
  });

  it('finds a renamed standard item by its standard name, but lets that name be used again', () => {
    const {service} = setup({project: [pos(CONNECTIVE, {en: 'Conjunction'})]});
    expect(service.matchingName(service.current[0], 'connect')).toBe('Connective');
    expect(service.isTaken('Connective')).toBe(false);
  });

  it('finds a name inside what was typed, ignoring accents', () => {
    const {service} = setup({project: [pos('a', {en: 'Partícula'}), pos('b', {en: 'X'})]});
    const [particle, x] = service.current;
    expect(service.matchingName(particle, 'particulas')).toBe('Partícula');
    expect(service.matchingName(x, 'particulas')).toBeUndefined();
  });
});

describe('add', () => {
  it('stores a typed name in the first analysis writing system', async () => {
    const {service, api} = setup({analysis: ['pt', 'en']});
    const added = await service.addNamed(' Ideofone ');
    expect(added.name).toEqual({pt: 'Ideofone'});
    expect(api.createPartOfSpeech).toHaveBeenCalledOnce();
    expect(service.current.map(p => p.label)).toEqual(['Ideofone']);
  });

  it('keeps the id of a standard item', async () => {
    const {service, api} = setup();
    await service.add(standard(service, ADVERB)!);
    expect(api.createPartOfSpeech.mock.calls[0][0]).toMatchObject({id: ADVERB, name: {en: 'Adverb'}, predefined: true});
  });

  it.each([
    ['the same standard item', pos(ADVERB, {en: 'Adverbial'})],
    ['the same name', pos('from-sync', {en: 'adverb'})],
  ])('returns %s when a sync has brought it since', async (_, fromSync) => {
    const {service, api} = setup({synced: [fromSync]});
    const added = await service.add(standard(service, ADVERB)!);
    expect(added.id).toBe(fromSync.id);
    expect(api.createPartOfSpeech).not.toHaveBeenCalled();
  });
});

describe('rename', () => {
  it('shows the new name for the copies in senses', async () => {
    const copyInSense = pos('custom', {en: 'Ideofone'});
    const {service} = setup({project: [copyInSense]});
    await service.rename(service.current[0], {en: 'Ideophone'});
    expect(service.getCurrentLabel(copyInSense)).toBe('Ideophone');
    expect(service.getLabel(copyInSense)).toBe('Ideofone');
  });

  it('says to the backend only what the user changed, on top of what somebody else changed meanwhile', async () => {
    const opened = pos(ADVERB, {en: 'Adverb', pt: 'Advérbio'});
    const {service, api} = setup({project: [opened]});
    await api.updatePartOfSpeech(opened, {...opened, name: {...opened.name, en: 'Theirs'}});

    expect(await service.rename(opened, {en: 'Mine', pt: 'Meu'})).toEqual(['Mine']);

    expect(api.updatePartOfSpeech).toHaveBeenLastCalledWith(
      {...opened, name: {en: 'Theirs', pt: 'Advérbio'}},
      {...opened, name: {en: 'Theirs', pt: 'Meu'}},
    );
  });
});

describe('canManage', () => {
  it.each([
    [undefined, true, true],
    [UserProjectRole.Manager, true, true],
    [UserProjectRole.Editor, true, true],
    [UserProjectRole.EditorLite, true, false],
    [UserProjectRole.Observer, false, false],
  ])('role %s with write %s: %s', (role, write, expected) => {
    expect(setup({role, write}).service.canManage).toBe(expected);
  });
});
