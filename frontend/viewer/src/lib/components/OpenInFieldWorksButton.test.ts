import {afterEach, expect, it, vi} from 'vitest';
import {mount, unmount} from 'svelte';
import {toast} from 'svelte-sonner';

import OpenInFieldWorksButton from './OpenInFieldWorksButton.svelte';

const openInFieldWorks = vi.fn<() => Promise<boolean>>();
vi.mock('$lib/services/app-launcher-service', () => ({useAppLauncherService: () => ({openInFieldWorks})}));
vi.mock('$project/project-context.svelte', () => ({useProjectContext: () => ({projectName: 'test'})}));

afterEach(() => {
  toast.dismiss();
});

it.each([
  {opened: true, type: 'success'},
  {opened: false, type: 'error'},
])('offers to reopen the project when opened in FieldWorks is $opened', async ({opened, type}) => {
  openInFieldWorks.mockResolvedValue(opened);
  const button = mount(OpenInFieldWorksButton, {target: document.body, props: {entry: {id: 'entry'} as never}});
  try {
    document.querySelector('button')!.click();
    await vi.waitFor(() => expect(toast.getActiveToasts()[0]).toMatchObject({type, action: {label: 'Reopen'}}));
  } finally {
    await unmount(button);
  }
});
