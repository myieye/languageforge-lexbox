import {gt} from 'svelte-i18n-lingui';
import type {ILeftOutPart} from '$lib/dotnet-types';
import {AppNotification} from '$lib/notifications/notifications';
import {useDescribeLeftOut} from './left-out';

/** Tells the user what a restore could not bring back. */
export function useReportLeftOut(): (leftOut: ILeftOutPart[]) => void {
  const describe = useDescribeLeftOut();

  return (leftOut) => {
    if (!leftOut.length) return;
    AppNotification.display(gt`Restored without these, because they no longer exist:`, {
      type: 'warning',
      timeout: 'long',
      description: leftOut.map(describe).join('\n'),
    });
  };
}
