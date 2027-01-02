<script lang="ts">
  import SpecialLetterRow from '$lib/special-letters/SpecialLetterRow.svelte';
  import {SidebarTrigger} from '$lib/components/ui/sidebar';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import TurnOnAudioButton from '$lib/components/audio/TurnOnAudioButton.svelte';
  import * as Recorder from '$lib/components/audio/recorder';
  import {ACCEPTED_PICTURE_TYPES} from '$lib/entry-editor/field-editors/picture-formats';
  import {usePlatformFeaturesService} from '$lib/services/platform-features-service';
  import {useFeatures} from '$lib/services/feature-service';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useWritingSystemService} from '$project/data';
  import {cn} from '$lib/utils';
  import {t} from 'svelte-i18n-lingui';
  import {onDestroy} from 'svelte';
  import {useAddedWords, type AddedWord, type ListPrompt} from './added-words.svelte';
  import {MAX_SECONDS, VoiceRecorder} from './voice-recorder.svelte';
  import {prepareWordPhoto} from './word-photo';
  import TopicBar from './TopicBar.svelte';
  import TypedWord from './TypedWord.svelte';
  import WordCard from './WordCard.svelte';
  import {useWordList} from './word-list.svelte';
  import ExistingWords from './ExistingWords.svelte';
  import WordListBar from './WordListBar.svelte';
  import WordListDialog from './WordListDialog.svelte';
  import WordListPrompt from './WordListPrompt.svelte';

  const words = useAddedWords().current;
  const list = useWordList();
  const features = useFeatures();
  const platform = usePlatformFeaturesService();
  const writingSystems = useWritingSystemService();

  const canRecord = $derived(Recorder.recordingSupported && !!features.audio && !!writingSystems.recordingWs);
  let typing = $state(false);
  const showsTyping = $derived(typing || platform.features.hasHardwareKeyboard);

  const player = new Audio();
  let playing = $state(false);
  player.onended = player.onpause = () => (playing = false);
  let left = false;
  function play(word: AddedWord) {
    if (!word.soundUrl || left || document.hidden) return; // not into a phone call
    player.src = word.soundUrl;
    playing = true;
    player.play().catch(() => (playing = false));
  }

  let announcement = $state('');
  const recorder = new VoiceRecorder(words, (word) => {
    // Hearing it is the confirmation that needs no reading
    play(word);
    void announceSaved(word, $t`Recording saved`);
  });
  let preparingPhoto = $state(false);
  // What is being recorded or photographed belongs to what is on the screen now
  const busy = $derived(recorder.state !== 'idle' || preparingPhoto);
  // A recording that starts a new word isn't on the card yet
  const cardWord = $derived(busy && words.current?.soundUrl ? undefined : words.current);
  const needsSound = $derived(canRecord && !busy && !!words.current?.photoUrl && !words.current.soundUrl);

  async function announceSaved(word: AddedWord, saved: string) {
    await word.running;
    if (!busy) announcement = word.status === 'saved' ? saved : $t`Not saved`;
  }

  function toggleRecording() {
    player.pause(); // or it would be on the next recording
    announcement = '';
    recorder.toggle();
  }

  // Works as in the apps for voice messages too: hold it, speak, let go
  const HOLD_MS = 800;
  let pressedAt: number | undefined;
  function press(event: PointerEvent) {
    pressedAt = undefined;
    if (event.button || recorder.state !== 'idle') return;
    pressedAt = Date.now();
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    toggleRecording();
  }
  function letGo() {
    if (pressedAt && Date.now() - pressedAt >= HOLD_MS) recorder.stop();
  }
  function click() {
    if (!pressedAt) toggleRecording();
    pressedAt = undefined;
  }

  let fileInput = $state<HTMLInputElement>();
  let endChoosing = () => {};
  function chooseFile() {
    endChoosing(); // an older browser doesn't say that nothing was chosen
    void words.capture(() => new Promise<void>(resolve => (endChoosing = resolve)));
    fileInput?.click();
  }

  let openingCamera = $state(false);
  async function takePhoto() {
    if (!platform.features.supportsImageCapture) return chooseFile();
    openingCamera = true;
    const {prompt} = words; // the arrow can be pressed until the camera covers it
    try {
      await words.capture(async () => {
        const result = await platform.service.captureImage();
        if (result) await addPhoto(new File([await result.image.arrayBuffer()], result.fileName ?? 'photo.jpg', {type: result.contentType}), prompt);
      });
    } finally {
      openingCamera = false;
    }
  }

  async function addPhoto(file: File, prompt: ListPrompt | undefined) {
    let photo: File;
    preparingPhoto = true;
    try {
      photo = await prepareWordPhoto(file);
    } catch {
      AppNotification.display($t`This file can't be used as a photo`, {type: 'error'});
      return;
    } finally {
      preparingPhoto = false;
    }
    announcement = ''; // or a second photo isn't announced
    void announceSaved(words.addPhoto(photo, prompt), $t`Photo saved`);
  }

  let choosingList = $state(false);
  // Its language may have been taken out of the project
  const canResume = $derived(!!list.prompts.length && writingSystems.analysisNoAudio.some(({wsId}) => wsId === list.language));
  let typedWord = $state<TypedWord>();
  void list.visit();

  function leavePrompt(go: () => void) {
    typedWord?.enter();
    player.pause();
    go();
  }

  onDestroy(() => {
    left = true;
    endChoosing(); // nobody else would
    list.leave();
    player.pause();
    words.commitRemoval();
    words.known = undefined;
  });
</script>

<div class="flex h-full min-h-0 flex-col">
  <!-- While recording there is only one thing to press, and nothing while a photo is being prepared -->
  <header class="flex items-center gap-2 p-2" inert={busy}>
    <SidebarTrigger icon="i-mdi-menu" class="aspect-square shrink-0 p-0" />
    <h1 class="sr-only">{$t`Add words`}</h1>
    {#if list.open}
      <WordListBar {list} onOptions={() => leavePrompt(() => (choosingList = true))} onClose={() => leavePrompt(() => list.close())} />
    {:else}
      <TopicBar {words} />
      {#if list.loaded && !words.topic && writingSystems.analysisNoAudio.length}
        <Button variant="ghost" size="icon" class="ms-auto max-h-none max-w-none size-14 shrink-0" icon="i-mdi-format-list-numbered" iconProps={{class: 'size-8'}}
          title={$t`List of meanings`} onclick={() => canResume ? list.resume() : (choosingList = true)} />
      {/if}
    {/if}
  </header>

  {#if list.open}
    <WordListPrompt {list} inert={busy} onNext={() => leavePrompt(() => list.next())} onBack={() => leavePrompt(() => list.back())} />
  {/if}

  <div class="min-h-0 grow overflow-y-auto px-4" inert={busy}>
    <div class={cn('mx-auto flex max-w-xl flex-col gap-4 pb-4', list.open && 'pt-3')}>
      {#if list.open}
        <ExistingWords entries={list.existing} />
      {/if}
      {#if showsTyping && list.loaded && !list.open}
        <TypedWord {words} focusAtOnce={typing} />
      {:else if words.prompt}
        <!-- Also while it is hidden: the arrow saves what was typed before -->
        <div class={cn(!showsTyping && 'hidden')}>
          <TypedWord bind:this={typedWord} {words} prompt={words.prompt} focusAtOnce={typing} onEmptyEnter={() => list.answered && list.next()} />
        </div>
      {/if}

      {#if cardWord}
        <WordCard word={cardWord} {words} {playing} canEnd={!list.open} onPlay={() => playing ? player.pause() : play(cardWord)} />
      {:else if words.removed}
        <Button variant="secondary" size="icon" class="mx-auto max-h-none max-w-none size-20 rounded-full" icon="i-mdi-undo" iconProps={{class: 'size-10'}}
          title={$t`Put the word back`} onclick={() => words.putBack()} />
      {/if}

      <ul class="flex flex-wrap gap-2" aria-label={$t`Words you added`} data-testid="added-words">
        {#each words.words.filter(word => word !== cardWord && list.shows(word)) as word (word.id)}
          <li>
            <button type="button" class="bg-card flex h-16 min-w-16 items-center gap-2 rounded-lg border p-1 pe-3" data-status={word.status}
              aria-label={word.word || (word.soundUrl ? $t`Recorded word` : $t`Photo without a word`)}
              onclick={() => { words.current = word; play(word); }}>
              {#if word.photoUrl}<img src={word.photoUrl} alt="" class="size-14 rounded object-cover" />{/if}
              {#if word.soundUrl}<Icon icon="i-mdi-volume-high" class="ms-1 size-7" />{/if}
              {#if word.word}<span class="ms-1 text-lg" dir="auto">{word.word}</span>{/if}
              {#if word.status === 'failed'}<Icon icon="i-mdi-alert-circle" class="text-destructive size-6" />{/if}
            </button>
          </li>
        {/each}
      </ul>
    </div>
  </div>

  <SpecialLetterRow class="px-4" />
  <footer inert={preparingPhoto || !list.loaded} class={cn('flex flex-col items-center gap-2 border-t p-3 pb-5', list.open && list.atEnd && 'hidden')}>
    <div class="flex items-center justify-center gap-8">
      <Button variant="secondary" size="icon" class={cn('max-h-none max-w-none size-16 rounded-full', platform.features.hasHardwareKeyboard && 'invisible')}
        icon="i-mdi-keyboard" iconProps={{class: 'size-8'}} title={$t`Type a word`} aria-pressed={typing}
        disabled={busy} onclick={() => (typing = !typing)} />

      {#if canRecord}
        <div class="relative grid size-24 place-items-center">
          {#if recorder.state === 'recording'}
            <span class="bg-destructive/25 absolute inset-0 rounded-full" style:transform="scale({1.05 + recorder.level * 0.5})" aria-hidden="true"></span>
            <svg viewBox="0 0 100 100" class="absolute inset-0 -rotate-90" aria-hidden="true">
              <circle cx="50" cy="50" r="48" fill="none" stroke-width="4" class="stroke-destructive" pathLength="100"
                stroke-dasharray="{100 - recorder.seconds / MAX_SECONDS * 100} 100" />
            </svg>
          {:else if needsSound}
            <span class="bg-destructive/30 absolute inset-0 rounded-full motion-safe:animate-ping" aria-hidden="true"></span>
          {/if}
          <button type="button" onpointerdown={press} onpointerup={letGo} onclick={click} oncontextmenu={event => event.preventDefault()} aria-busy={recorder.state === 'starting'}
            aria-label={recorder.state === 'recording' ? $t`Stop recording` : $t`Record a word`}
            class={cn('relative grid size-20 touch-none place-items-center rounded-full text-white select-none', recorder.blocked ? 'bg-muted-foreground' : 'bg-destructive', recorder.state === 'starting' && 'opacity-60')}>
            <Icon icon={recorder.state === 'recording' ? 'i-mdi-stop' : recorder.blocked ? 'i-mdi-microphone-off' : 'i-mdi-microphone'} class="size-11" />
          </button>
        </div>
      {/if}

      <Button variant="secondary" size="icon" class="max-h-none max-w-none size-16 rounded-full" icon="i-mdi-camera" iconProps={{class: 'size-8'}}
        title={$t`Add a photo`} disabled={openingCamera || busy} onclick={() => takePhoto()} />
    </div>
    {#if recorder.blocked}
      <p class="text-muted-foreground text-center text-sm">{$t`FieldWorks Lite can't use the microphone. Allow it in the settings of your device or browser.`}</p>
    {:else if Recorder.recordingSupported && !writingSystems.recordingWs}
      <TurnOnAudioButton />
    {/if}
    <p class="sr-only" role="status">{announcement}</p>
  </footer>
  <input bind:this={fileInput} type="file" accept={ACCEPTED_PICTURE_TYPES} capture="environment" class="hidden" data-testid="photo-file"
    onchange={({currentTarget}) => { const file = currentTarget.files?.[0]; currentTarget.value = ''; if (file) void words.capture(() => addPhoto(file, words.prompt)); endChoosing(); }}
    oncancel={() => endChoosing()} />
</div>

{#if choosingList}
  <WordListDialog {list} bind:open={choosingList} onClosed={() => typedWord?.focus()} />
{/if}
