import type { OpenWebViewOptions, WebViewProps } from '@papi/core';
import type { IEntryService, IProjectModel, LexiconEntriesChanged, SuccessHolder } from 'lexicon';
import type {
  AuthServerStatus,
  DownloadAndSelectResult,
  LocalLexiconsResult,
  LoginResult,
} from '../utils/fw-lite-api';

// TODO: Sort out internal types and those that need to be exposed for other extensions.

declare module 'lexicon' {
  /* eslint-disable @typescript-eslint/no-shadow */

  export type IEntry = import('@dotnet-types').IEntry;
  export type IMorphType = import('@dotnet-types').IMorphType;
  export type IMultiString = import('@dotnet-types').IMultiString;
  export type IPartOfSpeech = import('@dotnet-types').IPartOfSpeech;
  export type IProjectModel = import('@dotnet-types').IProjectModel;
  export type ISense = import('@dotnet-types').ISense;
  export type ISemanticDomain = import('@dotnet-types').ISemanticDomain;
  export type IWritingSystems = import('@dotnet-types').IWritingSystems;

  export type ProjectSettingKey = import('./enums.ts').ProjectSettingKey;
  export type WebViewType = import('./enums.ts').WebViewType;

  export type PartialEntry = Omit<Partial<IEntry>, 'senses'> & {
    senses?: Partial<ISense>[];
  };

  /**
   * Entries of one lexicon that were changed or deleted, whether through `lexicon.entryService`, in
   * FW Lite, or by a sync with Lexbox. Best effort: a change can occasionally go unreported, as
   * while FW Lite is starting, and an FwData lexicon edited in FieldWorks reports nothing.
   */
  export interface LexiconEntriesChanged {
    /**
     * As a project's `lexicon.lexiconCode` setting holds it, so the two can be compared. Sent a
     * second time with the code alone when settings from older versions mean this lexicon by it.
     */
    lexiconCode: string;
    lexiconType: LexiconRef['type'];
    /** Entries added or edited, a change to one of their senses included. */
    changedEntryIds: string[];
    deletedEntryIds: string[];
  }

  export interface LexiconRef {
    code: string;
    type: 'FwData' | 'Harmony';
  }

  export type WebViewIds = {
    [webViewKey in WebViewType]?: string;
  };

  export interface SuccessHolder {
    success: boolean;
    /** When `success` is false, a human-readable reason (e.g. a backend validation message). */
    error?: string;
  }

  /** Entry fields an `IEntryFieldFilter` can search. */
  export type EntryQueryField = 'lexemeForm' | 'citationForm' | 'gloss' | 'definition';

  /** How an `IEntryFieldFilter`'s text must match a field's value. */
  export type EntryQueryMatch = 'contains' | 'exact' | 'startsWith' | 'endsWith';

  /**
   * Matches entries by the text of chosen fields. An entry matches if any of the fields matches in
   * any of the writing systems searched. A blank `text` or empty `fields` means no filter.
   *
   * Case and diacritics are compared as `surfaceForm` compares them, in every kind of lexicon.
   * Unlike `surfaceForm`, this does not ignore morph-type markers.
   */
  export interface IEntryFieldFilter {
    readonly text: string;
    readonly fields: readonly EntryQueryField[];
    /**
     * Defaults to every non-audio writing system of the field's kind: vernacular for forms,
     * analysis for gloss and definition.
     */
    readonly writingSystem?: string;
    /** Defaults to `'contains'`. */
    readonly match?: EntryQueryMatch;
    /** Defaults to false, ignoring case. */
    readonly matchCase?: boolean;
    /** Defaults to false, ignoring diacritics. */
    readonly matchDiacritics?: boolean;
  }

  /** Narrows entries. An entry must match every criterion given. */
  export interface IEntryQuery {
    /** Matches headwords, forms, and glosses in any writing system, ignoring case and diacritics. */
    readonly surfaceForm?: string;
    readonly semanticDomain?: string;
    readonly fieldFilter?: IEntryFieldFilter;
  }

  /**
   * Reads and writes the lexical data of one lexicon at a time.
   *
   * `lexiconCode` is what a project's `lexicon.lexiconCode` setting holds; pass it on unchanged. It
   * is the lexicon's kind and code (`FwData:my-code` or `Harmony:my-code`), since a FieldWorks and
   * an FW Lite lexicon can have the same code. Settings from older versions hold only the code,
   * which means the FW Lite lexicon if there is one and the FieldWorks one otherwise.
   *
   * Record-returning methods resolve `undefined` when the lexicon or record is missing and reject
   * only for backend faults or other unknown failures. `deleteEntry` is the exception: a missing
   * lexicon or entry rejects because there is no meaningful absence value to return.
   *
   * IDs are GUIDs minted by the lexicon; any other shape is treated as not found rather than as a
   * fault.
   */
  export interface IEntryService {
    /**
     * @param query - Ignored unless it narrows by surface form, semantic domain, or field filter.
     * @returns Matching entries, or `undefined` when the query narrows by nothing or the lexicon is
     *   missing. Empty when the lexicon holds no match.
     */
    getEntries(lexiconCode: string, query: IEntryQuery): Promise<IEntry[] | undefined>;
    getEntry(lexiconCode: string, id: string): Promise<IEntry | undefined>;
    getSense(lexiconCode: string, id: string): Promise<ISense | undefined>;
    /**
     * @returns Every analysis and vernacular writing system of the lexicon, each list in the
     *   lexicon's own order, or `undefined` when the lexicon is missing.
     */
    getWritingSystems(lexiconCode: string): Promise<IWritingSystems | undefined>;
    /**
     * The markers to put around a form, like the hyphen of a suffix. They can differ per lexicon.
     *
     * In each writing system, FW Lite's headword is the citation form as it is or, without one, the
     * lexeme form between the `prefix` and `postfix` of the morph type whose `kind` is the entry's
     * `morphType`.
     *
     * @returns Every morph type of the lexicon, or `undefined` when the lexicon is missing.
     */
    getMorphTypes(lexiconCode: string): Promise<IMorphType[] | undefined>;
    /**
     * @returns The created entry, including any IDs minted by the lexicon, or `undefined` when the
     *   lexicon is missing. Rejects when the backend refuses the entry.
     */
    addEntry(lexiconCode: string, entry: PartialEntry): Promise<IEntry | undefined>;
    updateEntry(lexiconCode: string, entry: IEntry): Promise<void>;
    deleteEntry(lexiconCode: string, id: string): Promise<void>;
  }

  /** Additions for options/props of project-specific WebViews. */
  interface ProjectOptions {
    projectId?: string;
  }

  /** Base extension of OpenWebViewOptions for all project-specific WebViews. */
  export interface ProjectWebViewOptions extends OpenWebViewOptions, ProjectOptions {}

  /** Base extension of WebViewProps for all project-specific WebViews. */
  type ProjectWebViewProps = WebViewProps & ProjectOptions;

  /** Additions for options/props of WebViews that browse FW Lite. */
  interface BrowseOptions {
    url?: string;
  }

  /** Options for WebViews that browse FW Lite. */
  export interface BrowseWebViewOptions extends ProjectWebViewOptions, BrowseOptions {}

  /** Props for WebViews that browse FW Lite. */
  export type BrowseWebViewProps = ProjectWebViewProps & BrowseOptions;

  export interface LexiconLanguages {
    analysisLanguage: string;
    vernacularLanguage: string;
  }

  /** Additions for options/props of WebViews that interact with a lexicon via the FwLiteApi. */
  interface LexiconOptions extends Partial<LexiconLanguages> {
    lexiconCode?: string;
    /** The Paratext project's short name, for showing which project the view is scoped to. */
    projectName?: string;
    word?: string;
  }

  /** Options for WebViews that interact with a lexicon via the FwLiteApi. */
  export interface LexiconWebViewOptions extends ProjectWebViewOptions, LexiconOptions {}

  /** Props for WebViews that interact with a lexicon via the FwLiteApi. */
  export type LexiconWebViewProps = ProjectWebViewProps & LexiconOptions;

  /* eslint-enable @typescript-eslint/no-shadow */
}

declare module 'papi-shared-types' {
  export interface CommandHandlers {
    'lexicon.addEntry': (webViewId: string, entry: string) => Promise<SuccessHolder>;
    'lexicon.authServers': () => Promise<AuthServerStatus[] | undefined>;
    'lexicon.browseLexicon': (webViewId: string) => Promise<SuccessHolder>;
    'lexicon.createLexicon': (
      name: string,
      code: string,
      vernacularWs: string,
      analysisWs?: string,
    ) => Promise<SuccessHolder>;
    /**
     * Deletes any local CRDT lexicon (downloaded or local-only). Refuses FwData projects. Clears
     * `projectId`'s lexicon setting when it pointed at the deleted lexicon.
     */
    'lexicon.deleteDownloadedLexicon': (
      lexiconCode: string,
      projectId?: string,
    ) => Promise<SuccessHolder>;
    /**
     * Opens the browse view on one entry of the lexicon named, rather than of whichever lexicon the
     * project's setting holds by then — so an entry just written to one lexicon is never shown from
     * another. `projectId` scopes the browse tab, which a later entry of the same project reuses.
     */
    'lexicon.displayEntry': (
      projectId: string,
      lexiconCode: string,
      entryId: string,
    ) => Promise<SuccessHolder>;
    /**
     * Downloads a remote project (resolves once its initial sync finishes) and selects it for the
     * given project. `lexiconCode` is the remote project's code, without a kind.
     */
    'lexicon.downloadAndSelectLexicon': (
      projectId: string,
      authority: string,
      lexiconCode: string,
    ) => Promise<DownloadAndSelectResult>;
    'lexicon.findEntry': (webViewId: string, entry: string) => Promise<SuccessHolder>;
    'lexicon.findRelatedEntries': (webViewId: string, entry: string) => Promise<SuccessHolder>;
    /**
     * Local lexicons for the project the web view is bound to (resolved from its definition, never
     * prompting), filtered to that project's language when a real subset matches. `result.filtered`
     * reports whether that happened; `result.noMatch` is true when a language matched nothing.
     * `all` skips the filter. `keepCodes` are lexicons (kind and code) to keep regardless of
     * language (applied this session), on top of the project's current lexicon. A FieldWorks and an
     * FW Lite lexicon with the same code are two projects.
     */
    'lexicon.lexicons': (
      webViewId: string,
      all?: boolean,
      keepCodes?: string[],
    ) => Promise<LocalLexiconsResult | undefined>;
    'lexicon.login': (
      authority: string,
    ) => Promise<{ result?: LoginResult; servers?: AuthServerStatus[] }>;
    'lexicon.logout': (authority: string) => Promise<AuthServerStatus[] | undefined>;
    /**
     * Opens the lexicon selector on a project that has no lexicon. Refuses a project that already
     * has one: selection is sticky, so clear its `lexicon.lexiconCode` setting first.
     *
     * @returns Whether the selector opened, which is not whether a lexicon was chosen; a chosen
     *   lexicon lands in the project's `lexicon.lexiconCode` setting.
     */
    'lexicon.openSelector': (projectId: string) => Promise<SuccessHolder>;
    /** Remote (Lexbox server) CRDT projects the signed-in user can download. */
    'lexicon.remoteProjects': () => Promise<IProjectModel[] | undefined>;
    /**
     * Resolves a WebView's Paratext project, prompting with the project picker if it has none
     * (`projectId` is undefined if dismissed). Separate from the acting commands so their timeouts
     * don't run while the picker waits.
     */
    'lexicon.resolveProject': (
      webViewId: string,
    ) => Promise<{ projectId?: string; projectName?: string }>;
    /**
     * Sets the project's lexicon, replacing any existing one; rejects an unknown `lexiconCode`.
     * Other extensions should prefer `lexicon.openSelector`, which lets the user choose.
     */
    'lexicon.selectLexicon': (projectId: string, lexiconCode: string) => Promise<SuccessHolder>;
  }

  export interface ProjectSettingTypes {
    'lexicon.analysisLanguage': string;
    /** The lexicon's kind and code; see `IEntryService`. Only the code if an older version saved it. */
    'lexicon.lexiconCode': string;
  }

  export interface NetworkableObject {
    'lexicon.entryService': IEntryService;
  }

  export interface NetworkEvents {
    /**
     * Emitted when the user signs in to or out of a Lexbox server, when a session expires, and each
     * time FW Lite is connected to, since a change may have been missed. Tells the lexicon picker
     * to read `lexicon.authServers` again.
     */
    'lexicon.onAuthenticationChanged': undefined;
    /**
     * Emitted when entries of a lexicon change, so that what was read through
     * `lexicon.entryService` can be read again.
     */
    'lexicon.onEntriesChanged': LexiconEntriesChanged;
  }
}
