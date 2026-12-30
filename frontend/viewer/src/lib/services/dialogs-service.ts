import {useProjectContext} from '$project/project-context.svelte';
import type {IEntry} from '$lib/dotnet-types';
import {useWritingSystemService, type WritingSystemService} from '$project/data';
import type {AudioOfferOptions, AudioOfferResult} from '$lib/components/audio/OfferAudioDialog.svelte';
import type {FieldAudioRequest} from '$lib/components/audio/field-audio.svelte';
import type {DeleteDialogOptions} from '$lib/entry-editor/DeleteDialog.svelte';
import type {EntryTemplate, NewEntryOptions, SenseTemplate} from '$lib/entry-editor/NewEntryDialog.svelte';

const symbol = Symbol.for('fw-lite-dialogs');

export function useDialogsService() {
  const projectContext = useProjectContext();
  const writingSystemService = useWritingSystemService();
  return projectContext.getOrAdd(symbol, () => new DialogsService(writingSystemService));
}

export class DialogsService {
  constructor(private writingSystemService: WritingSystemService) {
  }

  #invokeDeleteDialog: undefined | ((subject: string, subjectDescription?: string, options?: DeleteDialogOptions) => Promise<boolean>);
  set invokeDeleteDialog(dialog: ((subject: string, subjectDescription?: string, options?: DeleteDialogOptions) => Promise<boolean>) | undefined) {
    this.#invokeDeleteDialog = dialog;
  }
  #invokeNewEntryDialog: undefined | ((newEntry: Partial<IEntry>, newSense?: SenseTemplate, options?: NewEntryOptions) => Promise<IEntry | undefined>);
  set invokeNewEntryDialog(dialog: ((newEntry: Partial<IEntry>, newSense?: SenseTemplate, options?: NewEntryOptions) => Promise<IEntry | undefined>)) {
    this.#invokeNewEntryDialog = dialog;
  }

  #invokeFieldAudioDialog: undefined | ((request: FieldAudioRequest) => void);
  set invokeFieldAudioDialog(dialog: ((request: FieldAudioRequest) => void) | undefined) {
    this.#invokeFieldAudioDialog = dialog;
  }

  #invokeManageCustomViews: undefined | (() => void);
  set invokeManageCustomViews(dialog: (() => void) | undefined) {
    this.#invokeManageCustomViews = dialog;
  }

  #invokeOfferAudio: undefined | ((options?: AudioOfferOptions) => Promise<AudioOfferResult>);
  set invokeOfferAudio(dialog: ((options?: AudioOfferOptions) => Promise<AudioOfferResult>) | undefined) {
    this.#invokeOfferAudio = dialog;
  }

  /** The new word that is about to open. Its fields don't get the focus: the user may still be typing for the dialog. */
  addedEntryId: string | undefined;

  /** `search.wsId` is the writing system the search text was typed in; it defaults to the project's default vernacular. */
  async createNewEntry(search?: {text: string, wsId?: string}, newEntry?: EntryTemplate, newSense?: SenseTemplate, options?: NewEntryOptions): Promise<IEntry | undefined> {
    if (!this.#invokeNewEntryDialog) throw new Error('No new entry dialog');
    const partialEntry: Partial<IEntry> = {};
    Object.assign(partialEntry, newEntry);
    if (search?.text) {
      const wsId = search.wsId ?? this.writingSystemService.defaultVernacular?.wsId;
      if (wsId === undefined) throw new Error('No default vernacular');
      partialEntry.lexemeForm = {[wsId]: search.text};
    }
    const entry = await this.#invokeNewEntryDialog(partialEntry, newSense, options);
    return entry;
  }
  async promptDelete(subject: string, subjectDescription?: string, options?: DeleteDialogOptions): Promise<boolean> {
    if (!this.#invokeDeleteDialog) throw new Error('No delete dialog');
    return this.#invokeDeleteDialog(subject, subjectDescription, options);
  }

  addFieldAudio(request: FieldAudioRequest): void {
    if (!this.#invokeFieldAudioDialog) throw new Error('No audio dialog');
    this.#invokeFieldAudioDialog(request);
  }

  /** Turns on audio, or says who can. Resolves when the dialog has closed. */
  async offerAudio(options?: AudioOfferOptions): Promise<AudioOfferResult> {
    if (!this.#invokeOfferAudio) throw new Error('No audio offer dialog');
    return this.#invokeOfferAudio(options);
  }

  openManageCustomViews(): void {
    if (!this.#invokeManageCustomViews) throw new Error('No manage custom views dialog');
    this.#invokeManageCustomViews();
  }
}
