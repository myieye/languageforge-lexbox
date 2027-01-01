/** With these, the server sends the output of a program or a stack trace */
const TECHNICAL = ['SendReceiveFailed', 'SyncBlocked', 'UnknownError'];

/** What the server says about a failed sync, or undefined if that isn't written for people */
export function syncErrorForUser(status: string, error: string): string | undefined {
  if (!TECHNICAL.includes(status)) return error;
  return /^.*?Sync failure: *(.+)$/m.exec(error)?.[1].trim();
}
