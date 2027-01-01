<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import {Label} from '$lib/components/ui/label';
  import type {MorphTypeKind} from '$lib/dotnet-types';
  import {useProjectContext} from '$project/project-context.svelte';
  import {useWritingSystemService} from '$project/data';
  import {useMorphTypesService} from '$project/data/morph-types.svelte';
  import {findMorphType, stripMarkers} from '$project/data/morph-type-markers';
  import {PersistedState} from 'runed';
  import {onDestroy, onMount, untrack} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import type {AddedWord, AddedWords} from './added-words.svelte';
  import type {StoredWord} from './word-store';

  /** Word, Enter, meaning, Enter. */
  const {words, focusAtOnce}: {words: AddedWords; focusAtOnce: boolean} = $props();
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
  const known = $derived(words.known && {...words.known, meanings: words.known.entries.map(entry => writingSystems.glosses(entry)).filter(Boolean).join('; ')});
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

  /** A new word is saved before its meaning is typed. One that exists already waits for the meaning. */
  function enterWord() {
    const typed = draft.current.word.trim();
    if (!typed) return;
    if (resuming) return void resuming.then(enterWord);
    if (entered?.text !== typed || isGone(entered)) {
      words.known = undefined;
      keepUpWith(entered ? correct(entered, typed) : words.begin(...parts(typed)));
    }
    glossInput?.focus();
  }

  /** Removed, but the field still has it: then Enter adds it again */
  function isGone(word: AddedWord): boolean {
    return !word.existing && !words.words.includes(word);
  }

  function keepUpWith(word: AddedWord) {
    entered = word;
    draftEntered();
    void word.answer.then(async () => {
      if (entered !== word) return;
      draftEntered();
      if (word.existing?.length === 0) entered = undefined;
      // It becomes a word of its own under another id if somebody else filled in the one it was for
      await word.running;
      if (entered === word) draftEntered();
    });
  }

  /** What was removed isn't added again at the next start, and what was put back is the same word */
  function draftEntered() {
    if (entered) draft.current.added = words.words.includes(entered) ? textsOf(entered) : undefined;
  }
  $effect(() => {
    void words.words;
    untrack(draftEntered);
  });

  function textsOf({data}: AddedWord): StoredWord {
    return {...data, recording: undefined, photo: undefined, saved: undefined};
  }

  /** An emptied field starts another word. Otherwise the next text would replace the one that is saved already. */
  function forgetWhenEmptied() {
    if (draft.current.word) return;
    if (entered?.data.unchecked && !entered.data.saved && words.words.includes(entered)) words.setGloss(entered, ''); // no meaning comes any more
    entered = resuming = undefined;
    draft.current.added = undefined;
  }

  /** The word was changed before its meaning was entered */
  function correct(word: AddedWord, typed: string): AddedWord {
    const changed = parts(typed);
    const {data} = word;
    if (words.words.includes(word)) {
      const canChange = changed[1] === data.morphType || !!data.recording || !!data.photo;
      if (data.unchecked ? !data.saved : canChange) {
        words.change(word, ...changed);
        return word;
      }
      if (canChange) {
        words.setWord(word, ...changed);
        return word;
      }
      words.remove(word); // a saved stem can't become an affix
    }
    return words.begin(...changed);
  }

  function enterGloss() {
    if (!draft.current.word.trim()) return wordInput?.focus();
    if (resuming) return void resuming.then(enterGloss);
    enterWord();
    words.known = undefined;
    words.setGloss(entered!, draft.current.gloss.trim());
    entered = undefined;
    draft.current = {word: '', gloss: ''};
    wordInput?.focus(); // synchronous, so that a phone keeps its keyboard open
  }

  function addAnyway() {
    if (!known) return;
    words.setGloss(save(known.text), known.gloss);
    words.known = undefined;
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
        <span>{known.meanings ? $t`"${known.text}" (${known.meanings}) is already in the dictionary. This one was added too.` : $t`"${known.text}" is already in the dictionary. This one was added too.`}</span>
      {:else}
        <span>{known.meanings ? $t`"${known.text}" (${known.meanings}) is already in the dictionary.` : $t`"${known.text}" is already in the dictionary.`}</span>
        <Button variant="outline" size="sm" onclick={addAnyway}>{$t`Add anyway`}</Button>
      {/if}
    </div>
  {/if}
{/if}
