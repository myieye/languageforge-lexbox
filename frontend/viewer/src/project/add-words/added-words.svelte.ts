import {FFmpegApi} from '$lib/components/audio/ffmpeg';
import {createEntryOptions} from '$lib/create-entry-options';
import type {IEntry, IMiniLcmJsInvokable, ISemanticDomain, MorphTypeKind} from '$lib/dotnet-types';
import {UploadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/UploadFileResult';
import {logError} from '$lib/errors/global-errors';
import {onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
import {useSaveHandler, type SaveHandler} from '$lib/services/save-event-service.svelte';
import {defaultEntry, defaultSense, randomId} from '$lib/utils';
import {generatedMediaFilename} from '$lib/utils/media-filename';
import {useWritingSystemService} from '$project/data';
import {useProjectContext} from '$project/project-context.svelte';
import {IndexedDbWordStore, type StoredFile, type StoredWord, type WordStore} from './word-store';

export interface WordLanguages {
  word?: string;
  gloss?: string;
  recording?: string;
}

interface Options {
  api: () => IMiniLcmJsInvokable;
  project: () => string;
  languages: () => WordLanguages;
  store: WordStore;
  saveHandler: SaveHandler;
  toFlac?: (file: File) => Promise<File>;
}

/** A shorter recording is a slip of the finger */
const MIN_RECORDING_MS = 400;

/** A word added on this device in this visit. What isn't saved yet is also in the store. */
export class AddedWord {
  readonly id: string;
  readonly data: StoredWord;
  status = $state<'saving' | 'saved' | 'failed'>('saving');
  word = $state<string>();
  gloss = $state<string>();
  topic = $state.raw<ISemanticDomain>();
  soundUrl = $state<string>();
  photoUrl = $state<string>();
  /** Changes that arrive while it is saved are saved in another round */
  dirty = false;
  running: Promise<void> | undefined;

  constructor(data: StoredWord) {
    this.id = data.id;
    this.data = data;
    this.show();
  }

  show() {
    const {word, gloss, topic, recording, photo} = this.data;
    this.word = word;
    this.gloss = gloss;
    this.topic = topic;
    this.soundUrl ??= recording && URL.createObjectURL(asFile(recording));
    this.photoUrl ??= photo && URL.createObjectURL(asFile(photo));
  }

  release() {
    if (this.soundUrl) URL.revokeObjectURL(this.soundUrl);
    if (this.photoUrl) URL.revokeObjectURL(this.photoUrl);
  }
}

function asFile({pieces, name, type}: StoredFile): File {
  return new File(pieces, name, {type});
}

async function convertToFlac(file: File): Promise<File> {
  const {signal} = new AbortController();
  const ffmpeg = await FFmpegApi.create();
  return ffmpeg.readFile(await ffmpeg.convertToFlac(await ffmpeg.toFFmpegFile(file, signal), signal), signal);
}

const symbol = Symbol.for('fw-lite-added-words');

export function useAddedWords(): AddedWords {
  const project = useProjectContext();
  const writingSystems = useWritingSystemService();
  const saveHandler = useSaveHandler();
  return project.getOrAdd(symbol, () => new AddedWords({
    api: () => project.api,
    // The type too: a FieldWorks project and its copy share their code and ids.
    project: () => `${project.projectType}:${project.projectCode}`,
    languages: () => ({
      word: writingSystems.vernacularNoAudio[0]?.wsId,
      gloss: writingSystems.analysisNoAudio[0]?.wsId,
      recording: writingSystems.recordingWs?.wsId,
    }),
    store: new IndexedDbWordStore(),
    saveHandler,
  }));
}

/**
 * The words added in this visit, newest first. A sound, photo or text goes to the current word while that has none,
 * and otherwise starts a new word. It belongs to the project, so that saving goes on after the page is left.
 */
export class AddedWords {
  readonly #options: Options;
  readonly #session = randomId();
  words = $state.raw<AddedWord[]>([]);
  current = $state.raw<AddedWord>();
  /** Taken off the list, but still in the project until something else is done */
  removed = $state.raw<AddedWord>();
  topic = $state.raw<ISemanticDomain>();
  #started = false;
  #converting: Promise<unknown> = Promise.resolve();

  constructor(options: Options) {
    this.#options = options;
    onConnectionRestored(() => this.retryAll());
  }

  /** Call when the project is open: saves what was left when the app closed. */
  async start(): Promise<void> {
    if (this.#started) return;
    this.#started = true;
    // Held until this window closes, so that another window leaves its words alone
    if (navigator.locks) void navigator.locks.request(lockName(this.#session), () => new Promise(() => {}));
    try {
      // eslint-disable-next-line svelte/prefer-svelte-reactivity -- only a lookup
      const held = new Set((await navigator.locks?.query())?.held?.map(lock => lock.name));
      for (const data of await this.#options.store.all(this.#options.project())) {
        if (held.has(lockName(data.session)) || this.words.some(word => word.id === data.id)) continue;
        const word = new AddedWord({...data, session: this.#session});
        this.words = [word, ...this.words];
        this.#save(word);
      }
    } catch (error) {
      logError(error);
    }
  }

  #target(isFree: (word: StoredWord) => boolean): AddedWord {
    this.commitRemoval();
    if (this.current && isFree(this.current.data)) return this.current;
    const word = this.#new();
    this.current = word;
    this.words = [word, ...this.words];
    return word;
  }

  #new(): AddedWord {
    return new AddedWord({
      id: randomId(),
      senseId: randomId(),
      pictureId: randomId(),
      project: this.#options.project(),
      session: this.#session,
      addedAt: Date.now(),
      topic: this.topic,
    });
  }

  addText(word: string, morphType?: MorphTypeKind): AddedWord {
    const target = this.#target(data => !data.word);
    this.setWord(target, word, morphType);
    return target;
  }

  setWord(target: AddedWord, word: string, morphType?: MorphTypeKind): void {
    Object.assign(target.data, {word, morphType});
    this.#save(target);
  }

  setGloss(target: AddedWord, gloss: string): void {
    target.data.gloss = gloss;
    this.#save(target);
  }

  addPhoto(file: File): AddedWord {
    const target = this.#target(data => !data.photo);
    target.data.photo = {pieces: [file], type: file.type, name: file.name};
    this.#save(target);
    return target;
  }

  /** Takes the recording piece by piece. It becomes a word when it ends, or at the next start if the app is killed. */
  beginRecording(type: string): {add: (piece: Blob) => void; end: (milliseconds: number) => AddedWord | undefined} {
    this.commitRemoval();
    const known = this.current && !this.current.data.recording ? this.current : undefined;
    const word = known ?? this.#new();
    const extension = /audio\/(\w+)/.exec(type)?.[1] ?? 'webm';
    const name = generatedMediaFilename({field: 'lexemeForm', ws: this.#options.languages().recording}, extension);
    const recording: StoredFile = {pieces: [], type, name};
    return {
      add: (piece) => {
        if (!piece.size) return;
        recording.pieces.push(piece);
        void this.#store({...word.data, recording});
      },
      end: (milliseconds) => {
        if (milliseconds < MIN_RECORDING_MS || !recording.pieces.length) {
          if (known) this.#save(known);
          else void this.#forget(word);
          return undefined;
        }
        word.data.recording = recording;
        if (!known) this.words = [word, ...this.words];
        this.current = word;
        this.#save(word);
        return word;
      },
    };
  }

  retry(word: AddedWord): void {
    this.#save(word);
  }

  retryAll(): void {
    for (const word of this.words) if (word.status === 'failed') this.#save(word);
  }

  /** Only hides it: the word is deleted once the way back is gone, so a closed app keeps it. */
  remove(word: AddedWord): void {
    this.commitRemoval();
    this.removed = word;
    this.words = this.words.filter(other => other !== word);
    if (this.current === word) this.current = undefined;
  }

  putBack(): void {
    if (!this.removed) return;
    this.current = this.removed;
    this.words = [this.removed, ...this.words];
    this.removed = undefined;
  }

  commitRemoval(): void {
    const word = this.removed;
    if (!word) return;
    this.removed = undefined;
    void this.#delete(word);
  }

  async #delete(word: AddedWord): Promise<void> {
    await word.running;
    try {
      // Also when saving failed: the answer may have been lost, not the word
      if (await this.#options.api().getEntry(word.id)) {
        await this.#options.saveHandler.handleSave(() => this.#options.api().deleteEntry(word.id));
      }
      await this.#forget(word);
      word.release();
    } catch (error) {
      logError(error);
      word.status = 'failed';
      this.words = [word, ...this.words];
    }
  }

  async #store(data: StoredWord): Promise<void> {
    try {
      await this.#options.store.put(data);
    } catch (error) {
      logError(error); // full or blocked: the word is still saved to the project
    }
  }

  async #forget(word: AddedWord): Promise<void> {
    try {
      await this.#options.store.delete(word.id);
    } catch (error) {
      logError(error);
    }
  }

  #save(word: AddedWord): void {
    word.show();
    word.dirty = true;
    word.status = 'saving';
    word.running ??= this.#run(word).finally(() => (word.running = undefined));
  }

  async #run(word: AddedWord): Promise<void> {
    while (word.dirty) {
      word.dirty = false;
      await this.#store({...word.data});
      try {
        const exists = await this.#options.saveHandler.handleSave(() => this.#saveWhatIsMissing(word.data));
        if (!word.dirty) {
          await this.#forget(word);
          word.status = 'saved';
          if (!exists) this.#dropDeleted(word);
        }
      } catch (error) {
        logError(error); // the word shows it, and has the way to try again
        if (!word.dirty) word.status = 'failed';
      }
    }
  }

  #dropDeleted(word: AddedWord): void {
    this.words = this.words.filter(other => other !== word);
    if (this.current === word) this.current = undefined;
  }

  /** False if somebody deleted the word meanwhile. The ids stay the same, so a second try never makes a second word. */
  async #saveWhatIsMissing(data: StoredWord): Promise<boolean> {
    const api = this.#options.api();
    if (data.recording && !data.recording.mediaUri) data.recording.mediaUri = await this.#upload(data.recording, true);
    if (data.photo && !data.photo.mediaUri) data.photo.mediaUri = await this.#upload(data.photo, false);
    await this.#store({...data});

    const existing = await unlessConnectionLost(() => api.getEntry(data.id));
    if (!existing) {
      if (data.created) return false;
      await unlessConnectionLost(() => api.createEntry(this.#filled(data, defaultEntry()), createEntryOptions.withMainPublication));
      data.created = true;
      return true;
    }
    data.created = true;
    const sense = existing.senses.find(({id}) => id === data.senseId);
    if (sense && data.photo && !sense.pictures.some(({id}) => id === data.pictureId)) {
      await unlessConnectionLost(() => api.createPicture(data.id, data.senseId, pictureOf(data)));
    }
    const before = (await unlessConnectionLost(() => api.getEntry(data.id))) ?? existing;
    const after = this.#filled(data, structuredClone(before));
    if (JSON.stringify(before) !== JSON.stringify(after)) await unlessConnectionLost(() => api.updateEntry(before, after));
    return true;
  }

  #filled(data: StoredWord, entry: IEntry): IEntry {
    const languages = this.#options.languages();
    entry.id = data.id;
    if (data.word && languages.word) {
      entry.lexemeForm[languages.word] = data.word;
      if (data.morphType) entry.morphType = data.morphType;
    }
    if (data.recording?.mediaUri && languages.recording) entry.lexemeForm[languages.recording] = data.recording.mediaUri;
    if (!data.gloss && !data.topic && !data.photo) return entry;
    let sense = entry.senses.find(({id}) => id === data.senseId);
    if (!sense) {
      sense = {...defaultSense(entry.id), id: data.senseId, semanticDomains: data.topic ? [data.topic] : []};
      if (data.photo) sense.pictures = [pictureOf(data)];
      entry.senses.push(sense);
    }
    if (data.gloss && languages.gloss) sense.gloss[languages.gloss] = data.gloss;
    return entry;
  }

  async #upload(stored: StoredFile, isRecording: boolean): Promise<string> {
    const file = isRecording ? await this.#toFlac(asFile(stored)) : asFile(stored);
    const metadata = {filename: file.name, mimeType: file.type, extraFields: {}};
    const response = await unlessConnectionLost(() => this.#options.api().saveFile(file, metadata));
    if (!response.mediaUri) throw new Error(response.errorMessage ?? `Saving the file failed: ${UploadFileResult[response.result] ?? response.result}`);
    return response.mediaUri;
  }

  /** One at a time, as they share the converter */
  #toFlac(file: File): Promise<File> {
    const conversion = this.#converting.then(() => (this.#options.toFlac ?? convertToFlac)(file));
    this.#converting = conversion.catch(() => undefined);
    return conversion;
  }
}

function pictureOf({pictureId, photo}: StoredWord) {
  return {id: pictureId, mediaUri: photo!.mediaUri!, caption: {}};
}

function lockName(session: string): string {
  return `add-words:${session}`;
}
