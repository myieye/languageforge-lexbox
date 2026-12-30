import {FFmpegApi} from '$lib/components/audio/ffmpeg';
import {createEntryOptions} from '$lib/create-entry-options';
import type {IEntry, IMiniLcmJsInvokable, ISemanticDomain, MorphTypeKind} from '$lib/dotnet-types';
import {UploadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/UploadFileResult';
import {logError} from '$lib/errors/global-errors';
import {onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
import {useSaveHandler, type SaveHandler} from '$lib/services/save-event-service.svelte';
import {defaultEntry, defaultSense, randomId} from '$lib/utils';
import {delay} from '$lib/utils/time';
import {generatedMediaFilename} from '$lib/utils/media-filename';
import {useWritingSystemService} from '$project/data';
import {useEventListener} from 'runed';
import {morphTypeChangeProblem} from '$project/data/morph-type-change';
import {useProjectContext} from '$project/project-context.svelte';
import {IndexedDbWordStore, type SavedParts, type StoredFile, type StoredWord, type WordStore} from './word-store';

export interface WordLanguages {
  word?: string;
  gloss?: string;
  recording?: string;
}

/** A line of a word list: what the next word means, and in which language that is */
export interface ListPrompt {
  gloss: string;
  language: string;
}

interface Options {
  api: () => IMiniLcmJsInvokable;
  project: string;
  languages: () => WordLanguages;
  /** Before that they are empty */
  languagesReady: () => Promise<void>;
  store: WordStore;
  saveHandler: SaveHandler;
  toFlac?: (file: File) => Promise<File>;
}

/** A shorter recording is a slip of the finger */
const MIN_RECORDING_MS = 400;
const CLOSING_MS = 1000;
const ENDING_MS = 3 * CLOSING_MS;

/** A word added on this device in this visit. What isn't saved yet is also in the store. */
export class AddedWord {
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
    this.data = data;
    this.show();
  }

  get id(): string {
    return this.data.id;
  }

  show() {
    const {word, marked, gloss, topic, recording, photo} = this.data;
    this.word = marked ?? word;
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
  const original = await ffmpeg.toFFmpegFile(file, signal);
  try {
    const converted = await ffmpeg.convertToFlac(original, signal);
    try {
      return await ffmpeg.readFile(converted, signal);
    } finally {
      await ffmpeg.deleteFile(converted, signal);
    }
  } finally {
    await ffmpeg.deleteFile(original, signal);
  }
}

const symbol = Symbol.for('fw-lite-added-words');

export function useAddedWords(): AddedWords {
  const project = useProjectContext();
  const writingSystems = useWritingSystemService();
  const saveHandler = useSaveHandler();
  return project.getOrAdd(symbol, () => new AddedWords({
    api: () => project.api,
    // The type too: a FieldWorks project and its copy share their code and ids.
    project: `${project.projectType}:${project.projectCode}`,
    languages: () => ({
      word: writingSystems.vernacularNoAudio[0]?.wsId,
      gloss: writingSystems.analysisNoAudio[0]?.wsId,
      recording: writingSystems.recordingWs?.wsId,
    }),
    languagesReady: async () => {
      while (!writingSystems.loaded) await delay(50);
      if (!writingSystems.vernacular.length) await writingSystems.refetch();
    },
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
  /** Names the lock that this window holds as long as it works on its words and drafts */
  readonly session = randomId();
  /** Their words are here, or come when they end */
  // eslint-disable-next-line svelte/prefer-svelte-reactivity -- never shown
  readonly #knownSessions = new Set([this.session]);
  words = $state.raw<AddedWord[]>([]);
  current = $state.raw<AddedWord>();
  /** Taken off the list, but still in the project until something else is done */
  removed = $state.raw<AddedWord>();
  topic = $state.raw<ISemanticDomain>();
  /** While working through a word list. New words get its meaning, and no topic. */
  prompt = $state.raw<ListPrompt>();
  readonly project: string;
  /** Until then, what was added last isn't safe from closing the app */
  stored: Promise<void> = Promise.resolve();
  #release!: () => void;
  readonly #closed = new Promise<void>(resolve => (this.#release = resolve));
  readonly #abort = new AbortController();
  #started: Promise<void> | undefined;
  #converting: Promise<unknown> = Promise.resolve();

  constructor(options: Options) {
    this.#options = options;
    this.project = options.project;
    onConnectionRestored(() => this.retryAll());
    // A window that was opened later may be closed now
    useEventListener(() => window, 'focus', () => this.#started && void this.#takeOverAll());
    $effect(() => () => void this.#close());
  }

  /** Call when the project is open: saves what was left when the app or the project was closed. */
  start(): Promise<void> {
    return this.#started ??= this.#start();
  }

  async #start(): Promise<void> {
    if (navigator.locks) void navigator.locks.request(lockName(this.session), () => this.#closed);
    await this.#takeOverAll();
  }

  async #takeOverAll(): Promise<void> {
    try {
      // eslint-disable-next-line svelte/prefer-svelte-reactivity -- only to have each once
      const sessions = new Set((await this.#stored()).map(({session}) => session).filter(session => !this.#knownSessions.has(session)));
      sessions.forEach(session => this.#knownSessions.add(session));
      await Promise.all([...sessions].map(session => this.#takeOver(session)));
    } catch (error) {
      logError(error);
    }
  }

  /** At once if nobody works on those words. Otherwise when the window or project that does is closed, without waiting here. */
  async #takeOver(session: string): Promise<void> {
    const adopt = async () => {
      for (const data of await this.#stored()) {
        if (data.session !== session || this.words.some(word => word.id === data.id)) continue;
        const word = new AddedWord({...data, session: this.session});
        this.words = [word, ...this.words];
        this.#save(word);
      }
      await this.stored; // or the next window that waits would find them under the old session
    };
    if (!navigator.locks) return adopt();
    const isFree = await navigator.locks.request(lockName(session), {ifAvailable: true}, async (lock) => {
      if (lock) await adopt();
      return !!lock;
    });
    if (!isFree) {
      void navigator.locks.request(lockName(session), {signal: this.#abort.signal}, adopt)
        .catch(error => this.#abort.signal.aborted || logError(error));
    }
  }

  /** Does nothing if that window goes on. One that was just reloaded or left ends in a moment. */
  async whenEnded(session: string, action: () => void): Promise<void> {
    if (!navigator.locks) return action();
    const signal = AbortSignal.timeout(ENDING_MS);
    await navigator.locks.request(lockName(session), {signal}, action).catch(error => signal.aborted || logError(error));
  }

  #stored(): Promise<StoredWord[]> {
    return this.#options.store.all(this.project);
  }

  /** The project closes: what is still being saved is finished or stays in the store, and then somebody else may take it. */
  async #close(): Promise<void> {
    this.#abort.abort();
    await delay(CLOSING_MS); // a recording that was interrupted arrives a moment later
    while (this.words.some(({status}) => status === 'saving')) await delay(100);
    for (const word of this.words) word.release();
    this.#release();
  }

  /** A word that failed earlier can be opened again under another prompt, but gets nothing from there. */
  answers(word: AddedWord, prompt = this.prompt): boolean {
    return !prompt || word.data.gloss === prompt.gloss && word.data.glossLanguage === prompt.language;
  }

  #open(isFree: (word: StoredWord) => boolean): AddedWord | undefined {
    return this.current && isFree(this.current.data) && this.answers(this.current) ? this.current : undefined;
  }

  get waitsForText(): boolean {
    return !!this.#open(data => !data.word);
  }

  /** The prompt may have changed since the text or photo was begun. Then the word isn't the one to add a sound to. */
  #target(isFree: (word: StoredWord) => boolean, prompt: ListPrompt | undefined): AddedWord {
    this.commitRemoval();
    const isCurrent = prompt === this.prompt;
    const open = isCurrent && this.#open(isFree);
    if (open) return open;
    const word = this.#new(prompt);
    if (isCurrent) this.current = word;
    this.words = [word, ...this.words];
    return word;
  }

  #new(prompt: ListPrompt | undefined): AddedWord {
    return new AddedWord({
      id: randomId(),
      senseId: randomId(),
      pictureId: randomId(),
      project: this.project,
      session: this.session,
      addedAt: Date.now(),
      // the store cannot clone a proxy
      ...(prompt ? {gloss: prompt.gloss, glossLanguage: prompt.language} : {topic: $state.snapshot(this.topic)}),
    });
  }

  addText(prompt: ListPrompt | undefined, word: string, morphType?: MorphTypeKind, marked?: string): AddedWord {
    const target = this.#target(data => !data.word, prompt);
    this.setWord(target, word, morphType, marked);
    return target;
  }

  setWord(target: AddedWord, word: string, morphType?: MorphTypeKind, marked?: string): void {
    Object.assign(target.data, {word, morphType, marked});
    this.#save(target);
  }

  /** Keeps a typed word on the device while nobody knows yet whether it is new. Call what it returns when that is known. */
  hold(prompt: ListPrompt | undefined, gloss: string, word: string, morphType?: MorphTypeKind, marked?: string): () => void {
    const held = this.#new(prompt);
    void this.#store({...held.data, gloss: gloss || undefined, word, morphType, marked});
    return () => void this.#forget(held);
  }

  setGloss(target: AddedWord, gloss: string): void {
    Object.assign(target.data, {gloss, glossLanguage: undefined});
    this.#save(target);
  }

  addPhoto(file: File, prompt?: ListPrompt): AddedWord {
    const target = this.#target(data => !data.photo, prompt);
    target.data.photo = {pieces: [file], type: file.type, name: file.name};
    this.#save(target);
    return target;
  }

  /** Takes the recording piece by piece. It becomes a word when it ends, or at the next start if the app is killed. */
  beginRecording(type: string): {add: (piece: Blob) => void; end: (milliseconds: number) => AddedWord | undefined} {
    this.commitRemoval();
    const known = this.#open(data => !data.recording);
    const word = known ?? this.#new(this.prompt);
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

  /** Goes on with a word of which only the texts are known, after the page was left or the app closed */
  async resume(data: StoredWord): Promise<AddedWord | undefined> {
    await this.#started;
    const known = this.words.find(({id}) => id === data.id);
    if (known || !(await unlessConnectionLost(() => this.#options.api().getEntry(data.id)))) return known;
    const word = new AddedWord({...data, session: this.session, saved: {word: data.marked ?? data.word}});
    this.words = [word, ...this.words];
    this.current = word;
    return word;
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

  #store(data: StoredWord): Promise<void> {
    // full or blocked: the word is still saved to the project
    return this.stored = this.#options.store.put(data).catch(logError);
  }

  async #forget(word: {id: string}): Promise<void> {
    try {
      await this.#options.store.delete(word.id);
    } catch (error) {
      logError(error);
    }
  }

  #save(word: AddedWord): void {
    word.show();
    void this.#store({...word.data}); // now, as an earlier part of it can take seconds
    word.dirty = true;
    word.status = 'saving';
    word.running ??= this.#run(word).finally(() => {
      word.running = undefined;
      if (word.dirty) this.#save(word);
    });
  }

  async #run(word: AddedWord): Promise<void> {
    while (word.dirty) {
      word.dirty = false;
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

    // More can arrive while this is saved
    await this.#options.languagesReady();
    const existing = await unlessConnectionLost(() => api.getEntry(data.id));
    if (!existing && data.saved && !(await this.#startOver(data))) return false;
    if (existing) this.#replaceMovedSense(data, existing);
    const saving = {...data, recording: data.recording?.mediaUri ? data.recording : undefined, photo: data.photo?.mediaUri ? data.photo : undefined};
    if (existing) {
      const sense = existing.senses.find(({id}) => id === data.senseId);
      if (sense && this.#isNew(saving, 'photo') && !sense.pictures.some(({id}) => id === data.pictureId)) {
        await unlessConnectionLost(() => api.createPicture(data.id, data.senseId, pictureOf(saving)));
      }
      const before = (await unlessConnectionLost(() => api.getEntry(data.id))) ?? existing;
      const after = this.#filled(saving, structuredClone(before), true);
      if (JSON.stringify(before) !== JSON.stringify(after)) await unlessConnectionLost(() => api.updateEntry(before, after));
    } else {
      await unlessConnectionLost(() => api.createEntry(this.#filled(saving, defaultEntry(), false), createEntryOptions.withMainPublication));
    }
    data.saved = {word: saving.marked ?? saving.word, gloss: saving.gloss, recording: saving.recording?.mediaUri, photo: saving.photo?.mediaUri};
    return true;
  }

  /**
   * The word is gone, but got something new here since. Then it becomes a new word, or that would be lost.
   * A text alone doesn't bring back what somebody deleted, but it does if the word was merged.
   */
  async #startOver(data: StoredWord): Promise<boolean> {
    if (!this.#isNew(data, 'recording') && !this.#isNew(data, 'photo')) {
      if (!this.#isNew(data, 'word') && !this.#isNew(data, 'gloss')) return false;
      if (!(await unlessConnectionLost(() => this.#options.api().getMergedInto(data.id)))) return false;
    }
    const goneId = data.id;
    Object.assign(data, {id: randomId(), senseId: randomId(), pictureId: randomId(), saved: undefined});
    await this.#store({...data});
    await this.#forget({id: goneId});
    return true;
  }

  /** Its meaning is in another word now, or gone. Nothing can be added to it from here, and its id can't be used again. */
  #replaceMovedSense(data: StoredWord, entry: IEntry): void {
    const wasSaved = data.saved && (data.topic || data.saved.gloss || data.saved.photo);
    if (!wasSaved || entry.senses.some(({id}) => id === data.senseId)) return;
    if (!this.#isNew(data, 'gloss') && !this.#isNew(data, 'photo')) return;
    data.senseId = randomId();
    data.saved = {...data.saved, gloss: undefined};
  }

  /** What was saved before may have been corrected elsewhere since */
  #isNew({saved, ...data}: StoredWord, part: keyof SavedParts): boolean {
    const value = part === 'word' ? data.marked ?? data.word : data[part];
    const current = typeof value === 'object' ? value.mediaUri : value;
    return !!current && current !== saved?.[part];
  }

  #filled(data: StoredWord, entry: IEntry, isSaved: boolean): IEntry {
    const languages = this.#options.languages();
    const glossLanguage = data.glossLanguage ?? languages.gloss;
    if ((data.word && !languages.word) || (data.gloss && !glossLanguage) || (data.recording && !languages.recording)) {
      throw new Error('The project has no language for a part of this word');
    }
    entry.id = data.id;
    if (this.#isNew(data, 'word')) {
      const keepsType = isSaved && !!data.morphType && !!morphTypeChangeProblem(entry, data.morphType);
      entry.lexemeForm[languages.word!] = keepsType && data.marked || data.word!;
      if (data.morphType && !keepsType) entry.morphType = data.morphType;
    }
    if (this.#isNew(data, 'recording')) entry.lexemeForm[languages.recording!] = data.recording!.mediaUri!;
    if (!this.#isNew(data, 'gloss') && !this.#isNew(data, 'photo') && (data.saved || !data.topic)) return entry;
    let sense = entry.senses.find(({id}) => id === data.senseId);
    if (!sense) {
      sense = {...defaultSense(entry.id), id: data.senseId, semanticDomains: data.topic ? [data.topic] : []};
      if (this.#isNew(data, 'photo')) sense.pictures = [pictureOf(data)];
      entry.senses.push(sense);
    }
    if (this.#isNew(data, 'gloss')) sense.gloss[glossLanguage!] = data.gloss!;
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
    const conversion = this.#converting.then(() => (this.#options.toFlac ?? convertToFlac)(file)).catch((error) => {
      logError(error);
      return file; // FieldWorks may not play it, but nobody has to say the word again
    });
    this.#converting = conversion;
    return conversion;
  }
}

function pictureOf({pictureId, photo}: StoredWord) {
  return {id: pictureId, mediaUri: photo!.mediaUri!, caption: {}};
}

function lockName(session: string): string {
  return `add-words:${session}`;
}
