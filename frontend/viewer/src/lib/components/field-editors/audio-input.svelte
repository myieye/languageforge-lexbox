<script lang="ts" module>
  import {createSubscriber} from 'svelte/reactivity';
  import {on} from 'svelte/events';

  class AudioRuned {
    #currentTimeSub = createSubscriber((update) => on(this.audio, 'timeupdate', update));
    #durationSub = createSubscriber((update) => on(this.audio, 'durationchange', update));

    constructor(private audio: HTMLAudioElement) {}

    get currentTime() {
      this.#currentTimeSub();
      return this.audio.currentTime;
    }

    set currentTime(value) {
      this.audio.currentTime = value;
    }

    get duration() {
      this.#durationSub();
      let duration = this.audio.duration;
      //avoids bug: https://github.com/huntabyte/bits-ui/issues/1663
      if (duration === Infinity) duration = NaN;
      return duration;
    }
  }

  const zeroDuration = $derived(
    formatDuration({seconds: 0}, 'milliseconds', {
      hoursDisplay: 'auto',
      minutesDisplay: 'auto',
      style: 'digital',
      secondsDisplay: 'always',
      fractionalDigits: 2,
    }),
  );

  function isNotFoundAudioId(audioId: string) {
    return audioId === 'sil-media://not-found/00000000-0000-0000-0000-000000000000';
  }

  const missingDuration = $derived(zeroDuration.replaceAll('0', '‒')); // <=  this "figure dash" is supposed to be the dash closest to the width of a number
  export const LOADER_ERROR_HANDLED = Symbol();

  /**
   * For the row of a text input that is followed by a compact AudioInput. That puts its buttons in the grid cell
   * of the text (below the label in a narrow editor, beside it in a wide one), and the text stops before them.
   * `pr`, not `pe`: a right-to-left text has them at its start.
   */
  export const rowWithAudioClass = [
    '[&>:is(input,div:has(.ProseMirror))]:row-start-2 @lg/editor:[&>:is(input,div:has(.ProseMirror))]:row-start-1',
    '[&>:is(input,div:has(.ProseMirror))]:col-start-1 @lg/editor:[&>:is(input,div:has(.ProseMirror))]:col-start-2',
    '[&:has(>[data-audio-buttons="1"])_:is(input,.ProseMirror)]:pr-11',
    '[&:has(>[data-audio-buttons="2"])_:is(input,.ProseMirror)]:pr-19',
  ].join(' ');
</script>

<script lang="ts">
  import {onDestroy} from 'svelte';
  import {useEventListener, watch} from 'runed';
  import {useProjectContext} from '$project/project-context.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {Button} from '$lib/components/ui/button';
  import {Slider} from '$lib/components/ui/slider';
  import {formatDuration, normalizeDuration} from '$lib/components/ui/format';
  import {t} from 'svelte-i18n-lingui';
  import {ReadFileResult} from '$lib/dotnet-types/generated-types/MiniLcm/Media/ReadFileResult';
  import {guessMimeType} from '$lib/media-manager/media-file-utils';
  import {createMediaUrl} from '$lib/components/audio/media-url';
  import {saveFile} from '$lib/utils/save-file';
  import * as ResponsiveMenu from '$lib/components/responsive-menu';
  import {tryUseFieldBody} from '$lib/components/editor/field/field-root.svelte';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import ReadonlyField from './readonly-field.svelte';
  import {cn} from '$lib/utils';

  let {
    loader = defaultLoader,
    audioId = $bindable(),
    onchange = () => {},
    readonly = false,
    onrecord = () => {},
    compact = false,
    wsLabel = undefined,
    shared = false,
  }: {
    loader?: (
      audioId: string,
    ) => Promise<{stream: ReadableStream; filename: string} | undefined | typeof LOADER_ERROR_HANDLED>;
    audioId: string | undefined;
    onchange?: (audioId: string | undefined) => void;
    readonly?: boolean;
    /** Opens the recording dialog. The field owns that, so an unsaved recording outlives this control. */
    onrecord?: (getFocusTarget: () => HTMLElement | null) => void;
    /** Only buttons, for the end of a text input */
    compact?: boolean;
    wsLabel?: string;
    /** One recording for several texts, which wsLabel names */
    shared?: boolean;
  } = $props();
  watch(
    () => audioId,
    () => (loadedAudioId = undefined),
  );
  const projectContext = useProjectContext();
  const api = $derived(projectContext?.maybeApi);
  const supportsAudio = $derived(projectContext?.features.audio);
  const fieldProps = tryUseFieldBody();

  async function defaultLoader(audioId: string) {
    if (!api) throw new Error('No api, unable to load audio');
    const file = await api.getFileStream(audioId, true);
    if (!file.stream) {
      switch (file.result) {
        case ReadFileResult.NotFound:
          AppNotification.display($t`File not found`, {type: 'warning', timeout: 'long'});
          break;
        case ReadFileResult.Offline:
          AppNotification.display($t`Offline, unable to download`, {type: 'warning', timeout: 'long'});
          break;
        case ReadFileResult.NotLoggedIn:
          AppNotification.display($t`Not logged in, unable to download`, {type: 'warning', timeout: 'long'});
          break;
        default:
          AppNotification.error($t`Unknown error ${file.errorMessage ?? file.result}`);
          break;
      }

      return LOADER_ERROR_HANDLED;
    }
    return {stream: await file.stream.stream(), filename: file.fileName ?? ''};
  }

  async function load(): Promise<boolean | undefined> {
    const id = audioId;
    if (!audio || loadedAudioId === id || !id) return !!id;
    playerState = 'loading';
    try {
      const result = await loader(id);
      if (result === LOADER_ERROR_HANDLED) return false;
      if (!result) {
        AppNotification.error(`Failed to load audio ${id}`);
        return;
      }
      // Response(stream).blob() drops Content-Type, and WebKit refuses to play an untyped blob (NotSupportedError)
      const headers = result.filename ? {'Content-Type': guessMimeType(result.filename)} : undefined;
      let blob = await new Response(result.stream, {headers}).blob();
      const url = await createMediaUrl(blob);
      if (!audio) {
        URL.revokeObjectURL(url);
        return false;
      }
      if (audioId !== id) {
        // Replaced or removed meanwhile. The old recording must not play as the new one
        URL.revokeObjectURL(url);
        return await load();
      }
      if (audio.src) URL.revokeObjectURL(audio.src);
      loadedAudioId = undefined;
      audio.src = url;
      loadedBlob = blob;
      filename = result.filename;
      loadedAudioId = id;
      return true;
    } finally {
      // some general resetting
      playerState = 'paused';
      sliderValue = 0;
      isDragging = false;
    }
  }

  async function play() {
    if (!(await load()) || !audio) return;

    // The only known error is the one referenced by audioHasKnownFlacSeekError()
    // So, all error handling is currently designed around that
    // but why not just try to generalize to all errors
    if (audio.error) {
      // We land here if the user drags the slider to a "bad position" while the audio is explicitly paused.
      console.log('Audio error. Trying to recover by reloading to beginning');
      audio.load();
    }

    try {
      await audio.play();
    } catch {
      // We land here if the user drags the slider to a "bad position" while the audio is only implicitly paused via dragging.
      // The "bad seek" is applied on mouse release and hasn't had time to trigger an error before we call audio.play().
      console.log('Error playing audio. Trying to recover by reloading and playing from beginning');
      audio.load();
      await audio.play();
    }
    playerState = 'playing';
  }

  function pause() {
    audio?.pause();
    playerState = 'paused';
  }

  async function togglePlay() {
    if (playerState === 'playing') pause();
    else await play();
  }

  let sliderValue = $state(0);
  let pausedViaDragging = $state(false);
  let lastEmittedSliderValue = $state(0);
  let isDragging = $state(false);
  async function onDraggingChange(dragging: boolean) {
    isDragging = dragging;
    if (dragging) {
      if (playing) {
        pause();
        pausedViaDragging = true;
        sliderValue = lastEmittedSliderValue;
      }
    } else if (pausedViaDragging) {
      try {
        if (audioRuned) audioRuned.currentTime = sliderValue;
        await play();
      } finally {
        pausedViaDragging = false;
      }
    }
  }

  watch(
    () => audioRuned?.currentTime,
    () => {
      if (!audioRuned) return;
      if (!playing) {
        // not writing to the state is the only way to not override the slider's value at the begining of a drag i.e. when simply clicking
        // because it doesn't emit a value before we just stomp on it again
        return;
      }
      sliderValue = audioRuned.currentTime;
    },
  );

  let loadedAudioId = $state<string>();
  let filename = $state('');
  let loadedBlob: Blob | undefined;
  let audio = $state<HTMLAudioElement>();
  let audioRuned = $derived(audio ? new AudioRuned(audio) : null);
  // Without audio while one recording replaces another
  const duration = $derived(audioRuned?.duration ?? NaN);
  useEventListener(
    () => audio,
    'ended',
    () => (playerState = 'paused'),
  );

  onDestroy(() => {
    if (!audio || !audio.src) return;
    URL.revokeObjectURL(audio.src);
  });
  watch(
    () => audio,
    (current, previous) => {
      if (previous?.src) URL.revokeObjectURL(previous.src);
      playerState = 'paused';
    },
  );
  let playerState = $state<'loading' | 'playing' | 'paused'>('paused');
  let loading = $derived(playerState === 'loading');
  let loaded = $derived(audio && audioId && loadedAudioId === audioId);
  let playing = $derived(playerState === 'playing');
  let playIcon: 'i-mdi-play' | 'i-mdi-pause' = $derived(playing || pausedViaDragging ? 'i-mdi-pause' : 'i-mdi-play');
  let totalLength = $derived({
    hours: 0,
    minutes: 0,
    ...normalizeDuration({seconds: duration}),
  });
  let formatOpts = $derived<Intl.DurationFormatOptions>({
    style: 'digital',
    hoursDisplay: totalLength.hours > 0 ? 'always' : 'auto',
    minutesDisplay: totalLength.minutes > 0 ? 'always' : 'auto',
    secondsDisplay: 'always',
    fractionalDigits: 2,
  });
  let smallestUnit = $derived(totalLength.minutes > 0 ? ('seconds' as const) : ('milliseconds' as const));

  const dialogsService = useDialogsService();
  let gone = false;
  onDestroy(() => (gone = true));

  async function onRemoveAudio() {
    const askedAbout = audioId;
    const shouldRemove = await dialogsService.promptDelete(
      $t`recording`,
      fieldProps?.label && wsLabel ? `${fieldProps.label} (${wsLabel})` : name,
      {focusAfterDelete: () => mainButton},
    );
    if (!shouldRemove) return;
    // Meanwhile a sync can have brought another recording, or taken the field away
    if (gone || readonly || (audioId && audioId !== askedAbout)) {
      AppNotification.display($t`The recording was not removed, because its field has changed.`, {
        type: 'warning',
        timeout: 'long',
      });
      return;
    }
    if (!audioId) return;
    try {
      audioId = undefined;
      onchange(audioId);
    } finally {
      if (audio && audio.src) {
        URL.revokeObjectURL(audio.src);
        audio.src = '';
      }
    }
  }

  async function onSaveAs() {
    if (!audio || !(await load()) || !loadedBlob) return;
    await saveFile(loadedBlob, filename);
  }

  function onAudioError(event: Event) {
    if (audioHasKnownFlacSeekError()) {
      console.log('Ignoring known FLAC seek error. Will try to recover on next play.');
    } else if (audio?.error) {
      throw new Error('Audio error', {cause: audio.error});
    } else {
      throw new Error('Unknown audio error', {cause: event});
    }
  }

  function audioHasKnownFlacSeekError() {
    if (!audio?.error) return false;
    // The error gets triggered in Chrome when seeking (via drag or just clicking).
    // There's a problematic time range near (not at) the end of flac files that causes this error.
    return audio.error.code === MediaError.MEDIA_ERR_NETWORK && audio.error.message?.includes('demuxer seek failed');
  }
  const name = $derived(
    fieldProps?.label && wsLabel ? `${fieldProps.label}: ${wsLabel}` : fieldProps?.label || wsLabel,
  );
  let playLabel = $derived.by(() => {
    if (playIcon === 'i-mdi-pause') return name ? $t`Pause audio (${name})` : $t`Pause audio`;
    return name ? $t`Play audio (${name})` : $t`Play audio`;
  });
  const loadingLabel = $derived(name ? $t`Loading audio (${name})` : $t`Loading audio`);

  const sharedId = $props.id();
  let mainButton = $state<HTMLElement | null>(null);

  let showPlayer = $state(false);
  function togglePlayer() {
    showPlayer = !showPlayer;
    if (showPlayer) void load();
  }
</script>

{#snippet player()}
  <Slider
    type="single"
    class="pl-2"
    disabled={!loaded}
    value={sliderValue}
    onValueChange={(value) => {
      // store the value, because dragging (next line) is not necessarrily up to date when a drag starts
      lastEmittedSliderValue = value;
      // keep displayed time up to date while dragging
      if (isDragging) sliderValue = value;
    }}
    onValueCommit={(value) => {
      // sometimes all value change events are fired before pausedViaDragging === true
      // then we need this
      sliderValue = value;
      if (audioRuned) audioRuned.currentTime = value;
    }}
    {onDraggingChange}
    max={Number.isFinite(duration) ? duration : 0}
    step={0.01}
  />
  <span class="break-keep text-nowrap flex flex-nowrap gap-1">
    {#if !isNaN(duration)}
      <time>{formatDuration({seconds: sliderValue}, smallestUnit, formatOpts)}</time> /
      <time>{formatDuration(totalLength, smallestUnit, formatOpts)}</time>
    {:else}
      <time>{zeroDuration}</time> / <time class="text-muted-foreground">{missingDuration}</time>
    {/if}
  </span>
{/snippet}

{#snippet menuItems()}
  {#if !readonly}
    <ResponsiveMenu.Item icon="i-mdi-microphone-plus" onSelect={() => onrecord(() => mainButton)}>
      {$t`Replace audio`}
    </ResponsiveMenu.Item>
    <ResponsiveMenu.Item icon="i-mdi-delete" onSelect={onRemoveAudio}>
      {$t`Remove audio`}
    </ResponsiveMenu.Item>
  {/if}
  <ResponsiveMenu.Item icon="i-mdi-download" onSelect={onSaveAs}>
    {$t`Save As`}
  </ResponsiveMenu.Item>
  {#if compact}
    <ResponsiveMenu.Item icon={showPlayer ? 'i-mdi-chevron-up' : 'i-mdi-chevron-down'} onSelect={togglePlayer}>
      {showPlayer ? $t`Hide player` : $t`Show player`}
    </ResponsiveMenu.Item>
  {/if}
{/snippet}

{#snippet options()}
  <ResponsiveMenu.Root>
    <ResponsiveMenu.Trigger>
      {#snippet child({props})}
        <Button
          variant={compact ? 'ghost' : 'secondary'}
          icon="i-mdi-dots-vertical"
          size={compact ? 'icon-xs' : 'icon-sm'}
          title={name ? $t`Audio options (${name})` : $t`Audio options`}
          {...props}
        />
      {/snippet}
    </ResponsiveMenu.Trigger>
    <ResponsiveMenu.Content>
      {#if shared && wsLabel}
        <div role="group" aria-labelledby={sharedId}>
          <p id={sharedId} class="px-2 py-1.5 text-sm text-muted-foreground">{$t`One recording for: ${wsLabel}`}</p>
          {@render menuItems()}
        </div>
      {:else}
        {@render menuItems()}
      {/if}
    </ResponsiveMenu.Content>
  </ResponsiveMenu.Root>
{/snippet}

{#if supportsAudio}
  {#if audioId && isNotFoundAudioId(audioId)}
    <div class="text-muted-foreground p-1 @lg/editor:col-start-2">
      {$t`Audio file not included in Send & Receive`}
    </div>
  {:else if compact}
    {#if audioId || !readonly}
      <div
        data-audio-buttons={audioId ? 2 : 1}
        class="row-start-2 col-start-1 @lg/editor:row-start-1 @lg/editor:col-start-2 self-start justify-self-end m-1 flex gap-0.5"
      >
        <!-- One button for all states, so the focus stays when a recording is saved, loaded or removed -->
        <Button
          bind:ref={mainButton}
          variant="ghost"
          size="icon-xs"
          icon={!audioId ? 'i-mdi-microphone-plus' : loading ? 'i-mdi-loading' : playIcon}
          iconProps={{class: cn('size-5', loading && 'animate-spin')}}
          title={!audioId ? (name ? $t`Add audio (${name})` : $t`Add audio`) : loading ? loadingLabel : playLabel}
          onclick={() => {
            if (!audioId) onrecord(() => mainButton);
            else if (!loading) void togglePlay();
          }}
        />
        {#if audioId}
          {@render options()}
        {/if}
      </div>
      {#if audioId && showPlayer}
        <div class="flex space-x-3 items-center @lg/editor:col-start-2">
          {@render player()}
        </div>
      {/if}
    {/if}
  {:else if !audioId}
    {#if !readonly}
      <Button
        variant="secondary"
        icon="i-mdi-microphone-plus"
        size="sm"
        iconProps={{class: 'size-5'}}
        onclick={() => onrecord(() => mainButton)}
        bind:ref={mainButton}
      >
        {$t`Add audio`}
      </Button>
    {:else}
      <ReadonlyField placeholder={$t`No audio`} />
    {/if}
  {:else}
    <div class="flex space-x-3 items-center">
      <!-- One button for all states, so it keeps the focus -->
      <Button
        bind:ref={mainButton}
        size="icon-sm"
        icon={loading ? 'i-mdi-loading' : playIcon}
        iconProps={{class: loading ? 'animate-spin' : undefined}}
        title={loading ? loadingLabel : playLabel}
        onclick={() => !loading && togglePlay()}
      />
      {@render player()}
      {@render options()}
    </div>
  {/if}
  {#if audioId && !isNotFoundAudioId(audioId)}
    {#key audioId}
      <audio bind:this={audio} onerror={onAudioError}> </audio>
    {/key}
  {/if}
{/if}
