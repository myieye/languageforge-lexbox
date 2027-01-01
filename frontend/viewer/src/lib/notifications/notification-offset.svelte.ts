let bottom = $state(0);

export const notificationOffset = {
  get bottom() {
    return bottom;
  },
};

/** For a page with buttons at its bottom, where notifications would lie over them. @returns a function that ends it */
export function keepNotificationsAbove(height: number): () => void {
  bottom = height;
  return () => {
    bottom = 0;
  };
}

let covered = $state(0);

export const openNotifications = {
  /** How much of the window's bottom they lie over */
  get height() {
    return covered;
  },
};

const GAP = 14; // sonner's own, also between the edges of a pile

function measure(outlet: HTMLElement): number {
  const list = outlet.querySelector<HTMLElement>('[data-sonner-toaster][data-y-position="bottom"]');
  // offsetHeight: they are still sliding in
  const heights = [...list?.querySelectorAll<HTMLElement>('[data-sonner-toast][data-visible="true"]:not([data-removed="true"])') ?? []]
    .map(({offsetHeight}) => offsetHeight);
  if (!list || !heights.length) return 0;
  const isPile = !list.querySelector('[data-expanded="true"]');
  const sum = isPile ? heights[0] : heights.reduce((a, b) => a + b);
  return window.innerHeight - list.getBoundingClientRect().bottom + sum + GAP * (heights.length - 1);
}

/** @returns a function that ends it */
export function watchNotifications(outlet: HTMLElement): () => void {
  const update = () => {
    // A pile that opens under the mouse is somebody reading it. It must not move the page.
    if (!outlet.querySelector('[data-sonner-toaster]:hover')) covered = measure(outlet);
  };
  const observer = new MutationObserver(update);
  observer.observe(outlet, {childList: true, subtree: true, attributes: true});
  window.addEventListener('resize', update);
  return () => {
    observer.disconnect();
    window.removeEventListener('resize', update);
    covered = 0;
  };
}
