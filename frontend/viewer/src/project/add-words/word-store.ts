import type {ISemanticDomain, MorphTypeKind} from '$lib/dotnet-types';

export interface StoredFile {
  /** A recording arrives in pieces, so that a killed app keeps what was said so far */
  pieces: Blob[];
  type: string;
  name: string;
  /** Set once the file itself is saved */
  mediaUri?: string;
}

/** A word that isn't completely saved yet, kept as a whole: trying again saves whatever is missing. */
export interface StoredWord {
  id: string;
  senseId: string;
  pictureId: string;
  project: string;
  /** Names the lock of the window that works on it */
  session: string;
  addedAt: number;
  /** Nobody knows yet whether the dictionary has this text already. It is only saved once that is known, or when it gets a sound or photo. */
  unchecked?: boolean;
  /** With the bin. The project may have it still, and the next start finishes that. */
  removed?: boolean;
  word?: string;
  morphType?: MorphTypeKind;
  /** The word with the markers of its morph type, for when the entry can't get that type any more */
  marked?: string;
  gloss?: string;
  topic?: ISemanticDomain;
  recording?: StoredFile;
  photo?: StoredFile;
  /** The texts and recording that may be in the project from here, also when no answer came */
  sent?: string[];
  /** What the project has got. If the word is gone later, somebody deleted it. */
  saved?: SavedParts;
}

export interface SavedParts {
  word?: string;
  gloss?: string;
  recording?: string;
  photo?: string;
}

export interface WordStore {
  all(project: string): Promise<StoredWord[]>;
  put(word: StoredWord): Promise<void>;
  delete(id: string): Promise<void>;
}

const DATABASE = 'fw-lite-add-words';
const TABLE = 'words';

function asPromise<T>(request: IDBRequest<T>): Promise<T> {
  return new Promise((resolve, reject) => {
    request.onsuccess = () => resolve(request.result);
    request.onerror = () => reject(request.error ?? new Error('IndexedDB failed'));
  });
}

/** On this device, and unlike the session storage it survives closing the app. */
export class IndexedDbWordStore implements WordStore {
  #database: Promise<IDBDatabase> | undefined;

  #open(): Promise<IDBDatabase> {
    if (!this.#database) {
      const request = indexedDB.open(DATABASE, 1);
      request.onupgradeneeded = () => request.result.createObjectStore(TABLE, {keyPath: 'id'});
      this.#database = asPromise(request);
      this.#database.catch(() => (this.#database = undefined));
    }
    return this.#database;
  }

  async #run<T>(mode: IDBTransactionMode, action: (table: IDBObjectStore) => IDBRequest<T>): Promise<T> {
    let transaction: IDBTransaction;
    try {
      transaction = (await this.#open()).transaction(TABLE, mode);
    } catch {
      this.#database = undefined; // iOS drops the connection while the app is in the background
      transaction = (await this.#open()).transaction(TABLE, mode);
    }
    // A full device shows only when the transaction ends
    const ended = new Promise<void>((resolve, reject) => {
      transaction.oncomplete = () => resolve();
      transaction.onabort = () => reject(transaction.error ?? new Error('IndexedDB failed'));
    });
    const [result] = await Promise.all([asPromise(action(transaction.objectStore(TABLE))), ended]);
    return result;
  }

  async all(project: string): Promise<StoredWord[]> {
    const words = await this.#run('readonly', table => table.getAll() as IDBRequest<StoredWord[]>);
    return words.filter(word => word.project === project).sort((a, b) => a.addedAt - b.addedAt);
  }

  async put(word: StoredWord): Promise<void> {
    await this.#run('readwrite', table => table.put(word));
  }

  async delete(id: string): Promise<void> {
    await this.#run('readwrite', table => table.delete(id));
  }
}
