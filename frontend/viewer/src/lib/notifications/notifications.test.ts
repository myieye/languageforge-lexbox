import {beforeEach, describe, expect, it, vi} from 'vitest';
import {toast} from 'svelte-sonner';

import {AppNotification} from './notifications';

describe('AppNotification.promise', () => {
  const options = {
    loading: 'Downloading',
    success: () => 'Downloaded',
    error: () => 'Failed',
    action: {label: 'Open', onClick: () => {}},
  };
  function current() {
    return toast.getActiveToasts()[0];
  }

  beforeEach(() => {
    toast.dismiss();
  });

  it('offers the action once the promise succeeds', async () => {
    AppNotification.promise(Promise.resolve(), options);
    expect(current()).toMatchObject({type: 'loading', title: 'Downloading'});
    expect(current().action).toBeUndefined();

    await vi.waitFor(() => expect(current()).toMatchObject({type: 'success', title: 'Downloaded', action: options.action}));
  });

  it('offers no action when the promise fails', async () => {
    AppNotification.promise(Promise.reject(new Error('offline')), options);

    await vi.waitFor(() => expect(current()).toMatchObject({type: 'error', title: 'Failed'}));
    expect(current().action).toBeUndefined();
  });

  it('offers the error action only when the promise fails', async () => {
    const errorAction = {label: 'Reopen', onClick: () => {}};
    AppNotification.promise(Promise.reject(new Error('no launcher')), {...options, errorAction});
    expect(current().action).toBeUndefined();
    await vi.waitFor(() => expect(current()).toMatchObject({type: 'error', title: 'Failed', action: errorAction}));
    // svelte-sonner's own update must not take it away again
    await new Promise(resolve => setTimeout(resolve));
    expect(current()).toMatchObject({type: 'error', title: 'Failed', action: errorAction});

    toast.dismiss();
    AppNotification.promise(Promise.resolve(), {...options, errorAction});
    await vi.waitFor(() => expect(current()).toMatchObject({type: 'success', action: options.action}));
  });
});
