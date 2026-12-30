import {beforeEach, describe, expect, it, vi} from 'vitest';
import {ReviewState, type IEntry, type IEntryReview} from '$lib/dotnet-types';
import {ReviewSigns} from './review-signs.svelte';

function rows(...ids: string[]): Map<number, IEntry> {
  return new Map(ids.map((id, index) => [index, {id} as IEntry]));
}

describe('ReviewSigns', () => {
  let stored: Record<string, ReviewState>;
  let signs: ReviewSigns;
  const getEntryReviews = vi.fn();

  function answer(ids: string[]): IEntryReview[] {
    return ids.map(entryId => ({entryId, state: stored[entryId], seen: []}));
  }

  beforeEach(() => {
    stored = {a: ReviewState.Reviewed, b: ReviewState.NotReviewed, c: ReviewState.ChangedSince};
    signs = new ReviewSigns();
    getEntryReviews.mockReset().mockImplementation((ids: string[]) => Promise.resolve(answer(ids)));
  });

  it('asks for all rows at once, and for more rows only when they are loaded', async () => {
    const entries = rows('a', 'b');
    await signs.load({getEntryReviews}, entries);
    expect([signs.of('a'), signs.of('b'), signs.of('c')]).toEqual([ReviewState.Reviewed, ReviewState.NotReviewed, undefined]);
    await signs.load({getEntryReviews}, entries);
    entries.set(2, {id: 'c'} as IEntry);
    await signs.load({getEntryReviews}, entries);
    expect(getEntryReviews.mock.calls).toEqual([[['a', 'b']], [['c']]]);
    expect(signs.of('c')).toBe(ReviewState.ChangedSince);
  });

  it('asks again for rows that were loaded again, and shows the old sign until then', async () => {
    await signs.load({getEntryReviews}, rows('a'));
    stored.a = ReviewState.ChangedSince;
    const again = signs.load({getEntryReviews}, rows('a'));
    expect(signs.of('a')).toBe(ReviewState.Reviewed);
    await again;
    expect(signs.of('a')).toBe(ReviewState.ChangedSince);
  });

  it('keeps the newer answer when the older one comes last', async () => {
    let answerFirst!: (reviews: IEntryReview[]) => void;
    getEntryReviews.mockImplementationOnce(() => new Promise(resolve => answerFirst = resolve));
    const older = answer(['a']);
    const first = signs.load({getEntryReviews}, rows('a'));
    stored.a = ReviewState.ChangedSince;
    await signs.load({getEntryReviews}, rows('a'));
    answerFirst(older);
    await first;
    expect(signs.of('a')).toBe(ReviewState.ChangedSince);
  });

  it('a failed question leaves the rows without a sign', async () => {
    const log = vi.spyOn(console, 'error').mockImplementation(() => undefined);
    getEntryReviews.mockRejectedValueOnce(new Error('closed'));
    await signs.load({getEntryReviews}, rows('a'));
    expect(signs.of('a')).toBeUndefined();
    expect(log).toHaveBeenCalledOnce();
    log.mockRestore();
  });
});
