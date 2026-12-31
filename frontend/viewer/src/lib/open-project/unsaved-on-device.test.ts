import {beforeEach, describe, expect, it} from 'vitest';

import type {IProjectModel} from '$lib/dotnet-types';
import {deleteProjectAndUnsaved, hasUnsavedOnDevice} from './unsaved-on-device';

describe('deleting a project', () => {
  beforeEach(() => {
    localStorage.clear();
    localStorage.setItem('add-words-draft:session:crdt:one:word', '{"word": "text"}');
  });

  function service(projects: string[], deleteProject = () => Promise.resolve()) {
    return {deleteProject, localProjects: () => Promise.resolve(projects.map((code) => ({code, crdt: true}) as IProjectModel))};
  }
  const fail = () => Promise.reject(new Error('Simulated: a file is in use'));

  it('takes what is not saved with it', async () => {
    await deleteProjectAndUnsaved(service([]), 'one');
    expect(await hasUnsavedOnDevice('crdt', 'one')).toBe(false);
  });

  it('keeps what is not saved when the project is still there', async () => {
    await expect(deleteProjectAndUnsaved(service(['one'], fail), 'one')).rejects.toThrow('in use');
    expect(await hasUnsavedOnDevice('crdt', 'one')).toBe(true);
  });

  it('takes it too when only the rest of its files stays', async () => {
    await expect(deleteProjectAndUnsaved(service(['other'], fail), 'one')).rejects.toThrow('in use');
    expect(await hasUnsavedOnDevice('crdt', 'one')).toBe(false);
  });
});
