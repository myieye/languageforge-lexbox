<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import {Label} from '$lib/components/ui/label';
  import {SortField, type IEntry, type MorphTypeKind} from '$lib/dotnet-types';
  import {classifyDuplicateCheckResults, getDuplicateCheckQueries} from '$lib/entry-editor/duplicate-check/duplicate-check';
  import {useMiniLcmApi} from '$lib/services/service-provider';
  import {useProjectContext} from '$project/project-context.svelte';
  import {useWritingSystemService} from '$project/data';
  import {useMorphTypesService} from '$project/data/morph-types.svelte';
  import {findMorphType, stripMarkers} from '$project/data/morph-type-markers';
  import {PersistedState} from 'runed';
  import {onDestroy, onMount} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {unlessConnectionLost} from '$lib/services/backend-connection';
  import type {AddedWord, AddedWords} from './added-words.svelte';
  import type {StoredWord} from './word-store';

  /** Word, Enter, meaning, Enter. */
  const {words, focusAtOnce}: {words: AddedWords; focusAtOnce: boolean} = $props();
  const api = useMiniLcmApi();
  const project = useProjectContext();
  const writingSystems = useWritingSystemService();
  const morphTypes = useMorphTypesService();
  const wordWs = $derived(writingSystems.vernacularNoAudio[0]);
  const glossWs = $derived(writingSystems.analysisNoAudio[0]);

  // Not a session draft: half-typed text also survives closing the app
  const draft = new PersistedState<{word: string; gloss: string; added?: StoredWord}>(
    `add-words-draft:${project.projectType}:${project.projectCode}`, {word: '', gloss: ''}, {syncTabs: false});
  let wordInput = $state<HTMLElement | null>(null);
  let glossInput = $state<HTMLElement | null>(null);
  let known = $state.raw<{word: string; gloss: string; meanings: string; added: boolean}>();
  onMount(() => {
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

  /** The word that the field is about, once its text was entered */
  let entered: AddedWord | undefined;
  let resuming: Promise<unknown> | undefined;
  onDestroy(() => (entered = resuming = undefined));
  resumeDraft();

  function resumeDraft() {
    if (!draft.current.added) return;
    const mine = resuming = words.resume($state.snapshot(draft.current.added)).then((word) => {
      if (resuming !== mine) return;
      resuming = undefined;
      keepUpWith(word);
    });
  }

  function save(typed: string): AddedWord {
    return words.addText(...parts(typed));
  }

  function parts(typed: string): [word: string, morphType?: MorphTypeKind, marked?: string] {
    const match = findMorphType(typed, morphTypes.current);
    return match.valid ? [stripMarkers(typed, match), match.kind, typed] : [typed];
  }

  async function findSame(typed: string): Promise<IEntry[]> {
    const queries = getDuplicateCheckQueries({lexemeForm: {[wordWs.wsId]: typed}, citationForm: {}}, undefined, writingSystems);
    const found = await unlessConnectionLost(() => api.searchEntries(typed, {
      offset: 0, count: 50, order: {field: SortField.SearchRelevance, writingSystem: wordWs.wsId, ascending: true},
    }));
    return classifyDuplicateCheckResults(found, queries, writingSystems).filter(({kind}) => kind === 'same-word').map(({entry}) => entry);
  }

  /** A new word is saved before its meaning is typed. One that exists already waits for the meaning. */
  function enterWord() {
    const typed = draft.current.word.trim();
    if (!typed) return;
    if (resuming) return void resuming.then(enterWord);
    if (entered?.text !== typed) {
      known = undefined;
      keepUpWith(entered ? correct(entered, typed) : words.begin(() => findSame(typed), ...parts(typed)));
    }
    glossInput?.focus();
  }

  function keepUpWith(word: AddedWord) {
    entered = word;
    draft.current.added = textsOf(word);
    void word.answer.then(() => {
      if (entered !== word) return;
      if (word.existing) draft.current.added = undefined;
      if (word.existing?.length === 0) entered = undefined;
    });
  }

  function textsOf({data}: AddedWord): StoredWord {
    return {...data, recording: undefined, photo: undefined, saved: undefined};
  }

  /** An emptied field starts another word. Otherwise the next text would replace the one that is saved already. */
  function forgetWhenEmptied() {
    if (draft.current.word) return;
    if (entered?.unconfirmed && !entered.data.saved && words.words.includes(entered)) words.setGloss(entered, ''); // the field doesn't keep it any more
    entered = resuming = undefined;
    draft.current.added = undefined;
  }

  /** The word was changed before its meaning was entered */
  function correct(word: AddedWord, typed: string): AddedWord {
    const changed = parts(typed);
    const {data} = word;
    if (words.words.includes(word)) {
      const canChange = changed[1] === data.morphType || !!data.recording || !!data.photo;
      if (word.unconfirmed ? !data.saved : canChange) {
        words.change(word, () => findSame(typed), ...changed);
        return word;
      }
      if (canChange) {
        words.setWord(word, ...changed);
        return word;
      }
      words.remove(word); // a saved stem can't become an affix
    }
    return words.begin(() => findSame(typed), ...changed);
  }

  function enterGloss() {
    if (!draft.current.word.trim()) return wordInput?.focus();
    if (resuming) return void resuming.then(enterGloss);
    enterWord();
    const typed = draft.current.word.trim();
    const gloss = draft.current.gloss.trim();
    let word = entered!;
    if (word.existing && !tellKnown(word, typed, gloss) || !word.existing && !words.words.includes(word)) {
      word = save(typed); // it has another meaning, or was removed before its meaning was there
    }
    if (!word.existing) {
      words.setGloss(word, gloss);
      void word.answer.then(() => tellKnown(word, typed, gloss));
    }
    entered = undefined;
    draft.current = {word: '', gloss: ''};
    wordInput?.focus(); // synchronous, so that a phone keeps its keyboard open
  }

  /** False if the dictionary doesn't have it with this meaning */
  function tellKnown({existing, twins, data: {topic}}: AddedWord, typed: string, gloss: string): boolean {
    const found = existing ?? twins;
    if (!found.length) return false;
    const [same] = gloss ? words.sensesWith(found, gloss) : [];
    if (gloss && !same) return false;
    known = {word: typed, gloss, meanings: found.map(entry => writingSystems.glosses(entry)).filter(Boolean).join('; '), added: !existing};
    if (existing && same && topic && !same.semanticDomains.some(({id}) => id === topic.id)) void api.addSemanticDomainToSense(same.id, topic);
    return true;
  }

  function addAnyway() {
    if (!known) return;
    words.setGloss(save(known.word), known.gloss);
    known = undefined;
    wordInput?.focus();
  }

  function onkeydown(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.isComposing || event.keyCode === 229) return;
    event.preventDefault();
    if (event.currentTarget === wordInput) enterWord();
    else enterGloss();
  }
</script>

{#if wordWs && glossWs}
  <div class="grid gap-3 sm:grid-cols-[1fr_1fr_auto] sm:items-end">
    <div class="flex flex-col gap-1">
      <Label for="add-word">{$t`Word`} <span class="text-muted-foreground font-normal">{wordWs.name}</span></Label>
      <Input id="add-word" bind:ref={wordInput} bind:value={draft.current.word} {onkeydown} oninput={forgetWhenEmptied} enterkeyhint="next" dir="auto" lang={wordWs.wsId}
        autocapitalize="off" autocorrect="off" autocomplete="off" spellcheck={false} class="h-12 text-lg md:text-lg" />
    </div>
    <div class="flex flex-col gap-1">
      <Label for="add-gloss">{$t`Meaning`} <span class="text-muted-foreground font-normal">{glossWs.name}</span></Label>
      <Input id="add-gloss" bind:ref={glossInput} bind:value={draft.current.gloss} {onkeydown} enterkeyhint="done" dir="auto" lang={glossWs.wsId}
        autocapitalize="off" autocomplete="off" class="h-12 text-lg md:text-lg" />
    </div>
    <Button class="h-12" icon="i-mdi-plus" title={$t`Add this word`} size="icon" onclick={enterGloss} />
  </div>
  {#if known}
    <div class="flex flex-wrap items-center gap-2" role="status">
      {#if known.added}
        <span>{known.meanings ? $t`"${known.word}" (${known.meanings}) is already in the dictionary. This one was added too.` : $t`"${known.word}" is already in the dictionary. This one was added too.`}</span>
      {:else}
        <span>{known.meanings ? $t`"${known.word}" (${known.meanings}) is already in the dictionary.` : $t`"${known.word}" is already in the dictionary.`}</span>
        <Button variant="outline" size="sm" onclick={addAnyway}>{$t`Add anyway`}</Button>
      {/if}
    </div>
  {/if}
{/if}
