import type {IMultiString, IPartOfSpeech} from '$lib/dotnet-types';
import {UserProjectRole} from '$lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {randomId} from '$lib/utils';
import {foldText} from '$lib/utils/text-match';
import {useWritingSystemService, type WritingSystemService} from './writing-system-service.svelte';
import {type ProjectContext, useProjectContext} from '$project/project-context.svelte';
import {type ResourceReturn} from 'runed';
import {STANDARD_PARTS_OF_SPEECH} from './standard-parts-of-speech';

export type LabeledPartOfSpeech = IPartOfSpeech & { label: string };

const symbol = Symbol.for('fw-lite-pos');
export function usePartsOfSpeech(): PartOfSpeechService {
  const projectContext = useProjectContext();
  const writingSystemService = useWritingSystemService();
  return projectContext.getOrAdd(symbol, () => {
    return new PartOfSpeechService(projectContext, writingSystemService);
  });
}

function isSameName(a: string, b: string): boolean {
  return foldText(a.trim(), {matchDiacritics: true}) === foldText(b.trim(), {matchDiacritics: true});
}

function names(name: IMultiString | undefined): string[] {
  return Object.values(name ?? {}).filter(value => !!value);
}

function standardNames(id: string): string[] {
  return names(STANDARD_PARTS_OF_SPEECH.find(pos => pos.id === id)?.name);
}

export class PartOfSpeechService {
  constructor(private projectContext: ProjectContext, private writingSystemService: WritingSystemService) {
    this.#posResource = projectContext.apiResource([], api => api.getPartsOfSpeech());
  }

  #posResource: ResourceReturn<IPartOfSpeech[], unknown, true>;

  current: LabeledPartOfSpeech[] = $derived.by(() => this.#labelAndSort(this.#posResource.current));

  /** The standard parts of speech the project doesn't have, named in its analysis writing systems. */
  missingStandard: LabeledPartOfSpeech[] = $derived.by(() => {
    const missing = STANDARD_PARTS_OF_SPEECH
      .filter(({id}) => !this.current.some(pos => pos.id === id))
      .map(({id, name}): IPartOfSpeech => ({id, name: this.#toProjectName(name), predefined: true}))
      .filter(pos => !names(pos.name).some(name => this.findByName(name)));
    return this.#labelAndSort(missing);
  });

  /** Everyone shares the list and FW Lite can't merge or delete its items, so Editor Lite can't change it. */
  get canManage(): boolean {
    return !!this.projectContext.features.write && this.projectContext.projectData?.role !== UserProjectRole.EditorLite;
  }

  async refetch() {
    await this.#posResource.refetch();
    return this.current;
  }

  getLabel(pos: IPartOfSpeech): string {
    return this.writingSystemService.pickBestAlternative(pos.name, 'analysis');
  }

  /** Like {@link getLabel}, but for the copy inside a sense, which keeps the old name after a rename. */
  getCurrentLabel(pos: IPartOfSpeech): string {
    return this.current.find(({id}) => id === pos.id)?.label ?? this.getLabel(pos);
  }

  findByName(name: string, exceptId?: string): LabeledPartOfSpeech | undefined {
    return this.current.find(pos => pos.id !== exceptId && names(pos.name).some(other => isSameName(name, other)));
  }

  /** Whether a new item with this name would double one in the project or in the standard list. */
  isTaken(name: string): boolean {
    return !!this.findByName(name)
      || this.missingStandard.some(pos => standardNames(pos.id).some(other => isSameName(name, other)));
  }

  /**
   * The name that makes the part of speech match the search text, or undefined. Standard names count in every
   * language, and for renamed items too, so that "Connective" finds a project's "Conjunction".
   */
  matchingName(pos: LabeledPartOfSpeech, search: string): string | undefined {
    const needle = foldText(search.trim());
    if (!needle) return pos.label;
    return [pos.label, ...names(pos.name), ...standardNames(pos.id)].find(name => {
      const folded = foldText(name);
      // The other way round finds "Adverb" for "Adverbs"
      return folded.includes(needle) || (folded.length > 2 && needle.includes(folded));
    });
  }

  /** Adds the part of speech, or returns the one that has the same id or name by now, for example from a sync. */
  async add(pos: IPartOfSpeech): Promise<IPartOfSpeech> {
    await this.refetch();
    const existing = this.current.find(({id}) => id === pos.id)
      ?? names(pos.name).map(name => this.findByName(name)).find(found => !!found);
    if (existing) return existing;
    const created = await this.projectContext.api.createPartOfSpeech(pos);
    await this.refetch();
    return created;
  }

  addNamed(name: string): Promise<IPartOfSpeech> {
    const wsId = this.writingSystemService.analysisNoAudio[0].wsId;
    return this.add({id: randomId(), name: {[wsId]: name.trim()}, predefined: false});
  }

  /** A name that somebody else changed since `pos` stays. Resolves to the own ones that were not saved because of that. */
  async rename(pos: IPartOfSpeech, name: IMultiString): Promise<string[]> {
    await this.refetch();
    const current = this.current.find(({id}) => id === pos.id)?.name ?? pos.name;
    const saved = {...current};
    const notSaved: string[] = [];
    for (const wsId of Object.keys({...pos.name, ...name})) {
      if (name[wsId] === pos.name[wsId] || name[wsId] === current[wsId]) continue;
      if (current[wsId] !== pos.name[wsId]) notSaved.push(name[wsId] ?? '');
      else if (name[wsId]) saved[wsId] = name[wsId];
      else delete saved[wsId];
    }
    await this.projectContext.api.updatePartOfSpeech({...pos, name: current}, {...pos, name: saved});
    await this.refetch();
    return notSaved.filter(Boolean);
  }

  #labelAndSort(partsOfSpeech: IPartOfSpeech[]): LabeledPartOfSpeech[] {
    return partsOfSpeech
      .map(pos => ({...pos, label: this.getLabel(pos)}))
      .sort((a, b) => a.label.localeCompare(b.label));
  }

  #toProjectName(standardName: IMultiString): IMultiString {
    const writingSystems = this.writingSystemService.analysisNoAudio;
    const name: IMultiString = {};
    for (const {wsId} of writingSystems) {
      // Only a region may differ: en-fonipa or zh-Latn write the same language another way
      const value = standardName[wsId] ?? standardName[wsId.replace(/-[A-Z]{2}$/, '')];
      if (value) name[wsId] = value;
    }
    // A name in a writing system the project lacks wouldn't show anywhere
    if (!names(name).length && writingSystems.length) name[writingSystems[0].wsId] = standardName.en;
    return name;
  }
}
