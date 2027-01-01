import {FFmpegApi} from '$lib/components/audio/ffmpeg';
import {createEntryOptions} from '$lib/create-entry-options';
import {SortField, type IEntry, type IMiniLcmJsInvokable, type ISemanticDomain, type ISense, type MorphTypeKind} from '$lib/dotnet-types';
import {UploadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/UploadFileResult';
import {logError} from '$lib/errors/global-errors';
import {ConnectionLostError, onConnectionRestored, unlessConnectionLost} from '$lib/services/backend-connection';
import {classifyDuplicateCheckResults, getDuplicateCheckQueries, normalizeForExactCompare} from '$lib/entry-editor/duplicate-check/duplicate-check';
import {useSaveHandler, type SaveHandler} from '$lib/services/save-event-service.svelte';
import {defaultEntry, defaultSense, randomId} from '$lib/utils';
import {delay} from '$lib/utils/time';
import {generatedMediaFilename} from '$lib/utils/media-filename';
import {useWritingSystemService} from '$project/data';
import {useEventListener} from 'runed';
import {untrack} from 'svelte';
import {gt} from 'svelte-i18n-lingui';
import {AppNotification} from '$lib/notifications/notifications';
import {morphTypeChangeProblem} from '$project/data/morph-type-change';
import {useProjectContext} from '$project/project-context.svelte';
import {same} from '$lib/entry-editor/merge-edit';
import {hasMoreThanAdded, waitsForWord} from './more-than-added';
import {IndexedDbWordStore, isOnlyPhoto, isSaved, type SavedParts, type StoredFile, type StoredWord, type WordStore} from './word-store';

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
  /** The words of the dictionary with this text */
  find: (text: string) => Promise<IEntry[]>;
  project: string;
  /** Who is signed in, if anybody */
  user?: () => string | undefined;
  languages: () => WordLanguages;
  /** Before that they are empty */
  languagesReady: () => Promise<void>;
  store: WordStore;
  saveHandler: SaveHandler;
  toFlac?: (file: File) => Promise<File>;
}

/** The dictionary has what was typed, with the same meaning if there is one */
export interface KnownWord {
  text: string;
  gloss: string;
  entries: IEntry[];
  /** It was added all the same, because it had a sound or photo */
  added: boolean;
  prompt?: ListPrompt;
}

/** A shorter recording is a slip of the finger */
const MIN_RECORDING_MS = 400;
const CLOSING_MS = 1000;
const ENDING_MS = 3 * CLOSING_MS;

/** A word added on this device in this visit, or a photo from before that still lacks its word. What isn't saved yet is also in the store. */
export class AddedWord {
  readonly data: StoredWord;
  status = $state<'saving' | 'saved' | 'failed'>('saving');
  word = $state<string>();
  gloss = $state<string>();
  topic = $state.raw<ISemanticDomain>();
  soundUrl = $state<string>();
  photoUrl = $state<string>();
  /** Said so far. The project gets it when the recording ends, and until then the device keeps it whatever else is stored or saved. */
  said: StoredFile | undefined;
  /** Changes that arrive while it is saved are saved in another round */
  dirty = false;
  /** No meaning comes any more, so it can be told when the dictionary has it. Until then the field shows it. */
  complete = false;
  /** Settles when that is known */
  answer: Promise<void> = Promise.resolve();
  /** Was on the card before this one */
  before: AddedWord | undefined;
  /** The words that made this one unnecessary. It isn't in the list any more then. */
  existing: IEntry[] | undefined;
  /** The same words, but this one was added all the same: it had a sound or photo already, or was saved under another text */
  twins: IEntry[] = [];
  running: Promise<void> | undefined;
  /** Neither the project nor the device has it: the device is full, or keeps nothing */
  onlyHere = false;
  /** It was removed and is only here because that failed */
  removalFailed = false;

  constructor(data: StoredWord) {
    this.data = data;
    this.show();
  }

  get id(): string {
    return this.data.id;
  }

  show() {
    const {gloss, topic, recording, photo} = this.data;
    this.word = this.text;
    this.gloss = gloss;
    this.topic = topic;
    this.soundUrl ??= recording && URL.createObjectURL(asFile(recording));
    this.photoUrl ??= photo && URL.createObjectURL(asFile(photo));
  }

  /** As it was typed */
  get text(): string | undefined {
    return this.data.marked ?? this.data.word;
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

export function useAddedWords(): WordsByUser {
  const project = useProjectContext();
  const writingSystems = useWritingSystemService();
  const saveHandler = useSaveHandler();
  return project.getOrAdd(symbol, () => new WordsByUser(() => new AddedWords({
    api: () => project.api,
    find: async (text) => {
      const [language] = writingSystems.vernacularNoAudio;
      if (!language) return [];
      const queries = getDuplicateCheckQueries({lexemeForm: {[language.wsId]: text}, citationForm: {}}, undefined, writingSystems);
      const found = await unlessConnectionLost(() => project.api.searchEntries(text, {
        offset: 0, count: 50, order: {field: SortField.SearchRelevance, writingSystem: language.wsId, ascending: true},
      }));
      return classifyDuplicateCheckResults(found, queries, writingSystems).filter(({kind}) => kind === 'same-word').map(({entry}) => entry);
    },
    // The type too: a FieldWorks project and its copy share their code and ids.
    project: `${project.projectType}:${project.projectCode}`,
    user: () => project.projectData?.lastUserId,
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
  })));
}

/** When somebody else signs in on the open page, it starts again for them. What isn't saved waits for the one who made it. */
export class WordsByUser {
  current = $state.raw() as AddedWords;
  #close!: () => void;

  constructor(private readonly create: () => AddedWords) {
    this.#open();
    $effect(() => {
      if (this.current.isSignedIn) return;
      this.#close();
      untrack(() => this.#open());
    });
    $effect(() => () => this.#close());
  }

  #open() {
    this.#close = $effect.root(() => void (this.current = this.create()));
  }
}

/**
 * The words that one user added in this visit, newest first. A sound, photo or text goes to the current word while that has none,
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
  /** To be told: the last word that was in the dictionary already */
  known = $state.raw<KnownWord>();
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
  #user: string | undefined;
  #converting: Promise<unknown> = Promise.resolve();
  #asking: Promise<void> = Promise.resolve();
  #capturing: Promise<unknown> = Promise.resolve();
  #deleting: Promise<unknown> = Promise.resolve();

  constructor(options: Options) {
    this.#options = options;
    this.project = options.project;
    onConnectionRestored(() => this.retryAll());
    // A window that was opened later may be closed now
    useEventListener(() => window, 'focus', () => this.#started && void this.#takeOverAll());
    $effect(() => () => void this.#close());
  }

  /** Until somebody signs in, nobody in particular */
  get user(): string | undefined {
    return this.#user ??= this.#options.user?.();
  }

  get isSignedIn(): boolean {
    const now = this.#options.user?.();
    return !now || now === this.user;
  }

  /** Saving takes several steps, and the dictionary takes each for a change by who is signed in then */
  get #api(): IMiniLcmJsInvokable {
    if (!this.isSignedIn) throw new Error('Somebody else is signed in now');
    return this.#options.api();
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
        this.#adopt(data);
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

  #adopt(data: StoredWord): AddedWord {
    const word = new AddedWord({...data, session: this.session, user: this.user ?? data.user});
    word.complete = true;
    if (data.removed) {
      void this.#store({...word.data});
      this.#delete(word);
      return word;
    }
    this.words = [word, ...this.words];
    void this.#store({...word.data}); // as this window's, or the next one that waits would take it too
    if (isOnlyPhoto(data) && isSaved(data)) {
      word.status = 'saved';
      void this.#dropIfAnswered(word);
      this.#goOnWithPhoto();
      return word;
    }
    // It may have got a sound or photo in the moment before the app closed
    if (data.recording || data.photo) this.#save(word);
    else this.retry(word);
    this.#goOnWithPhoto();
    return word;
  }

  /** The line of a word list that is on the screen now, if any */
  ask(prompt: ListPrompt | undefined): void {
    this.commitRemoval();
    this.current = undefined;
    this.prompt = prompt;
    this.#goOnWithPhoto();
  }

  /** The line has only a photo from here, also from an earlier visit. What is said or typed now is the word for it. */
  #goOnWithPhoto(): void {
    if (!this.prompt || this.current || this.removed) return;
    this.current = this.words.find(word => this.answers(word) && isOnlyPhoto(word.data) && !word.removalFailed);
    if (this.current) void this.#dropIfAnswered(this.current);
  }

  /** Somebody else may have written the word for the photo, or deleted it */
  async #dropIfAnswered(word: AddedWord): Promise<void> {
    if (word.status !== 'saved') return;
    let entry: IEntry | undefined;
    try {
      entry = (await unlessConnectionLost(() => this.#options.api().getEntry(word.id))) ?? undefined;
    } catch (error) {
      return logError(error); // it is asked again when the line comes back
    }
    await this.#allCaptured();
    if (word.status !== 'saved' || !isOnlyPhoto(word.data) || !this.words.includes(word) || entry && waitsForWord(word.data, entry)) return;
    this.#dropDeleted(word);
    await this.#forget(word);
  }

  /** Does nothing if that window goes on. One that was just reloaded or left ends in a moment. */
  async whenEnded(session: string, action: () => void): Promise<void> {
    if (!navigator.locks) return action();
    const signal = AbortSignal.timeout(ENDING_MS);
    await navigator.locks.request(lockName(session), {signal}, action).catch(error => signal.aborted || logError(error));
  }

  /** What another user of this device added waits for them. */
  async #stored(): Promise<StoredWord[]> {
    return (await this.#options.store.all(this.project)).filter(word => this.#isOwn(word));
  }

  #isOwn({user}: StoredWord): boolean {
    return !user || user === this.user;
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
    const isCurrent = prompt?.gloss === this.prompt?.gloss && prompt?.language === this.prompt?.language;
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
      user: this.user,
      addedAt: Date.now(),
      // The store cannot clone a proxy
      ...(prompt ? {gloss: prompt.gloss, glossLanguage: prompt.language} : {topic: $state.snapshot(this.topic)}),
    });
  }

  addText(prompt: ListPrompt | undefined, word: string, morphType?: MorphTypeKind, marked?: string): AddedWord {
    const target = this.#target(data => !data.word, prompt);
    this.setWord(target, word, morphType, marked);
    return target;
  }

  /**
   * A typed word that may be in the dictionary already. It is the current word at once, because the answer can come late,
   * and what is recorded or photographed meanwhile belongs to it.
   */
  begin(prompt: ListPrompt | undefined, word: string, morphType?: MorphTypeKind, marked?: string): AddedWord {
    const waits = this.waitsForText;
    const before = this.current;
    const target = this.#target(data => waits && !data.word, prompt);
    if (!waits) {
      target.data.unchecked = true;
      target.before = before;
    }
    this.change(target, word, morphType, marked);
    return target;
  }

  /** The text was corrected */
  change(target: AddedWord, word: string, morphType?: MorphTypeKind, marked?: string): void {
    this.setWord(target, word, morphType, marked);
    this.#check(target);
  }

  #check(word: AddedWord): void {
    const {text} = word;
    if (!text) return;
    word.twins = [];
    if (word.data.unchecked) word.status = 'saving';
    // One after the other, because the same word may just have been typed
    word.answer = this.#asking = this.#asking.then(() => this.#ask(word, text)).catch((error) => {
      logError(error);
      if (word.data.unchecked) word.status = 'failed'; // trying again asks again
    });
  }

  async #ask(target: AddedWord, text: string): Promise<void> {
    for (const word of this.words) if (word !== target && word.text === text) await word.running;
    await this.#options.languagesReady();
    await this.#started;
    // The same word may just have been removed, or is about to be
    if (this.removed !== target && this.removed?.text === text) this.commitRemoval();
    await this.#deleting;
    let existing: IEntry[] = [];
    try {
      existing = (await this.#options.find(text)).filter(({id}) => id !== target.id);
    } catch (error) {
      if (error instanceof ConnectionLostError) throw error;
      logError(error); // better a word twice than not at all
    }
    // Its removal failed, and now somebody wants it after all
    for (const word of this.words) if (word.removalFailed && existing.some(({id}) => id === word.id)) this.retry(word);
    if (existing.length) await this.#allCaptured();
    if (target.text !== text || !this.words.includes(target)) return;
    const {gloss, glossLanguage, topic} = target.data;
    const [same] = gloss ? this.sensesWith(existing, gloss, glossLanguage) : [];
    if (target.data.unchecked) {
      if (!existing.length || gloss && !same) return this.#save(target);
      if (same && topic && !same.semanticDomains.some(({id}) => id === topic.id)) {
        await unlessConnectionLost(() => this.#api.addSemanticDomainToSense(same.id, topic));
      }
    }
    // It may have got a sound or photo while the topic was added
    if (target.data.unchecked) this.#drop(target, existing);
    else target.twins = existing;
    if (target.complete) this.#tellIfKnown(target);
  }

  #tellIfKnown(word: AddedWord): void {
    const entries = word.existing ?? word.twins;
    const {text, data: {gloss = '', glossLanguage}} = word;
    if (!text || !entries.length || gloss && !this.sensesWith(entries, gloss, glossLanguage).length) return;
    this.known = {text, gloss, entries, added: !word.existing, prompt: glossLanguage ? {gloss, language: glossLanguage} : undefined};
  }

  sensesWith(entries: IEntry[], gloss: string, language = this.#options.languages().gloss ?? ''): ISense[] {
    const normalize = (text?: string) => normalizeForExactCompare(text).toLowerCase();
    return entries.flatMap(({senses}) => senses).filter(sense => normalize(sense.gloss[language]) === normalize(gloss));
  }

  #drop(word: AddedWord, existing: IEntry[]): void {
    word.existing = existing;
    const wasCurrent = this.current === word;
    this.#dropDeleted(word);
    let {before} = word;
    while (before?.existing) before = before.before;
    if (wasCurrent && before && this.words.includes(before)) this.current = before;
    void this.#forget(word);
  }

  /** While a sound or photo is taken, the word that it is for stays */
  capture<T>(take: () => Promise<T>): Promise<T> {
    const taking = take();
    this.#capturing = Promise.allSettled([this.#capturing, taking]);
    return taking;
  }

  /** A chosen photo is made smaller after the choosing ended, and that takes a while too */
  async #allCaptured(): Promise<void> {
    let last;
    while (last !== this.#capturing) await (last = this.#capturing);
  }

  setWord(target: AddedWord, word: string, morphType?: MorphTypeKind, marked?: string): void {
    Object.assign(target.data, {word, morphType, marked});
    this.#changed(target);
  }

  /** Without a meaning it only says that the word is complete */
  setGloss(target: AddedWord, gloss: string): void {
    target.complete = true;
    if (gloss) Object.assign(target.data, {gloss, glossLanguage: undefined});
    if (target.existing) {
      // The dictionary has the text, but does it have this meaning?
      target.existing = undefined;
      target.before = this.current;
      this.words = [target, ...this.words];
      this.current = target;
      this.#changed(target);
      return this.#check(target);
    }
    if (gloss || target.data.unchecked) this.#changed(target);
    this.#tellIfKnown(target);
  }

  #changed(word: AddedWord): void {
    if (!word.data.unchecked) return this.#save(word);
    word.removalFailed = false;
    word.show();
    void this.#store({...word.data});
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
        word.said = recording;
        void this.#store({...word.data, recording});
      },
      end: (milliseconds) => {
        word.said = undefined;
        if (milliseconds < MIN_RECORDING_MS || !recording.pieces.length) {
          if (!this.words.includes(word)) void this.#forget(word);
          else this.#changed(word);
          return undefined;
        }
        word.data.recording = recording;
        // Not there if it is new, or if somebody deleted it meanwhile
        if (!this.words.includes(word)) this.words = [word, ...this.words];
        this.current = word;
        this.#save(word);
        return word;
      },
    };
  }

  /** Goes on with a word of which only the texts are known, after the page was left or the app closed */
  async resume(data: StoredWord): Promise<AddedWord> {
    await this.#started;
    // Its photo or recording can still be on the device only
    const stored = (await this.#stored().catch(() => [])).find(({id, session, removed}) => id === data.id && (removed || session === data.session));
    if (stored?.removed) {
      const gone = new AddedWord(stored);
      gone.existing = [];
      return gone;
    }
    const word = this.words.find(({id}) => id === data.id)
      ?? (stored && this.#adopt(stored))
      // It may have a photo already, which isn't known here and has the old id
      ?? new AddedWord({...data, session: this.session, pictureId: randomId(), unchecked: true, saved: data.unchecked ? undefined : {word: data.marked ?? data.word}});
    if (this.words.includes(word)) return word;
    this.words = [word, ...this.words];
    this.current = word;
    this.retry(word);
    return word;
  }

  /** It is in the project, or was removed there or never got there */
  async #askIfSaved(word: AddedWord): Promise<void> {
    let isSaved = true;
    try {
      isSaved = !!(await unlessConnectionLost(() => this.#api.getEntry(word.id)));
    } catch (error) {
      logError(error); // saving asks again
    }
    await this.#allCaptured();
    if (!word.data.unchecked || !this.words.includes(word)) return;
    if (!isSaved && !word.complete) {
      word.existing = [];
      return this.#dropDeleted(word);
    }
    if (!isSaved) await this.#becomeNew(word.data);
    if (word.complete || word.text !== word.data.saved?.word) return this.#save(word);
    word.data.unchecked = false;
    word.status = 'saved';
  }

  retry(word: AddedWord): void {
    if (!word.data.unchecked) this.#save(word);
    else if (word.data.saved) word.answer = this.#askIfSaved(word);
    else this.#check(word);
  }

  retryAll(): void {
    for (const word of this.words) {
      if (word.status !== 'failed') continue;
      if (word.removalFailed && word !== this.current) {
        this.#dropDeleted(word);
        this.#delete(word);
      } else this.retry(word);
    }
  }

  /**
   * Only hides it: the word is deleted once the way back is gone, or at the next start if the app is closed before that.
   * It comes back if the dictionary has more in it by then, because this page doesn't show that.
   */
  remove(word: AddedWord): void {
    this.commitRemoval();
    this.removed = word;
    word.data.removed = true;
    void this.#store({...word.data});
    this.words = this.words.filter(other => other !== word);
    if (this.current === word) this.current = undefined;
  }

  putBack(): void {
    const word = this.removed;
    if (!word) return;
    this.removed = undefined;
    this.current = word;
    this.words = [word, ...this.words];
    word.data.removed = undefined;
    if (word.status === 'saved') void this.#forgetSaved(word);
    else this.#changed(word);
    if (word.data.unchecked) this.retry(word);
  }

  commitRemoval(): void {
    const word = this.removed;
    if (!word) return;
    this.removed = undefined;
    this.#delete(word);
  }

  #delete(word: AddedWord): void {
    this.#deleting = Promise.all([this.#deleting, this.#deleteUnlessChanged(word)]);
  }

  async #deleteUnlessChanged(word: AddedWord, refused?: IEntry): Promise<void> {
    await word.running;
    try {
      // Also when saving failed: the answer may have been lost, not the word
      const entry = await unlessConnectionLost(() => this.#api.getEntry(word.id));
      if (refused) throwIfSame(refused, entry);
      if (entry && hasMoreThanAdded(word.data, entry)) {
        word.data.removed = undefined;
        this.words = [word, ...this.words];
        if (word.status === 'saved') await this.#forgetSaved(word);
        else this.retry(word); // a part of it isn't saved yet
        AppNotification.display(gt`The word stays in the dictionary, because it was changed there.`, {type: 'warning', timeout: 'long', description: word.text ?? word.gloss});
        return;
      }
      if (entry && !(await this.#options.saveHandler.handleSave(() => unlessConnectionLost(() => this.#api.deleteEntryIfUnchanged(entry))))) {
        return await this.#deleteUnlessChanged(word, entry); // it changed since it was read
      }
      await this.#forget(word);
      word.release();
    } catch (error) {
      logError(error);
      if (!this.isSignedIn) return; // it is done when its user is back
      word.data.removed = undefined; // the store still says it, so the next start tries again
      word.removalFailed = true;
      word.status = 'failed';
      this.words = [word, ...this.words];
    }
  }

  #store(data: StoredWord): Promise<void> {
    const said = this.words.find(({id}) => id === data.id)?.said;
    return this.stored = this.#options.store.put(said ? {...data, recording: said} : data).then(() => true, (error) => {
      logError(error); // full or blocked: the word is still saved to the project
      return false;
    }).then((isKept) => {
      const word = this.words.find(({id}) => id === data.id);
      if (word) word.onlyHere = !isKept;
    });
  }

  /** Every other word that isn't saved yet is still there at the next start */
  async #tellIfOnlyHere(word: AddedWord): Promise<void> {
    await this.stored;
    if (!word.onlyHere || word.status !== 'failed') return;
    const name = word.text ?? word.gloss ?? (word.data.recording ? gt`Recorded word` : gt`Photo without a word`);
    AppNotification.error(gt`"${name}" is not saved, and this device has no room to keep it. Try again before you close the dictionary or the app.`,
      undefined, undefined, `only-here-${word.id}`);
  }

  async #forget(word: {id: string}): Promise<void> {
    const recorded = this.words.find(({id, said}) => id === word.id && said);
    if (recorded) return this.#store({...recorded.data});
    try {
      await this.#options.store.delete(word.id);
    } catch (error) {
      logError(error);
    }
  }

  /** A photo without a word stays on the device, so that the word can still be added to it after a restart */
  #forgetSaved(word: AddedWord): Promise<void> {
    return isOnlyPhoto(word.data) ? this.#store({...word.data}) : this.#forget(word);
  }

  #save(word: AddedWord): void {
    word.data.unchecked = word.removalFailed = false;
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
          await (word.data.removed ? this.#store({...word.data}) : exists ? this.#forgetSaved(word) : this.#forget(word));
          word.status = 'saved';
          if (!exists) {
            this.#dropDeleted(word);
            this.#tellDeleted(word.data);
          }
        }
      } catch (error) {
        logError(error); // the word shows it, and has the way to try again
        if (word.dirty) continue;
        word.status = 'failed';
        void this.#tellIfOnlyHere(word);
      }
    }
  }

  #dropDeleted(word: AddedWord): void {
    this.words = this.words.filter(other => other !== word);
    if (this.current === word) this.current = undefined;
  }

  /** What was typed since then doesn't bring it back, but it can be copied */
  #tellDeleted(data: StoredWord): void {
    const texts = [this.#isNew(data, 'word') && (data.marked ?? data.word), this.#isNew(data, 'gloss') && data.gloss].filter(text => !!text).join('\n');
    const headword = data.marked ?? data.word ?? data.gloss ?? '';
    if (texts) AppNotification.error(gt`"${headword}" was deleted while you were changing it. Your last changes were not saved.`, texts, texts);
  }

  /** False if somebody deleted the word meanwhile. The ids stay the same, so a second try never makes a second word. */
  async #saveWhatIsMissing(data: StoredWord, refused?: IEntry): Promise<boolean> {
    if (data.recording && !data.recording.mediaUri) data.recording.mediaUri = await this.#upload(data.recording, true);
    if (data.photo && !data.photo.mediaUri) data.photo.mediaUri = await this.#upload(data.photo, false);
    await this.#store({...data});

    // More can arrive while this is saved
    await this.#options.languagesReady();
    let existing: IEntry | undefined = (await unlessConnectionLost(() => this.#api.getEntry(data.id))) ?? undefined;
    if (refused) throwIfSame(refused, existing);
    if (!existing && data.saved && !(await this.#startOver(data))) return false;
    if (existing && this.#wasFilledIn(data, existing)) {
      await this.#becomeNew(data);
      existing = undefined;
    }
    if (existing) this.#replaceMovedSense(data, existing);
    const saving = {...data, recording: data.recording?.mediaUri ? data.recording : undefined, photo: data.photo?.mediaUri ? data.photo : undefined};
    // Stored before it is sent: the answer can get lost, and then this tells what is the own text
    const {word, marked, gloss, recording} = saving;
    data.sent = [...data.sent ?? [], ...[word, marked, gloss, recording?.mediaUri].filter(text => text !== undefined && !data.sent?.includes(text)) as string[]];
    void this.#store({...data});
    if (existing) {
      const before = existing;
      const after = this.#filled(saving, structuredClone(before), true);
      if (JSON.stringify(before) !== JSON.stringify(after) && !(await unlessConnectionLost(() => this.#api.updateEntryIfUnchanged(before, after)))) {
        return this.#saveWhatIsMissing(data, before); // somebody else changed it since it was read
      }
      const sense = before.senses.find(({id}) => id === data.senseId);
      if (sense && this.#isNew(saving, 'photo') && !sense.pictures.some(({id}) => id === data.pictureId)) {
        await unlessConnectionLost(() => this.#api.createPicture(data.id, data.senseId, pictureOf(saving)));
      }
    } else {
      await unlessConnectionLost(() => this.#api.createEntry(this.#filled(saving, defaultEntry(), false), createEntryOptions.withMainPublication));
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
      if (!(await unlessConnectionLost(() => this.#api.getMergedInto(data.id)))) return false;
    }
    await this.#becomeNew(data);
    return true;
  }

  /** Somebody else wrote or recorded the word that was still missing here. Both stay, so this one gets a word of its own. */
  #wasFilledIn(data: StoredWord, {lexemeForm}: IEntry): boolean {
    const {word, recording} = this.#options.languages();
    return this.#gotAnother(data, 'word', lexemeForm[word!]) || this.#gotAnother(data, 'recording', lexemeForm[recording!]);
  }

  /** Not when it is what this page sent before. Then a new text corrects the own one. */
  #gotAnother(data: StoredWord, part: 'word' | 'gloss' | 'recording', current: string | undefined): boolean {
    if (!data.sent && !data.saved || !current?.trim() || !this.#isNew(data, part)) return false;
    const own = [...data.sent ?? [], data.saved?.[part], data.word, data.marked, data.gloss, data.recording?.mediaUri];
    return !own.some(text => normalizeForExactCompare(text) === normalizeForExactCompare(current));
  }

  /** The old id can't be used again: that word is deleted, or somebody else's now */
  async #becomeNew(data: StoredWord): Promise<void> {
    const goneId = data.id;
    Object.assign(data, {id: randomId(), senseId: randomId(), pictureId: randomId(), sent: undefined, saved: undefined});
    await this.#store({...data});
    await this.#forget({id: goneId});
  }

  /** Its meaning is in another word now, or gone. Nothing can be added to it from here, and its id can't be used again. */
  #replaceMovedSense(data: StoredWord, entry: IEntry): void {
    const own = entry.senses.find(({id}) => id === data.senseId);
    // Somebody else wrote another meaning there, so this one comes beside it
    if (own && this.#gotAnother(data, 'gloss', own.gloss[data.glossLanguage ?? this.#options.languages().gloss!])) {
      data.senseId = randomId();
      return;
    }
    const wasSaved = data.saved && (data.topic || data.saved.gloss || data.saved.photo);
    if (!wasSaved || own) return;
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
    const response = await unlessConnectionLost(() => this.#api.saveFile(file, metadata));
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

/** Trying again helps only if somebody did change it. */
function throwIfSame(refused: IEntry, current: IEntry | undefined): void {
  if (same(refused, current)) throw new Error('A save was refused, though nobody changed what it began with');
}

function pictureOf({pictureId, photo}: StoredWord) {
  return {id: pictureId, mediaUri: photo!.mediaUri!, caption: {}};
}

function lockName(session: string): string {
  return `add-words:${session}`;
}
