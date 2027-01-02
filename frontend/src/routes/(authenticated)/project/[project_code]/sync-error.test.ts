import { describe, expect, it } from 'vitest';
import { syncErrorForUser } from './sync-error';

describe('syncErrorForUser', () => {
  it('keeps what is written for people', () => {
    expect(syncErrorForUser('ProjectIncompatible', 'Nothing was synced, because ...')).toBe(
      'Nothing was synced, because ...',
    );
  });

  it.each(['SendReceiveFailed', 'SyncBlocked', 'UnknownError'])('leaves out the technical text of %s', (status) => {
    expect(syncErrorForUser(status, 'System.Exception: broken\n   at Foo.Bar()')).toBeUndefined();
  });

  it('finds the sentence for people in the output of Send/Receive', () => {
    const output =
      'Send/Receive before CRDT sync failed. Output: pulling\nSync failure: Somebody opened this project in a newer version.\nabort';
    expect(syncErrorForUser('SendReceiveFailed', output)).toBe('Somebody opened this project in a newer version.');
  });
});
