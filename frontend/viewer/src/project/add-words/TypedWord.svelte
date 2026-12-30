<script lang="ts">
  import {lettersAttribute} from '$lib/special-letters/special-letters-service.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import {Label} from '$lib/components/ui/label';
  import {SortField, type IEntry, type MorphTypeKind} from '$lib/dotnet-types';
  import {classifyDuplicateCheckResults, getDuplicateCheckQueries, normalizeForExactCompare} from '$lib/entry-editor/duplicate-check/duplicate-check';
  import {logError} from '$lib/errors/global-errors';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {useWritingSystemService} from '$project/data';
  import {useMorphTypesService} from '$project/data/morph-types.svelte';
  import {findMorphType, stripMarkers} from '$project/data/morph-type-markers';
  import {untrack} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {unlessConnectionLost} from '$lib/services/backend-connection';
  import type {AddedWord, AddedWords, ListPrompt} from './added-words.svelte';
  import {EMPTY_DRAFT, readDraft, storeDraft, takeOverDraft, type Draft} from './word-draft';
  import type {StoredWord} from './word-store';

  interface Props {
    words: AddedWords;
    focusAtOnce: boolean;
    /** The meaning from a word list. Then only the word is typed. */
    prompt?: ListPrompt;
    /** Enter in the empty field */
    onEmptyEnter?: () => void;
  }

  /** Word, Enter, meaning, Enter. */
  const {words, focusAtOnce, prompt, onEmptyEnter}: Props = $props();
  const api = useMiniLcmApi();
  const writingSystems = useWritingSystemService();
  const morphTypes = useMorphTypesService();
  const wordWs = $derived(writingSystems.vernacularNoAudio[0]);
  const glossWs = $derived(writingSystems.analysisNoAudio[0]);

  // In a list, half-typed text waits with its meaning, because the place can move without this field knowing:
  // another window moves it too, and it counts after a reload
  const place = $derived([words.project, ...(prompt ? [prompt.language, prompt.gloss] : [])].join(':'));
  let draft = $derived(readDraft(words, place));

  function setDraft(changes: Partial<Draft>) {
    draft = {...draft, ...changes};
    storeDraft(words, place, draft);
  }

  let wordInput = $state<HTMLElement | null>(null);
  let glossInput = $state<HTMLElement | null>(null);
  let known = $state.raw<{word: string; gloss: string; meanings: string; prompt?: ListPrompt}>();
  $effect(() => {
    if (!wordInput || !(focusAtOnce || matchMedia('(pointer: fine)').matches)) return;
    // Hidden while the project loads, and then it can't take the focus
    const observer = new ResizeObserver(() => {
      if (!wordInput?.checkVisibility()) return;
      observer.disconnect();
      wordInput.focus();
    });
    observer.observe(wordInput);
    return () => observer.disconnect();
  });

  interface Looked {typed: string; existing: IEntry[]; added?: AddedWord}
  let looked: Promise<Looked> | undefined;
  let lookedFor = '';
  let answered = false;
  let finishing: Promise<void> | undefined;
  $effect(() => {
    const here = place;
    let left = false;
    untrack(() => {
      if (draft.word || draft.gloss) return resumeDraft();
      void takeOverDraft(words, here, () => !left && !draft.word && !draft.gloss, (found) => {
        setDraft(found);
        resumeDraft();
      }).catch(logError);
    });
    return () => (left = true);
  });

  function resumeDraft() {
    if (!draft.added) return;
    const typed = lookedFor = draft.added.marked ?? draft.added.word ?? '';
    looked = words.resume(draft.added).catch(logError)
      .then(added => ({typed, existing: [], added: added ?? undefined}));
    const mine = looked;
    void mine.then(({added}) => {
      if (!added && looked === mine) forgetAdded();
    });
  }

  function save(typed: string, about?: ListPrompt): AddedWord {
    return words.addText(about, ...parts(typed));
  }

  function parts(typed: string): [word: string, morphType?: MorphTypeKind, marked?: string] {
    const match = findMorphType(typed, morphTypes.current);
    return match.valid ? [stripMarkers(typed, match), match.kind, typed] : [typed];
  }

  /** A new word is saved before its meaning is typed. One that exists already waits for the meaning. */
  async function look(typed: string): Promise<Looked> {
    const about = prompt; // the next one may be there when this has an answer
    if (words.waitsForText) return {typed, existing: [], added: save(typed, about)};
    // The same word may just have been typed
    await finishing;
    for (const {word, running} of words.words) if (word === typed) await running;
    let existing: IEntry[] = [];
    try {
      const queries = getDuplicateCheckQueries({lexemeForm: {[wordWs.wsId]: typed}, citationForm: {}}, undefined, writingSystems);
      existing = classifyDuplicateCheckResults(await unlessConnectionLost(() => api.searchEntries(typed, {
        offset: 0, count: 50, order: {field: SortField.SearchRelevance, writingSystem: wordWs.wsId, ascending: true},
      })), queries, writingSystems)
        .filter(({kind}) => kind === 'same-word').map(({entry}) => entry);
    } catch (error) {
      logError(error); // better a word twice than not at all
    }
    return existing.length ? {typed, existing} : {typed, existing, added: save(typed, about)};
  }

  function enterWord() {
    const typed = draft.word.trim();
    if (!typed) return;
    if (lookedFor !== typed) {
      known = undefined;
      const before = looked;
      looked = before ? before.then(({added}) => correct(added, typed)) : look(typed);
      lookedFor = typed;
      const mine = looked;
      answered = false;
      void mine.then(({added}) => {
        if (looked !== mine) return;
        answered = true;
        setDraft({added: added && textsOf(added)});
      });
    }
    glossInput?.focus();
  }

  function textsOf({data}: AddedWord): StoredWord {
    return {...data, recording: undefined, photo: undefined, saved: undefined};
  }

  /** An emptied field starts another word. Otherwise the next text would replace the one that is saved already. */
  function setWord(word: string) {
    setDraft({word});
    if (!word) forgetAdded();
  }

  function forgetAdded() {
    looked = undefined;
    lookedFor = '';
    setDraft({added: undefined});
  }

  /** The word was changed before its meaning was entered */
  function correct(added: AddedWord | undefined, typed: string): Looked | Promise<Looked> {
    if (!added || !words.words.includes(added)) return look(typed);
    const [word, kind, marked] = parts(typed);
    const {data} = added;
    if (kind !== data.morphType && !data.recording && !data.photo) {
      words.remove(added); // a saved stem can't become an affix
      return look(typed);
    }
    words.setWord(added, word, kind, marked);
    return {typed, existing: [], added};
  }

  function enterGloss() {
    const about = prompt;
    const gloss = about?.gloss ?? draft.gloss.trim();
    if (!draft.word.trim()) return wordInput?.focus();
    enterWord();
    const result = looked!;
    const letGo = answered ? undefined : words.hold(about, gloss, ...parts(lookedFor));
    looked = undefined;
    lookedFor = '';
    draft = EMPTY_DRAFT;
    wordInput?.focus(); // synchronous, so that a phone keeps its keyboard open
    finishing = result.then((answer) => finish(answer, gloss, about)).catch(logError).finally(letGo);
    // The app can be closed right now, so the text stays stored until the word is
    const here = place;
    void (letGo ? Promise.resolve() : finishing).then(() => words.stored)
      .then(() => storeDraft(words, here, here === place ? draft : EMPTY_DRAFT));
  }

  function finish({typed, existing, added}: Looked, gloss: string, about?: ListPrompt): void {
    // Removed before its meaning was there
    if (added ? !words.words.includes(added) : !existing.length) added = save(typed, about);
    if (added) {
      if (gloss && !about) words.setGloss(added, gloss);
      return;
    }
    const same = existing.flatMap(({senses}) => senses)
      .find(sense => normalizeForExactCompare(sense.gloss[about?.language ?? glossWs.wsId]).toLowerCase() === normalizeForExactCompare(gloss).toLowerCase());
    if (gloss && !same) {
      add(typed, gloss, about);
      return;
    }
    known = {word: typed, gloss, meanings: existing.map(entry => writingSystems.glosses(entry)).filter(Boolean).join('; '), prompt: about};
    const topic = words.topic;
    if (!about && gloss && same && topic && !same.semanticDomains.some(({id}) => id === topic.id)) void api.addSemanticDomainToSense(same.id, topic);
  }

  function add(typed: string, gloss: string, about?: ListPrompt) {
    const added = save(typed, about);
    if (gloss && !about) words.setGloss(added, gloss);
  }

  /** Call before the prompt changes: text without an Enter would get the next one's meaning. */
  export function enter() {
    if (draft.word.trim()) enterGloss();
  }

  export function focus() {
    wordInput?.focus();
  }

  function addAnyway() {
    if (!known) return;
    add(known.word, known.gloss, known.prompt);
    known = undefined;
    wordInput?.focus();
  }

  function onkeydown(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229) return;
    event.preventDefault();
    if (prompt && !draft.word.trim()) onEmptyEnter?.();
    else if (event.currentTarget === wordInput && !prompt) enterWord();
    else enterGloss();
  }
</script>

{#if wordWs && glossWs}
  <div class={['grid gap-3 items-end', prompt ? 'grid-cols-[1fr_auto]' : 'sm:grid-cols-[1fr_1fr_auto]']}>
    <div class="flex flex-col gap-1">
      <Label for="add-word">{$t`Word`} <span class="text-muted-foreground font-normal">{wordWs.name}</span></Label>
      <Input id="add-word" {...lettersAttribute(wordWs, false)} bind:ref={wordInput} bind:value={() => draft.word, setWord} {onkeydown} enterkeyhint={prompt ? 'done' : 'next'} dir="auto" lang={wordWs.wsId}
        autocapitalize="off" autocorrect="off" autocomplete="off" spellcheck={false} class="h-12 text-lg md:text-lg" />
    </div>
    {#if !prompt}
      <div class="flex flex-col gap-1">
        <Label for="add-gloss">{$t`Meaning`} <span class="text-muted-foreground font-normal">{glossWs.name}</span></Label>
        <Input id="add-gloss" bind:ref={glossInput} bind:value={() => draft.gloss, gloss => setDraft({gloss})} {onkeydown} enterkeyhint="done" dir="auto" lang={glossWs.wsId}
          autocapitalize="off" autocomplete="off" class="h-12 text-lg md:text-lg" />
      </div>
    {/if}
    <Button class="h-12" icon="i-mdi-plus" title={$t`Add this word`} size="icon" onclick={enterGloss} />
  </div>
  {#if known}
    <div class="flex flex-wrap items-center gap-2" role="status">
      <span>{known.meanings ? $t`"${known.word}" (${known.meanings}) is already in the dictionary.` : $t`"${known.word}" is already in the dictionary.`}</span>
      <Button variant="outline" size="sm" onclick={addAnyway}>{$t`Add anyway`}</Button>
    </div>
  {/if}
{/if}
