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
