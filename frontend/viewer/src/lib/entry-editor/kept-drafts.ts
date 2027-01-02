import {randomId} from '$lib/utils';
import {isDraftOf, tryStorage} from '$lib/utils/try-storage';

/**
 * A copy of the drafts for when the app is closed or killed, which ends the session storage. A window reads only its session
 * storage; when a project is opened, it takes over what windows left that don't exist any more.
 * Not only in the local storage: Chromium writes that up to a minute late, also when the app is hidden.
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

type Entries = [id: string, draft: unknown, keptAt: number][];

const DATABASE = 'fw-lite-drafts';
/** Raise it when a dialog can't read its older drafts any more. Those are dropped then. */
const VERSION = 1;
const TABLE = 'drafts';
const SESSION = 'drafts-session';
/** What they are about may be gone, and nobody would ever see them */
const MAX_AGE_MS = 30 * 24 * 60 * 60 * 1000;
/** Opening a project waits for it, and a broken browser database may never answer */
const MAX_WAIT_MS = 2000;
/** Less than that */
const ENDING_MS = 1500;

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

let knownSession: string | undefined;

async function beginSession(): Promise<string> {
  const last = tryStorage((storage) => storage.getItem(SESSION));
  if (last && await hold(last)) return knownSession = last;
  const id = randomId();
  await hold(id);
  tryStorage((storage) => storage.setItem(SESSION, id));
  return knownSession = id;
}

/** Until this window ends. Whether nobody else has it: the page from before a reload gives it up in a moment. */
async function hold(id: string): Promise<boolean> {
  if (!navigator.locks) return true;
  return new Promise((resolve) => {
    navigator.locks.request(lockName(id), {signal: AbortSignal.timeout(ENDING_MS)}, () => {
      resolve(true);
      return new Promise<void>(() => {});
    }).catch(() => resolve(false));
  });
}

function lockName(id: string): string {
  return `drafts:${id}`;
}

function isOld(keptAt: number): boolean {
  return Date.now() - keptAt > MAX_AGE_MS;
}

const COPY = 'drafts-closing:';

/**
 * In the local storage until the database has them. WebKit cuts off a transaction when its window closes, but not this.
 * Returns what removes them again.
 */
function copyNow(changes: Record<string, string>): () => void {
  if (!knownSession) return () => {};
  const copies = Object.entries(changes).map(([key, drafts]) => {
    const row: KeptDrafts = {id: `${knownSession}:${key}`, session: knownSession!, key, keptAt: Date.now(), drafts};
    return [COPY + row.id, JSON.stringify(row)] as const;
  });
  setCopies(copies);
  return () => tryLocal((storage) => copies.forEach(([name, copy]) => {
    if (storage.getItem(name) === copy) storage.removeItem(name); // or there is a newer one
  }));
}

function setCopies(copies: (readonly [name: string, copy: string])[]): void {
  for (const [name, copy] of copies) {
    tryLocal((storage) => {
      storage.removeItem(name); // an older one would be wrong, when the new one doesn't fit
      storage.setItem(name, copy);
    });
  }
}

function copiesLeft(isWanted: (row: KeptDrafts) => boolean): [name: string, copy: string, row: KeptDrafts][] {
  return tryLocal((storage) => Object.keys(storage).filter((name) => name.startsWith(COPY)).map((name) => {
    const copy = storage.getItem(name)!;
    return [name, copy, JSON.parse(copy) as KeptDrafts] as [string, string, KeptDrafts];
  }).filter(([, , row]) => isWanted(row))) ?? [];
}

function tryLocal<R>(action: (storage: Storage) => R): R | undefined {
  try {
    return action(localStorage);
  } catch (error) {
    warn(error);
  }
}

/** Until the last transaction began. The database does them in that order. */
let begun: Promise<unknown> = Promise.resolve();

/** `changes` are the lists that the session storage has under these keys now. */
export function keepDrafts(changes: Record<string, string>): void {
  if (!isSupported()) return;
  const removeCopies = copyNow(changes);
  // Doesn't wait for the one before to end, as the page can be closing
  const beginning = begun.then(() => write(changes));
  begun = beginning.catch(() => {});
  beginning.then(({ended}) => ended).then(removeCopies).catch(warn);
}

async function write(changes: Record<string, string>): Promise<{ended: Promise<void>}> {
  const own = await ownSession();
  const transaction = await begin('readwrite');
  const ended = endOf(transaction);
  const table = transaction.objectStore(TABLE);
  for (const [key, drafts] of Object.entries(changes)) {
    const id = `${own}:${key}`;
    if (drafts === '[]') table.delete(id);
    else table.put({id, session: own, key, keptAt: Date.now(), drafts} satisfies KeptDrafts);
  }
  transaction.commit();
  return {ended};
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
  copiesLeft(() => true).forEach(([, , row]) => ended.add(row.session));
  // Asked afterwards: a window has its lock before it stores anything
  const locks = await navigator.locks?.query();
  for (const name of [own, ...ended]) {
    if (name === own || locks?.held?.some((lock) => lock.name === lockName(name))) ended.delete(name);
  }
  if (!ended.size) return;

  let copies: ReturnType<typeof copiesLeft> = [];
  await withRows('readwrite', (stored, table) => {
    if (tooLate.aborted) return;
    // In the transaction, so that only one window takes them
    copies = copiesLeft((row) => ended.has(row.session));
    tryLocal((storage) => copies.forEach(([name]) => storage.removeItem(name)));
    const rows = withCopies(stored, copies.map(([, , row]) => row), table);
    const found = new Map<string, KeptDrafts[]>();
    for (const row of rows.filter((row) => ended.has(row.session)).sort((a, b) => a.keptAt - b.keptAt)) {
      if (isOld(row.keptAt) || isWanted(row.key)) table.delete(row.id);
      if (isWanted(row.key)) found.set(row.key, [...found.get(row.key) ?? [], row]);
    }
    for (const [key, left] of found) {
      // Each by its own age, as typing another one stores them all again
      const brought = left.flatMap((row) => JSON.parse(row.drafts) as Entries).filter(([, , keptAt]) => !isOld(keptAt))
        .sort(([, , a], [, , b]) => a - b);
      if (!brought.length) continue;
      const here = JSON.parse(sessionStorage.getItem(key) ?? '[]') as Entries;
      const drafts = JSON.stringify(latestOfEach([...brought, ...here]));
      sessionStorage.setItem(key, drafts); // if it fails, the others stay stored as they are
      table.put({id: `${own}:${key}`, session: own, key, keptAt: left.at(-1)!.keptAt, drafts} satisfies KeptDrafts);
    }
  }).catch((error) => {
    setCopies(copies.map(([name, copy]) => [name, copy]));
    throw error;
  });
}

/** A copy that is left is what its window wrote last, unless the database has something newer */
function withCopies(rows: KeptDrafts[], copies: KeptDrafts[], table: IDBObjectStore): KeptDrafts[] {
  const latest = new Map(rows.map((row) => [row.id, row]));
  for (const copy of copies) {
    if ((latest.get(copy.id)?.keptAt ?? 0) > copy.keptAt) continue;
    if (copy.drafts === '[]') {
      latest.delete(copy.id);
      table.delete(copy.id);
    } else {
      latest.set(copy.id, copy);
      table.put(copy);
    }
  }
  return [...latest.values()];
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
    await begun;
    const isText = ({key, drafts}: KeptDrafts) => isDraftOf(key, project) && !key.startsWith('draft-sent-picture:') && drafts !== '[]';
    await withRows('readonly', (rows) => (found = rows.some(isText)));
    found ||= copiesLeft(isText).length > 0;
  } catch (error) {
    warn(error);
  }
  return found;
}

export async function forgetKeptDrafts(project: string): Promise<void> {
  if (!isSupported()) return;
  try {
    await begun;
    const copies = copiesLeft(({key}) => isDraftOf(key, project));
    tryLocal((storage) => copies.forEach(([name]) => storage.removeItem(name)));
    await withRows('readwrite', (rows, table) => rows.filter(({key}) => isDraftOf(key, project)).forEach(({id}) => table.delete(id)));
  } catch (error) {
    warn(error);
  }
}
