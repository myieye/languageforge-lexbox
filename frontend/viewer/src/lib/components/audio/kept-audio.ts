import {randomId} from '$lib/utils';

/**
 * Audio that isn't saved yet, on this device only. A recording can't be made again like a typed text, so it has to
 * survive when the app or its backend stops.
 */
export interface KeptAudio {
  /** Also names the lock of the window that works on it */
  id: string;
  project: string;
  /** Who recorded it, so that nobody else hears it. Without one it may be anybody's. */
  user?: string;
  /** The field it is for */
  place: string;
  /** The same for a person */
  label: string;
  keptAt: number;
  file: File;
}

type Stored = Omit<KeptAudio, 'file'> & {name: string; type: string; content: ArrayBuffer};

const DATABASE = 'fw-lite-unsaved-audio';
const TABLE = 'audio';
/** A bigger one can't be saved anyway */
const MAX_SIZE = 20 * 1024 * 1024;
/** Its field may be gone, and each start tells about it until then */
const MAX_AGE = 30 * 24 * 60 * 60 * 1000;

function warn(error: unknown): void {
  console.warn('Unsaved audio cannot be kept on this device', error);
}

function asPromise<T>(request: IDBRequest<T>): Promise<T> {
  return new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error ?? new Error('IndexedDB failed'));
  });
}

/** Opened each time, as iOS drops the connection while the app is in the background */
async function run<T>(mode: IDBTransactionMode, action: (table: IDBObjectStore) => IDBRequest<T>): Promise<T> {
  const request = indexedDB.open(DATABASE, 1);
  request.onupgradeneeded = () => request.result.createObjectStore(TABLE, {keyPath: 'id'});
  const database = await asPromise(request);
  try {
    return await asPromise(action(database.transaction(TABLE, mode).objectStore(TABLE)));
  } finally {
    database.close();
  }
}

/** Keeps it until `forget` is called, in place of what was kept under the same `id`. Full or blocked storage only means that it isn't kept. */
export function keepAudio(
  audio: Omit<KeptAudio, 'id' | 'keptAt'>,
  id = randomId(),
): {
  stored: Promise<unknown>;
  forget: () => void;
  release: () => void;
} {
  let release = () => {};
  const isReleased = new Promise<void>((resolve) => (release = resolve));
  void navigator.locks?.request(id, () => isReleased);
  const {file, ...rest} = audio;
  const stored =
    file.size > MAX_SIZE
      ? Promise.resolve()
      : file
          .arrayBuffer()
          // Not the file itself: Safari refuses that in a private window
          .then((content) =>
            run('readwrite', (table) =>
              table.put({...rest, id, keptAt: Date.now(), name: file.name, type: file.type, content} satisfies Stored),
            ),
          )
          .catch(warn);
  return {
    stored,
    forget: () => void stored.then(() => forgetAudio(id)).then(release),
    release,
  };
}

export async function forgetAudio(id: string): Promise<void> {
  await run('readwrite', (table) => table.delete(id)).catch(warn);
}

async function audioOf(project: string): Promise<Stored[]> {
  const all = await run('readonly', (table) => table.getAll() as IDBRequest<Stored[]>);
  return all.filter((audio) => audio.project === project);
}

/** Whoever it is from, for when the project is deleted. */
export async function hasKeptAudio(project: string): Promise<boolean> {
  try {
    return (await audioOf(project)).length > 0;
  } catch (error) {
    warn(error);
    return false;
  }
}

export async function forgetKeptAudio(project: string): Promise<void> {
  try {
    await Promise.all((await audioOf(project)).map(({id}) => forgetAudio(id)));
  } catch (error) {
    warn(error);
  }
}

/** What this user left when a window closed or stopped, and not what another one works on. */
export async function leftAudio(project: string, user: string | undefined): Promise<KeptAudio[]> {
  try {
    const all = (await audioOf(project)).filter((audio) => !audio.user || audio.user === user);
    const held = new Set((await navigator.locks?.query())?.held?.map(({name}) => name));
    const left = all.filter(({id}) => !held.has(id));
    for (const {id, keptAt} of left) if (Date.now() - keptAt > MAX_AGE) void forgetAudio(id);
    return left
      .filter(({keptAt}) => Date.now() - keptAt <= MAX_AGE)
      .sort((a, b) => a.keptAt - b.keptAt)
      .map(({name, type, content, ...rest}) => ({...rest, file: new File([content], name, {type})}));
  } catch (error) {
    warn(error);
    return [];
  }
}
