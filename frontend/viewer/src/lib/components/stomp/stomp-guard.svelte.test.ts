import {afterEach, beforeEach, describe, expect, it, vi} from 'vitest';

import type {IRichString} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IRichString';
import {StompGuard} from './stomp-guard.svelte';
import {tick} from 'svelte';
import {watch} from 'runed';

describe('StompGuard', () => {
  let stompGuard: StompGuard<number>;
  let parentValue = $state(42);
  let cleanup: () => void;

  beforeEach(() => {
    cleanup = $effect.root(() => {
      stompGuard = new StompGuard(
        () => parentValue,
        (value) => (parentValue = value),
      );
    });
  });

  afterEach(() => {
    cleanup();
  });

  it('initializes with the parent value', () => {
    expect(stompGuard.value).toBe(parentValue);
  });

  it('accepts parent values when not dirty', () => {
    parentValue = 100; // parent change
    expect(stompGuard.value).toBe(100); // was accepted
  });

  it('pushs changes to parent', () => {
    stompGuard.value = 100; // make dirty
    expect(stompGuard.value).toBe(100);
    expect(parentValue).toBe(100); // parent was updated
  });

  it('ignores parent values when dirty', () => {
    stompGuard.value = 100; // make dirty
    expect(stompGuard.value).toBe(100);
    parentValue = 200; // parent change
    expect(stompGuard.value).toBe(100); // was ignored
  });

  it('reverts new parent values when ignored', async () => {
    stompGuard.value = 100; // make dirty
    parentValue = 200; // parent change
    expect(stompGuard.value).toBe(100); // was ignored
    await tick();
    expect(parentValue).toBe(100); // parent was reverted
  });

  it('starts accepting parent changes again after a flush', () => {
    stompGuard.value = 100; // make dirty
    stompGuard.commitAndUnlock();
    parentValue = 200; // parent change
    expect(stompGuard.value).toBe(200); // was accepted
  });

  it("does NOT guard against stomping deep changes, because StompGuard can't detect them", async () => {
    let parentObjValue = $state({value: 42});
    let objStompGuard: StompGuard<{value: number}>;
    const cleanup = $effect.root(() => {
      objStompGuard = new StompGuard(
        () => parentObjValue,
        (value) => (parentObjValue = value),
      );
    });
    objStompGuard!.value.value = 100; // deep change from child
    expect(objStompGuard!.value.value).toBe(100);
    await tick();
    // svelte-ignore state_referenced_locally -- mutating the proxy in place is the point of this test
    parentObjValue.value = 200; // parent change
    expect(objStompGuard!.value.value).toBe(200); // stomped the deep change
    cleanup();
  });

  it('hands each parent change to rebase while dirty and keeps what it returns', async () => {
    let parentList = $state.raw([1, 2]);
    function parent() {
      return parentList;
    }
    let listGuard: StompGuard<number[]>;
    const cleanup = $effect.root(() => {
      listGuard = new StompGuard(
        parent,
        (value) => (parentList = value),
        (incoming) => [...incoming.filter((n) => n !== 1), 3], // the local changes: removed 1, added 3
      );
    });
    listGuard!.value = [2, 3];
    parentList = [1, 2, 4]; // parent added 4
    await tick();
    expect(parent()).toEqual([2, 4, 3]);
    expect(listGuard!.value).toEqual([2, 4, 3]);
    listGuard!.commitAndUnlock();
    cleanup();
  });

  it('keeps subscribers up to date when it becomes dirty', async () => {
    const parentValue = $state(42);
    let stompGuard: StompGuard<number>;
    let derivedValue: number | undefined = undefined;
    const cleanup = $effect.root(() => {
      stompGuard = new StompGuard(
        () => parentValue,
        /* no-op to ensure subscribers are actually using the guarded value */
        (_value) => {},
      );
      watch(
        () => stompGuard.value,
        (newValue) => {
          derivedValue = newValue;
        },
      );
    });
    await tick(); // let effects run
    expect(derivedValue).toBe(42); // Ensure the derived value is subscribed

    stompGuard!.value = 100; // make dirty/update
    await tick();
    expect(derivedValue).toBe(100); // derived value is listening to the guard value
    cleanup();
  });

  describe('a text from elsewhere that the local text replaces', () => {
    let guard: StompGuard<string | IRichString | undefined>;
    let text = $state.raw<string | IRichString | undefined>('old');
    let stop: () => void;

    beforeEach(() => {
      vi.useFakeTimers({toFake: ['Date']});
      text = 'old';
      stop = $effect.root(() => {
        guard = new StompGuard(
          () => text,
          (value) => (text = value),
        );
      });
    });
    afterEach(() => {
      stop();
      vi.useRealTimers();
    });

    async function arrives(incoming: typeof text) {
      text = incoming;
      await tick();
    }

    it('is known while typing and after leaving the field, until the next change', async () => {
      guard.value = 'mine';
      expect(guard.replacedText).toBeUndefined();
      await arrives('theirs');
      expect(guard.value).toBe('mine');
      expect(guard.replacedText).toBe('theirs');

      guard.value = 'mine!';
      guard.commitAndUnlock();
      await arrives('mine!');
      expect(guard.replacedText).toBe('theirs');

      // Typing goes on at once, e.g. after Enter: nobody could read it yet
      guard.value = 'mine!!';
      expect(guard.replacedText).toBe('theirs');
      guard.commitAndUnlock();
      vi.setSystemTime(Date.now() + 6000);
      guard.value = 'mine!!!'; // still without a look at it
      expect(guard.replacedText).toBe('theirs');
      guard.commitAndUnlock();
      guard.enter();
      guard.value = 'mine again';
      expect(guard.replacedText).toBeUndefined();

      await arrives('theirs again');
      guard.commitAndUnlock();
      guard.value = 'theirs again'; // so nothing is replaced any more
      expect(guard.replacedText).toBeUndefined();
    });

    it('is known too when only the save found it', async () => {
      guard.value = 'mine';
      guard.commitAndUnlock();
      expect(guard.showReplaced('mine', 'theirs')).toBeDefined();
      expect(guard.replacedText).toBe('theirs');
      await arrives('mine');
      expect(guard.replacedText).toBe('theirs');
      await arrives('changed again');
      expect(guard.replacedText).toBeUndefined();

      // The same field in a dialog, which doesn't have what was typed
      expect(guard.showReplaced('mine', 'theirs')).toBeUndefined();
      // Typing goes on already
      guard.value = 'more';
      expect(guard.showReplaced('mine', 'theirs')).toBeDefined();
      expect(guard.replacedText).toBe('theirs');
      expect(guard.showReplaced('mine', 'more')).toBeDefined();
      expect(guard.replacedText).toBeUndefined();
    });

    it('stays when the own save arrives while typing goes on', async () => {
      guard.value = 'mine';
      guard.commitAndUnlock();
      guard.showReplaced('mine', 'theirs');
      guard.value = 'mine!';
      await arrives('mine');
      expect(guard.value).toBe('mine!');
      expect(guard.replacedText).toBe('theirs');
      guard.commitAndUnlock();
      await arrives('mine!');
      guard.value = 'mine!!';
      await arrives('mine!');
      expect(guard.replacedText).toBe('theirs');

      // Another change, which nothing was saved over yet
      await arrives('theirs again');
      expect(guard.replacedText).toBe('theirs again');
      await arrives('mine!');
      expect(guard.replacedText).toBeUndefined();
    });

    it('goes when the change elsewhere is undone', async () => {
      guard.value = 'mine';
      await arrives('theirs');
      await arrives('theirs'); // another field changed
      expect(guard.replacedText).toBe('theirs');
      await arrives('old');
      expect(guard.value).toBe('mine');
      expect(guard.replacedText).toBeUndefined();
    });

    it('goes when a newer text is accepted', async () => {
      guard.value = 'mine';
      await arrives('theirs');
      guard.commitAndUnlock();
      await arrives('newer');
      expect(guard.value).toBe('newer');
      expect(guard.replacedText).toBeUndefined();
    });

    it('is empty when the text was cleared elsewhere', async () => {
      guard.value = 'mine';
      await arrives(undefined);
      expect(guard.replacedText).toBe('');
    });

    it('is not reported when nothing changed elsewhere', async () => {
      guard.value = 'saved by a hidden page';
      guard.commitAndUnlock();
      guard.value = 'saved by a hidden page, and typed on';
      await arrives('saved by a hidden page');
      expect(guard.value).toBe('saved by a hidden page, and typed on');
      expect(guard.replacedText).toBeUndefined();
      await arrives('saved by a hidden page'); // another field changed
      expect(guard.replacedText).toBeUndefined();
    });

    it('is not reported when a save is refused while typing on', async () => {
      guard.value = 'refused';
      guard.commitAndUnlock();
      guard.value = 'refused, and typed on';
      await arrives('old');
      expect(guard.replacedText).toBeUndefined();
    });

    it('goes when the save that replaced it is refused', async () => {
      guard.value = 'mine';
      await arrives('theirs');
      guard.commitAndUnlock();
      await arrives('theirs');
      expect(guard.value).toBe('theirs');
      expect(guard.replacedText).toBeUndefined();
    });

    it('ignores another encoding and formatting of the same text', async () => {
      await arrives({spans: [{text: 'caf\u00e9 noir', ws: 'fr'}]});
      guard.value = {spans: [{text: 'mine', ws: 'fr'}]};
      await arrives({
        spans: [
          {text: 'cafe\u0301', ws: 'fr'},
          {text: ' noir', ws: 'fr'},
        ],
      });
      expect(guard.replacedText).toBeUndefined();
      await arrives({spans: [{text: 'theirs', ws: 'fr'}]});
      expect(guard.replacedText).toBe('theirs');
    });
  });
});
