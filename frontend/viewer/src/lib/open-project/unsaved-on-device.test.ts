import {beforeEach, describe, expect, it} from 'vitest';

import type {IProjectModel} from '$lib/dotnet-types';
import {deleteProjectAndUnsaved, forgetDeletion, hasUnsavedOnDevice, localProjects} from './unsaved-on-device';

describe('deleting a project', () => {
  beforeEach(() => {
    sessionStorage.clear();
    localStorage.clear();
    sessionStorage.setItem('draft-task:crdt:one:', '[["a", "text"]]');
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

  describe('while the window is closed', () => {
    const neverAnswered = () => new Promise<void>(() => {});

    it('takes what is not saved the next time the projects are listed without it', async () => {
      void deleteProjectAndUnsaved(service([], neverAnswered), 'one');
      await localProjects(service(['one', 'other']));
      expect(await hasUnsavedOnDevice('crdt', 'one')).toBe(true);
      await localProjects(service(['other']));
      expect(await hasUnsavedOnDevice('crdt', 'one')).toBe(false);

      sessionStorage.setItem('draft-task:crdt:one:', '[["a", "of a new copy"]]');
      await localProjects(service(['other']));
      expect(await hasUnsavedOnDevice('crdt', 'one')).toBe(true);
    });

    it.each([
      ['the project is opened again', () => { void deleteProjectAndUnsaved(service([], neverAnswered), 'one'); forgetDeletion('one'); return Promise.resolve(); }],
      ['the deletion failed', () => deleteProjectAndUnsaved(service(['one'], fail), 'one').catch(() => {})],
      ['no deletion began', () => Promise.resolve()],
    ])('keeps it when %s', async (_, before) => {
      await before();
      await localProjects(service([]));
      expect(await hasUnsavedOnDevice('crdt', 'one')).toBe(true);
    });
  });
});
