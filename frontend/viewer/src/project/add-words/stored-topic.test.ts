import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';
import {restoreTopic, storeTopic} from './stored-topic';

const hour = 60 * 60 * 1000;

describe('the topic that is kept on the device', () => {
  beforeEach(() => void vi.useFakeTimers({now: new Date('2026-05-04T09:00:00Z')}));
  afterEach(() => void vi.useRealTimers());

  it('is still there later on the same day, but not on the next', () => {
    const stored = storeTopic('fish', 'anna');
    vi.advanceTimersByTime(9 * hour);
    expect(restoreTopic(stored, 'anna')).toBe('fish');
    vi.advanceTimersByTime(14 * hour);
    expect(restoreTopic(stored, 'anna')).toBeUndefined();
  });

  it('belongs to who chose it', () => {
    expect(restoreTopic(storeTopic('fish', 'anna'), 'ben')).toBeUndefined();
    expect(restoreTopic(storeTopic('fish', 'anna'), undefined)).toBeUndefined();
  });

  it('stays when somebody signs in after choosing it', () => {
    expect(restoreTopic(storeTopic('fish', undefined), undefined)).toBe('fish');
    expect(restoreTopic(storeTopic('fish', undefined), 'anna')).toBe('fish');
  });

  it('is none when nothing was kept, or something else', () => {
    for (const stored of ['', 'fish', 'fish anna', 'fish anna soon']) expect(restoreTopic(stored, 'anna')).toBeUndefined();
  });

  it('is none when the clock was wrong when it was chosen', () => {
    const stored = storeTopic('fish', 'anna');
    vi.setSystemTime(new Date('2026-05-01T09:00:00Z'));
    expect(restoreTopic(stored, 'anna')).toBeUndefined();
  });
});
