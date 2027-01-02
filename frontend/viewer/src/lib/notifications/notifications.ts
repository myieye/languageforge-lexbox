import {SvelteSet} from 'svelte/reactivity';
import {toast} from 'svelte-sonner';
import {gt} from 'svelte-i18n-lingui';
import {copyText} from '$lib/services/clipboard';

interface NotificationAction {
  label: string;
  callback: () => {dismiss: boolean} | void;
}

export interface LoadingNotification {
  update(message: string, description?: string): void;
  dismiss(): void;
}

type NotificationType = 'plain' | 'success' | 'error' | 'info' | 'warning';
type ToasterFn = typeof toast['info'];

// Infinity & MAX_SAFE_INT don't work reliably (only) for promise toasts 🤷
const INFINITY = 60_000 * 60 * 24 * 5; // 5 days
const NAMED_DURATIONS = {
  min: 3_000,
  short: 5_000,
  long: 30_000,
  infinite: INFINITY,
} as const;

type NotificationDuration = number | keyof typeof NAMED_DURATIONS;

export function pickDuration(timeout: NotificationDuration): number {
  if (typeof timeout === 'string') return NAMED_DURATIONS[timeout];
  return Math.max(timeout, NAMED_DURATIONS.min); // Apply min duration for UX
}

type ToastOptions = {
  type?: NotificationType;
  timeout?: NotificationDuration;
  description?: string;
  /** Replaces an open notification that has the same one */
  id?: string;
}

/** Those that must all be readable at once, so they aren't piled up */
const spreadOut = new SvelteSet<string | number>();

type PromiseToastOptions<T> = Omit<ToastOptions, 'type'> &
  Pick<NonNullable<Parameters<typeof toast.promise<T>>[1]>, 'loading' | 'success' | 'error' | 'action'> & {
    errorAction?: NonNullable<Parameters<typeof toast.error>[1]>['action'];
    errorTimeout?: NotificationDuration;
  };

function getToaster(type: NotificationType): ToasterFn {
  return type === 'plain' ? toast : toast[type];
}
export class AppNotification {

  public static display(message: string, options?: ToastOptions | NotificationType): void {
    const optionsObj = typeof options === 'string' ? {type: options} : options ?? {};
    const { type = 'plain', timeout = 'infinite', ...rest } = optionsObj;
    const duration = pickDuration(timeout);
    const toaster = getToaster(type);
    toaster(message, {
      duration,
      ...rest,
    });
  }

  /**
   * @param id Replaces an open notification that has the same one.
   * @returns a function that closes the message
   */
  public static error(message: string, detail?: string, clipboardText?: string, id?: string): () => void {
    clipboardText ??= `${message}${detail ? `\n\n${detail}` : ''}`;
    const toastId = toast.error(message, {
      id,
      duration: INFINITY,
      description: detail,
      // the icon masks the whole button, label included, so it's only for this one
      classes: {actionButton: 'group-[.toast]:overflow-hidden group-[.toast]:i-mdi-content-copy group-[.toast]:[&.copied]:i-mdi-check'},
      action: {
        label: gt`Copy`,
        onClick: (event) => {
          event.preventDefault();
          //Capture the button synchronously: currentTarget is nulled once the handler returns.
          const actionButton = event.currentTarget as HTMLButtonElement | null;
          void copyText(clipboardText).then(
            () => actionButton?.classList.add('copied'),
            () => {/* best-effort copy; nothing more to fall back to */},
          );
        },
      },
    });
    return () => toast.dismiss(toastId);
  }

  /** A spinner toast the user can't close: the caller updates it in place and ends it with `dismiss` */
  public static loading(message: string, description?: string): LoadingNotification {
    const id = toast.loading(message, {description, duration: INFINITY, dismissable: false});
    return {
      update: (message, description) => toast.loading(message, {id, description, duration: INFINITY, dismissable: false}),
      dismiss: () => toast.dismiss(id),
    };
  }

  /** `action` is offered only once the promise succeeds, `errorAction` only once it fails */
  public static promise<T>(promise: Promise<T>, options: PromiseToastOptions<T>) {
    const { timeout = 'infinite', action, errorAction, errorTimeout, success, error, ...rest } = options;
    const id = toast.promise(promise, { duration: pickDuration(timeout), success, error, ...rest });
    // an action passed to toast.promise would show in every state
    promise.then(
      (result) => {
        if (action && success) toast.success(typeof success === 'function' ? success(result) : success, { id, action });
      },
      (reason) => {
        if (!error || !(errorAction || errorTimeout)) return;
        toast.error(typeof error === 'function' ? error(reason) : error, {
          id, action: errorAction, ...errorTimeout && {duration: pickDuration(errorTimeout)},
        });
      },
    );
    return id;
  }

  /** Returns a function that takes it away */
  public static displayAction(message: string, action: NotificationAction, options?: ToastOptions & {spread?: boolean} | NotificationType): () => void {
    const optionsObj = typeof options === 'string' ? {type: options} : options ?? {};
    const { type = 'plain', timeout = 'infinite', spread = false, ...rest } = optionsObj;
    const toaster = getToaster(type);
    const id = toaster(message, {
      duration: pickDuration(timeout),
      onDismiss: ({id}) => spreadOut.delete(id),
      action: {
        label: action.label,
        onClick: (event) => {
          const result = action.callback();
          if (result?.dismiss) {
            return;
          }
          event.preventDefault();
        },
      },
      ...rest,
    });
    if (spread) spreadOut.add(id);
    return () => {
      spreadOut.delete(id);
      toast.dismiss(id);
    };
  }

  /** How many are open that must all be readable at once */
  public static get spreadCount(): number {
    return spreadOut.size;
  }

  public static clear(): void {
    spreadOut.clear();
    toast.dismiss();
  }
}
