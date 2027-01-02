import {setFlagsFromString} from 'node:v8';
import {runInNewContext} from 'node:vm';
import {flushSync, mount, unmount} from 'svelte';
import {expect, it} from 'vitest';
import AwaitedValue from './AwaitedValue.svelte';

/** Svelte before 5.62 kept every value that an `await` block had shown, such as the changes in Activity, for as long as the app was open. */
it('lets go of what an await block has shown', async () => {
  setFlagsFromString('--expose-gc');
  const gc = runInNewContext('gc') as () => void;
  const shown: WeakRef<object>[] = [];

  for (let i = 0; i < 50; i++) await show(`text ${i}`);
  // The last one can still be on the stack or in a queue
  await new Promise((resolve) => setTimeout(resolve));
  gc();

  expect(shown.filter((ref) => ref.deref()).length).toBeLessThan(5);

  async function show(text: string) {
    const value = {text};
    shown.push(new WeakRef(value));
    const component = mount(AwaitedValue, {target: document.body, props: {value: Promise.resolve(value)}});
    await new Promise((resolve) => setTimeout(resolve));
    flushSync();
    expect(document.body.textContent).toContain(text);
    await unmount(component);
  }
});
