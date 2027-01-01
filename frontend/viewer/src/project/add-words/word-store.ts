import type {ISemanticDomain, MorphTypeKind} from '$lib/dotnet-types';

export interface StoredFile {
  /** A recording arrives in pieces, so that a killed app keeps what was said so far */
  pieces: Blob[];
  type: string;
  name: string;
  /** Set once the file itself is saved */
  mediaUri?: string;
}

/** A word that isn't completely saved yet, kept as a whole: trying again saves whatever is missing. Or a saved photo that still lacks its word. */
export interface StoredWord {
  id: string;
  senseId: string;
  pictureId: string;
  project: string;
  /** Names the lock of the window that works on it */
  session: string;
  /** Who added it, so that nobody else sees or saves it. Without one it may be anybody's. */
  user?: string;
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
  /** When it isn't the project's first one, as for a word list in another language */
  glossLanguage?: string;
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

/** Such a word stays on the device only to go on with it */
export function isSaved({word, marked, gloss, recording, photo, saved}: StoredWord): boolean {
  return !!saved && (marked ?? word) === saved.word && gloss === saved.gloss && [[recording, saved.recording] as const, [photo, saved.photo] as const]
    .every(([file, mediaUri]) => !file || !!mediaUri && file.mediaUri === mediaUri);
}

/** For a line of a word list, which is asked again until it has a word */
export function isOnlyPhoto({word, recording, photo, glossLanguage}: StoredWord): boolean {
  return !!photo && !!glossLanguage && !word && !recording;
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

// eslint-disable-next-line svelte/prefer-svelte-reactivity -- never shown
const contents = new WeakMap<Blob, Promise<ArrayBuffer>>();

/** A recording is stored again with each new piece */
function contentOf(piece: Blob): Promise<ArrayBuffer> {
  let content = contents.get(piece);
  if (!content) contents.set(piece, content = piece.arrayBuffer());
  return content;
}

/** Safari refuses files in a private window, and then the whole word with them, but not what is in them. */
async function withoutBlobs({recording, photo, ...word}: StoredWord) {
  const [sound, picture] = await Promise.all([recording, photo]
    .map(async file => file && {...file, pieces: await Promise.all(file.pieces.map(contentOf))}));
  return {...word, recording: sound, photo: picture};
}

function withBlobs({recording, photo, ...word}: Awaited<ReturnType<typeof withoutBlobs>>): StoredWord {
  const [sound, picture] = [recording, photo].map(file => file && {...file, pieces: file.pieces.map(piece => new Blob([piece]))});
  return {...word, recording: sound, photo: picture};
}

/** On this device, and unlike the session storage it survives closing the app. */
export class IndexedDbWordStore implements WordStore {
  #database: Promise<IDBDatabase> | undefined;
  /** Reading a file takes a moment, and an older state of a word must not come after a newer one or its removal */
  #written: Promise<unknown> = Promise.resolve();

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
    const words = await this.#run('readonly', table => table.getAll() as IDBRequest<Parameters<typeof withBlobs>[0][]>);
    return words.filter(word => word.project === project).sort((a, b) => a.addedAt - b.addedAt).map(withBlobs);
  }

  put(word: StoredWord): Promise<void> {
    const content = withoutBlobs(word);
    return this.#write(async () => {
      const stored = await content;
      await this.#run('readwrite', table => table.put(stored));
    });
  }

  delete(id: string): Promise<void> {
    return this.#write(() => this.#run('readwrite', table => table.delete(id)));
  }

  #write(action: () => Promise<void>): Promise<void> {
    const result = this.#written.then(action);
    this.#written = result.catch(() => undefined);
    return result;
  }
}
