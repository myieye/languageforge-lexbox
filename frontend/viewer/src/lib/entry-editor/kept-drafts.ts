import {randomId} from '$lib/utils';
import {isDraftOf, tryStorage} from '$lib/utils/try-storage';

/**
 * A copy of the drafts for when the app is closed or killed, which ends the session storage. A window reads only its session
 * storage; when a project is opened, it takes over what windows left that don't exist any more.
 * Not in the local storage: Chromium writes that up to a minute late, also when the app is hidden.
 */
interface KeptDrafts {
  /** The session and the key */
  id: string;
  /** Names the lock of the window they belong to */
  session: string;
  /** As in the session storage, so it has the project and the user */
  key: string;
  keptAt: number;
  drafts: string;
}

type Entries = [string, unknown][];

const DATABASE = 'fw-lite-drafts';
/** Raise it when a dialog can't read its older drafts any more. Those are dropped then. */
const VERSION = 1;
const TABLE = 'drafts';
const SESSION = 'drafts-session';
/** What they are about may be gone, and nobody would ever see them */
const MAX_AGE_MS = 30 * 24 * 60 * 60 * 1000;
/** Opening a project waits for it, and a broken browser database may never answer */
const MAX_WAIT_MS = 2000;

function warn(error: unknown): void {
  console.warn('Drafts cannot be kept on this device', error);
}

function isSupported(): boolean {
  return 'indexedDB' in globalThis;
}

let database: Promise<IDBDatabase> | undefined;

function open(): Promise<IDBDatabase> {
  return database ??= new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open(DATABASE, VERSION);
    request.onupgradeneeded = () => {
      if (request.result.objectStoreNames.contains(TABLE)) request.result.deleteObjectStore(TABLE);
      request.result.createObjectStore(TABLE, {keyPath: 'id'});
    };
    request.onsuccess = () => {
      request.result.onversionchange = () => request.result.close(); // a newer version in another window
      resolve(request.result);
    };
    request.onerror = () => reject(request.error ?? new Error('IndexedDB failed'));
  }).catch((error) => {
    database = undefined;
    throw error;
  });
}

/** Strict, as it also has to survive a power cut. */
async function begin(mode: IDBTransactionMode): Promise<IDBTransaction> {
  try {
    return (await open()).transaction(TABLE, mode, {durability: 'strict'});
  } catch {
    database = undefined; // iOS drops the connection while the app is in the background
    return (await open()).transaction(TABLE, mode, {durability: 'strict'});
  }
}

/** `onRows` gets what is stored, and can change it before anybody else does. */
async function withRows(mode: IDBTransactionMode, onRows: (rows: KeptDrafts[], table: IDBObjectStore) => void): Promise<void> {
  const transaction = await begin(mode);
  const ended = endOf(transaction);
  const table = transaction.objectStore(TABLE);
  const request = table.getAll() as IDBRequest<KeptDrafts[]>;
  request.onsuccess = () => onRows(request.result, table);
  await ended;
}

/** A full device shows only when the transaction ends */
function endOf(transaction: IDBTransaction): Promise<void> {
  return new Promise((resolve, reject) => {
    transaction.oncomplete = () => resolve();
    transaction.onabort = () => reject(transaction.error ?? new Error('IndexedDB failed'));
  });
}

let session: Promise<string> | undefined;

/** The same after a reload, and another one in a copy of this tab */
function ownSession(): Promise<string> {
  return session ??= beginSession();
}

async function beginSession(): Promise<string> {
  const last = tryStorage((storage) => storage.getItem(SESSION));
  if (last && await hold(last)) return last;
  const id = randomId();
  await hold(id);
  tryStorage((storage) => storage.setItem(SESSION, id));
  return id;
}

/** Until this window ends. Whether it was free. */
function hold(id: string): Promise<boolean> {
  if (!navigator.locks) return Promise.resolve(true);
  return new Promise((resolve, reject) => {
    navigator.locks.request(lockName(id), {ifAvailable: true}, (lock) => {
      resolve(!!lock);
      return lock ? new Promise<void>(() => {}) : undefined;
    }).catch(reject);
  });
}

function lockName(id: string): string {
  return `drafts:${id}`;
}

const waiting = new Map<string, string>();
let writing: Promise<void> | undefined;

/** `drafts` is the list that the session storage has under this key now. */
export function keepDrafts(key: string, drafts: string): void {
  if (!isSupported()) return;
  waiting.set(key, drafts);
  writing ??= writeAll();
}

/** One after the other, and of fast typing only the latest */
async function writeAll(): Promise<void> {
  while (waiting.size) {
    try {
      await write();
    } catch (error) {
      warn(error);
    }
  }
  writing = undefined;
}

async function write(): Promise<void> {
  let own: string;
  let transaction: IDBTransaction;
  try {
    own = await ownSession();
    transaction = await begin('readwrite');
  } catch (error) {
    waiting.clear();
    throw error;
  }
  const ended = endOf(transaction);
  const table = transaction.objectStore(TABLE);
  for (const [key, drafts] of waiting) {
    const id = `${own}:${key}`;
    if (drafts === '[]') table.delete(id);
    else table.put({id, session: own, key, keptAt: Date.now(), drafts} satisfies KeptDrafts);
  }
  waiting.clear();
  transaction.commit(); // the page can be closing
  await ended;
}

/** Before the first draft of a project is read. `project` is its type and code. What others typed waits until they are back. */
export async function bringBackDrafts(project: string, user: string | undefined): Promise<void> {
  if (!isSupported()) return;
  const tooLate = AbortSignal.timeout(MAX_WAIT_MS);
  await Promise.race([
    takeOver((key) => isDraftOf(key, project) && ['', user].includes(key.split(':').slice(3).join(':')), tooLate).catch(warn),
    new Promise((resolve) => tooLate.addEventListener('abort', resolve)),
  ]);
}

async function takeOver(isWanted: (key: string) => boolean, tooLate: AbortSignal): Promise<void> {
  const own = await ownSession();
  const ended = new Set<string>();
  await withRows('readonly', (rows) => rows.forEach((row) => ended.add(row.session)));
  // Asked afterwards: a window has its lock before it stores anything
  const locks = await navigator.locks?.query();
  for (const name of [own, ...ended]) {
    if (name === own || locks?.held?.some((lock) => lock.name === lockName(name))) ended.delete(name);
  }
  if (!ended.size) return;

  await withRows('readwrite', (rows, table) => {
    if (tooLate.aborted) return;
    const found = new Map<string, KeptDrafts[]>();
    for (const row of rows.filter((row) => ended.has(row.session)).sort((a, b) => a.keptAt - b.keptAt)) {
      const isOld = Date.now() - row.keptAt > MAX_AGE_MS;
      if (isOld || isWanted(row.key)) table.delete(row.id);
      if (!isOld && isWanted(row.key)) found.set(row.key, [...found.get(row.key) ?? [], row]);
    }
    for (const [key, left] of found) {
      const here = sessionStorage.getItem(key) ?? '[]';
      const drafts = JSON.stringify(latestOfEach([...left.map((row) => row.drafts), here].flatMap((list) => JSON.parse(list) as Entries)));
      sessionStorage.setItem(key, drafts); // if it fails, the others stay stored as they are
      table.put({id: `${own}:${key}`, session: own, key, keptAt: left.at(-1)!.keptAt, drafts} satisfies KeptDrafts);
    }
  });
}

/** Oldest first */
function latestOfEach(entries: Entries): Entries {
  return entries.filter(([id], i) => entries.findLastIndex(([other]) => other === id) === i);
}

/** Of every window and user */
export async function hasKeptDrafts(project: string): Promise<boolean> {
  if (!isSupported()) return false;
  let found = false;
  try {
    await writing;
    await withRows('readonly', (rows) => (found = rows.some(({key}) => isDraftOf(key, project) && !key.startsWith('draft-sent-picture:'))));
  } catch (error) {
    warn(error);
  }
  return found;
}

export async function forgetKeptDrafts(project: string): Promise<void> {
  if (!isSupported()) return;
  try {
    await writing;
    await withRows('readwrite', (rows, table) => rows.filter(({key}) => isDraftOf(key, project)).forEach(({id}) => table.delete(id)));
  } catch (error) {
    warn(error);
  }
}
