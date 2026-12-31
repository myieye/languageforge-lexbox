import type {ReadonlyDeep} from 'type-fest';
import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {ReviewState, type IEntry, type IEntryReview, type IEntryWithReview} from '$lib/dotnet-types';
import {LOOK_FIRST_MS, OpenWordReview} from './open-word-review.svelte';

/** A word whose text is all its changes, so a test can say what somebody saw */
class FakeProject {
  changes: Record<string, string[]> = {a: ['a1'], b: ['b1']};
  marked: Record<string, string[]> = {};
  /** Answers wait here when it is set */
  held?: (() => void)[];

  entry(id: string): IEntry {
    return {id, lexemeForm: {en: this.changes[id].join(' ')}, senses: []} as unknown as IEntry;
  }
  getEntry = vi.fn((id: string) => Promise.resolve(this.entry(id)));
  getEntryWithReview = vi.fn(async (id: string): Promise<IEntryWithReview> => {
    const review: IEntryReview = {entryId: id, state: ReviewState.NotReviewed, seen: [...this.changes[id]]};
    const answer = {entry: this.entry(id), review};
    if (this.held) await new Promise<void>(resolve => this.held!.push(resolve));
    return answer;
  });
  markReviewed = vi.fn((entries: {entryId: string, seen: string[]}[]) => {
    entries.forEach(({entryId, seen}) => this.marked[entryId] = seen);
    return Promise.resolve(entries.length);
  });
}

describe('OpenWordReview', () => {
  let project: FakeProject;
  let open: OpenWordReview;
  /** The word on the screen */
  let screen: IEntry | undefined;

  const reload = async (id = 'a') => {
    const loaded = await open.load(id);
    if (open.show(loaded)) screen = loaded.entry;
  };
  const mark = (commit = () => Promise.resolve()) => open.mark(commit, loaded => {
    if (open.show(loaded)) screen = loaded.entry;
  });
  const edit = (change: string, store = () => Promise.resolve()) => {
    const text = `${screen!.lexemeForm.en} ${change}`;
    screen = {...screen!, lexemeForm: {en: text}};
    return open.saving(screen, async () => {
      await store();
      project.changes[screen!.id].push(change);
    });
  };

  beforeEach(async () => {
    vi.useFakeTimers();
    project = new FakeProject();
    open = new OpenWordReview(() => project, () => true, () => true);
    await reload();
    vi.advanceTimersByTime(LOOK_FIRST_MS);
  });
  afterEach(() => {
    open.destroy();
    vi.useRealTimers();
  });

  it('marks what was loaded, also when another change was stored since', async () => {
    project.changes.a.push('from the sync');
    expect(await mark()).toBe(true);
    expect(project.marked.a).toEqual(['a1']);
  });

  it('counts somebody else\'s change as seen only after it was on the screen for a moment', async () => {
    project.changes.a.push('from the sync');
    await reload();
    expect(open.changedWhileOpen).toBe(true);
    expect(open.canMark).toBe(false);
    expect(await mark()).toBe(false);
    expect(project.marked).toEqual({});

    vi.advanceTimersByTime(LOOK_FIRST_MS);
    expect(await mark()).toBe(true);
    expect(project.marked.a).toEqual(['a1', 'from the sync']);
    expect(open.changedWhileOpen).toBe(false);
  });

  it('counts an own edit as seen, also one that is still being typed when the button is pressed', async () => {
    await edit('mine');
    expect(await mark(() => edit('typed last'))).toBe(true);
    expect(project.marked.a).toEqual(['a1', 'mine', 'typed last']);
    expect(open.changedWhileOpen).toBe(false);
  });

  it('waits for a save that is still running', async () => {
    let finish!: () => void;
    const saving = edit('mine', () => new Promise(resolve => finish = resolve));
    const marking = mark();
    await vi.advanceTimersByTimeAsync(10);
    expect(project.markReviewed).not.toHaveBeenCalled();
    finish();
    await saving;
    expect(await marking).toBe(true);
    expect(project.marked.a).toEqual(['a1', 'mine']);
  });

  it('doesn\'t mark when somebody else\'s change comes back together with an own edit', async () => {
    project.changes.a.push('from the sync');
    await edit('mine');
    expect(await mark()).toBe(false);
    expect(project.marked).toEqual({});
    expect(screen!.lexemeForm.en).toBe('a1 from the sync mine');
    expect(open.changedWhileOpen).toBe(true);
  });

  it('nor when the word was reloaded with both while the save was still running', async () => {
    const marking = mark(async () => {
      project.changes.a.push('from the sync');
      await edit('mine');
      await reload();
    });
    expect(await marking).toBe(false);
    expect(project.marked).toEqual({});
  });

  it('doesn\'t mark text that couldn\'t be saved', async () => {
    const failed = edit('lost', () => Promise.reject(new Error('no space'))).catch(() => 'failed');
    expect(await failed).toBe('failed');
    expect(await mark()).toBe(false);
    expect(project.marked).toEqual({});
  });

  it('an own edit is no change by somebody else', async () => {
    await edit('one');
    const loading = reload();
    const saving = edit('two');
    await Promise.all([loading, saving]);
    await reload();
    expect(open.changedWhileOpen).toBe(false);
    expect(open.canMark).toBe(true);
  });

  describe('with a part that is saved on its own, e.g. a picture', () => {
    const withPart = (entry: ReadonlyDeep<IEntry>, saved: string) => ({...entry, lexemeForm: {en: `${entry.lexemeForm.en} ${saved}`}});
    const savePart = (store: () => Promise<void> = () => Promise.resolve()) => open.savingPart(async () => {
      project.changes.a.push('picture');
      await store();
      return 'picture';
    }, withPart);

    it('is no change by somebody else, whether the word is loaded again before or after the answer', async () => {
      await savePart(reload);
      expect(open.changedWhileOpen).toBe(false);
      await reload();
      expect(open.changedWhileOpen).toBe(false);
      expect(await mark()).toBe(true);
      expect(project.marked.a).toEqual(['a1', 'picture']);
    });

    it('loaded only after the answer', async () => {
      await savePart();
      await reload();
      expect(open.changedWhileOpen).toBe(false);
    });

    it('two of them before the word is loaded again', async () => {
      await savePart();
      await savePart();
      await reload();
      expect(open.changedWhileOpen).toBe(false);
    });

    it('an own edit while it is being saved', async () => {
      await open.savingPart(async () => {
        await edit('typed');
        project.changes.a.push('picture');
        return 'picture';
      }, withPart);
      await reload();
      expect(open.changedWhileOpen).toBe(false);
    });

    it('an own edit that isn\'t stored still stops a mark after it', async () => {
      await expect(edit('typed', () => Promise.reject(new Error('no space')))).rejects.toThrow('no space');
      await expect(open.savingPart(() => Promise.reject(new Error('too large')), entry => entry)).rejects.toThrow('too large');
      expect(await mark()).toBe(false);
    });

    it('still tells of somebody else\'s change that came at the same time', async () => {
      await savePart(async () => {
        project.changes.a.push('from the sync');
        await reload();
      });
      expect(open.changedWhileOpen).toBe(true);
      expect(open.canMark).toBe(false);
    });

    it('a mark waits for it, and one that fails leaves nothing behind', async () => {
      let finish!: () => void;
      const saving = savePart(() => new Promise(resolve => finish = resolve));
      const marking = mark();
      await vi.advanceTimersByTimeAsync(10);
      expect(project.markReviewed).not.toHaveBeenCalled();
      finish();
      await saving;
      expect(await marking).toBe(true);

      vi.advanceTimersByTime(LOOK_FIRST_MS);
      await expect(open.savingPart(() => Promise.reject(new Error('too large')), entry => entry)).rejects.toThrow('too large');
      expect(await mark()).toBe(true);
    });
  });

  it('drops an answer that a newer one overtook', async () => {
    project.held = [];
    const older = open.load('a');
    project.changes.a.push('newer');
    const newer = open.load('a');
    project.held.forEach(answer => answer());
    expect(open.show(await newer)).toBe(true);
    expect(open.show(await older)).toBe(false);
    expect(open.review!.seen).toEqual(['a1', 'newer']);
  });

  it('a second click right after the next word came up marks nothing', async () => {
    expect(await mark()).toBe(true);
    await reload('b');
    expect(await mark()).toBe(false);
    expect(Object.keys(project.marked)).toEqual(['a']);
    vi.advanceTimersByTime(LOOK_FIRST_MS);
    expect(await mark()).toBe(true);
    expect(Object.keys(project.marked)).toEqual(['a', 'b']);
  });

  it('marks the word it was pressed on when the user goes on before the edit is saved', async () => {
    let finish!: () => void;
    const saving = edit('mine', () => new Promise(resolve => finish = resolve));
    const marking = mark();
    const typed = screen!;
    const next = await open.load('b');
    open.show(next);
    screen = typed;
    finish();
    await saving;
    expect(await marking).toBe(true);
    expect(project.marked).toEqual({a: ['a1', 'mine']});
    expect(open.review!.entryId).toBe('b');
  });

  it('can be pressed again after it failed', async () => {
    project.markReviewed.mockRejectedValueOnce(new Error('locked'));
    await expect(mark()).rejects.toThrow('locked');
    expect(open.canMark).toBe(true);
    expect(await mark()).toBe(true);
  });

  it('asks a project without reviews only for the word', async () => {
    const plain = new OpenWordReview(() => project, () => false, () => false);
    project.getEntryWithReview.mockClear();
    const loaded = await plain.load('a');
    expect(plain.show(loaded)).toBe(true);
    expect(loaded.entry!.id).toBe('a');
    expect(project.getEntryWithReview).not.toHaveBeenCalled();
    vi.advanceTimersByTime(LOOK_FIRST_MS);
    expect(plain.canMark).toBe(false);
  });

  describe('in a project without any marks', () => {
    beforeEach(async () => {
      open.destroy();
      project.getEntryWithReview.mockClear();
      open = new OpenWordReview(() => project, () => true, () => false);
      await reload();
      vi.advanceTimersByTime(LOOK_FIRST_MS);
    });

    it('opening a word asks for nothing but the word', () => {
      expect(project.getEntryWithReview).not.toHaveBeenCalled();
      expect(open.review).toBeUndefined();
    });

    it('the first mark still says what was on the screen', async () => {
      await edit('mine');
      expect(await mark()).toBe(true);
      expect(project.marked.a).toEqual(['a1', 'mine']);
    });

    it('doesn\'t mark when the word has changed since it was opened', async () => {
      project.changes.a.push('from the sync');
      expect(await mark()).toBe(false);
      expect(project.marked).toEqual({});
      expect(open.changedWhileOpen).toBe(true);
      expect(screen!.lexemeForm.en).toBe('a1 from the sync');

      vi.advanceTimersByTime(LOOK_FIRST_MS);
      expect(await mark()).toBe(true);
      expect(project.marked.a).toEqual(['a1', 'from the sync']);
    });
  });
});
