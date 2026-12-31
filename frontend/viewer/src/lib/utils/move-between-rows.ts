const ROW = '[role="row"]:not([data-skeleton], :disabled)';

/** For an element with role="grid": up and down move between its rows, as screen readers tell people to do there */
export function moveBetweenRows(event: KeyboardEvent & {currentTarget: HTMLElement}): void {
  if (event.key !== 'ArrowDown' && event.key !== 'ArrowUp') return;
  if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.defaultPrevented) return;
  const rows = [...event.currentTarget.querySelectorAll<HTMLElement>(ROW)];
  const current = rows.findIndex(row => row === event.target);
  if (current < 0) return;
  event.preventDefault();
  rows[current + (event.key === 'ArrowDown' ? 1 : -1)]?.focus();
}

/** For the search box above such rows: down goes to the first one */
export function enterRows(event: KeyboardEvent, results: HTMLElement | undefined): void {
  if (event.key !== 'ArrowDown' || event.isComposing || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
  event.preventDefault();
  results?.querySelector<HTMLElement>(ROW)?.focus();
}
