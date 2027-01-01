<script lang="ts">
  import {lettersAttribute} from '$lib/special-letters/special-letters-service.svelte';
  import {Button} from '$lib/components/ui/button';
  import {Input} from '$lib/components/ui/input';
  import {Label} from '$lib/components/ui/label';
  import type {MorphTypeKind} from '$lib/dotnet-types';
  import {logError} from '$lib/errors/global-errors';
  import {useWritingSystemService} from '$project/data';
  import {useMorphTypesService} from '$project/data/morph-types.svelte';
  import {findMorphType, stripMarkers} from '$project/data/morph-type-markers';
  import {untrack} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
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
  const known = $derived(words.known && {...words.known, meanings: words.known.entries.map(entry => writingSystems.glosses(entry)).filter(Boolean).join('; ')});
  $effect(() => {
    if (!wordInput || !(focusAtOnce || matchMedia('(pointer: fine)').matches)) return;
    // Hidden while the project loads, and then it can't take the focus
    const observer = new ResizeObserver(() => {
      if (!wordInput?.checkVisibility()) return;
      observer.disconnect();
      // On a slow device somebody can be in the other field by now
      if (document.activeElement !== glossInput) wordInput.focus();
    });
    observer.observe(wordInput);
    return () => observer.disconnect();
  });

  /** The word that the field is about, once its text was entered */
  let entered: AddedWord | undefined;
  let resuming: Promise<unknown> | undefined;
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
    return () => {
      left = true;
      // What was removed isn't added again when the page is opened the next time
      if (entered && !words.words.includes(entered)) storeDraft(words, here, {...readDraft(words, here), added: undefined});
      entered = resuming = undefined;
    };
  });

  function resumeDraft() {
    if (!draft.added) return;
    const mine = resuming = words.resume(draft.added).then((word) => {
      if (resuming !== mine) return;
      resuming = undefined;
      keepUpWith(word);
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
  function enterWord() {
    const typed = draft.word.trim();
    if (!typed) return;
    if (resuming) return void resuming.then(enterWord);
    if (entered?.text !== typed || isGone(entered)) {
      words.known = undefined;
      keepUpWith(entered ? correct(entered, typed) : words.begin(prompt, ...parts(typed)));
    }
    glossInput?.focus();
  }

  /** Removed, but the field still has it: then Enter adds it again */
  function isGone(word: AddedWord): boolean {
    return !word.existing && !words.words.includes(word);
  }

  function keepUpWith(word: AddedWord) {
    entered = word;
    setDraft({added: textsOf(word)});
    void word.answer.then(async () => {
      if (entered !== word) return;
      setDraft({added: word.existing ? undefined : textsOf(word)});
      if (word.existing?.length === 0) entered = undefined;
      // It becomes a word of its own under another id if somebody else filled in the one it was for
      await word.running;
      if (entered === word && !word.existing) setDraft({added: textsOf(word)});
    });
  }

  function textsOf({data}: AddedWord): StoredWord {
    return {...data, recording: undefined, photo: undefined, saved: undefined};
  }

  /** An emptied field starts another word. Otherwise the next text would replace the one that is saved already. */
  function setWord(word: string) {
    setDraft({word});
    if (word) return;
    if (entered?.data.unchecked && !entered.data.saved && words.words.includes(entered)) words.setGloss(entered, ''); // no meaning comes any more
    entered = resuming = undefined;
    setDraft({added: undefined});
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
    return words.begin(prompt, ...changed);
  }

  function enterGloss() {
    const about = prompt;
    if (!draft.word.trim()) return wordInput?.focus();
    if (resuming) return void resuming.then(enterGloss);
    enterWord();
    words.known = undefined;
    words.setGloss(entered!, about ? '' : draft.gloss.trim());
    entered = undefined;
    draft = EMPTY_DRAFT;
    wordInput?.focus(); // synchronous, so that a phone keeps its keyboard open
    // The app can be closed right now, so the text stays stored until the word is
    const here = place;
    void words.stored.then(() => storeDraft(words, here, here === place ? draft : EMPTY_DRAFT));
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
    words.setGloss(save(known.text, known.prompt), known.prompt ? '' : known.gloss);
    words.known = undefined;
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
      {#if known.added}
        <span>{known.meanings ? $t`"${known.text}" (${known.meanings}) is already in the dictionary. This one was added too.` : $t`"${known.text}" is already in the dictionary. This one was added too.`}</span>
      {:else}
        <span>{known.meanings ? $t`"${known.text}" (${known.meanings}) is already in the dictionary.` : $t`"${known.text}" is already in the dictionary.`}</span>
        <Button variant="outline" size="sm" onclick={addAnyway}>{$t`Add anyway`}</Button>
      {/if}
    </div>
  {/if}
{/if}
