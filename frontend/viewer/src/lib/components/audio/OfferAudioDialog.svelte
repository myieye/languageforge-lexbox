<script lang="ts" module>
  export type AudioOfferOptions = {
    /** Whether the microphone that opened it can be hidden for good */ canHide?: boolean;
  };
  export type AudioOfferResult = 'turnedOn' | 'hide' | undefined;
</script>

<script lang="ts">
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import {Button} from '$lib/components/ui/button';
  import CopyButton from '$lib/components/ui/button/copy-button.svelte';
  import * as RadioGroup from '$lib/components/ui/radio-group';
  import type {IWritingSystem} from '$lib/dotnet-types';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {joinAudio} from '$lib/writing-system/join-audio';
  import {useWritingSystemService} from '$project/data';
  import {useAudioSetupService} from '$project/data/audio-setup-service.svelte';
  import {useProjectContext} from '$project/project-context.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {recordingSupported} from './recorder';

  const audioSetup = useAudioSetupService();
  const writingSystemService = useWritingSystemService();
  const projectContext = useProjectContext();
  const viewService = useViewService();
  const radioLabelId = $props.id();

  let open = $state(false);
  let saving = $state(false);
  // Fixed while open, so the content doesn't change while the dialog closes
  let mode = $state<'turnOn' | 'addAnother' | 'ask'>('turnOn');
  let canHide = $state(false);
  let recordings = $state.raw<IWritingSystem[]>([]);
  let selectedId = $state('');
  let result: AudioOfferResult;
  let resolveResult: ((result: AudioOfferResult) => void) | undefined;

  const projectName = $derived(projectContext.projectName);
  const request = $derived(
    $t`Hello! Please turn on audio for the project ${projectName}, so that we can record how words sound. In FieldWorks Lite, choose “Turn on audio” in the view options above the word list.`,
  );

  /** Resolves once the dialog is gone. */
  export function prompt(options: AudioOfferOptions = {}): Promise<AudioOfferResult> {
    result = undefined;
    canHide = !!options.canHide;
    mode = !audioSetup.canTurnOn ? 'ask' : audioSetup.isOn ? 'addAnother' : 'turnOn';
    recordings = audioSetup.missing;
    selectedId = recordings[0]?.wsId ?? '';
    open = true;
    return new Promise((resolve) => (resolveResult = resolve));
  }

  /** The name, and the codes of its texts if another one has the same name, e.g. a region */
  function label(recording: IWritingSystem): string {
    if (recordings.filter((ws) => ws.name === recording.name).length === 1) return recording.name;
    const texts = joinAudio([...writingSystemService.vernacularNoAudio, recording])
      .flatMap(({audio}) => (audio?.ws === recording ? audio.writtenAs : []))
      .map((ws) => ws.wsId);
    return `${recording.name} (${[...new Set(texts)].join(', ')})`;
  }

  async function turnOn() {
    const recording = recordings.find((ws) => ws.wsId === selectedId);
    if (!recording || saving) return;
    saving = true;
    try {
      await audioSetup.turnOn(recording.wsId);
    } finally {
      saving = false;
    }
    close('turnedOn');
    const view = viewService.currentView;
    const hiddenByView = !!view.vernacular && !view.vernacular.some((ws) => ws.wsId === recording.wsId);
    AppNotification.display($t`Audio is on for ${label(recording)}`, {
      type: hiddenByView ? 'info' : 'success',
      timeout: hiddenByView ? 'long' : 'short',
      description: hiddenByView ? $t`The view ${view.name} doesn't show it. Change the view to see it.` : undefined,
    });
  }

  function close(newResult: AudioOfferResult) {
    result = newResult;
    open = false;
  }

  // The dialog hands back focus here, as the last step of closing. The opener picks another target if it is gone.
  function onCloseAutoFocus(event: Event) {
    if (result) event.preventDefault();
    resolveResult?.(result);
  }
</script>

<ResponsiveDialog
  bind:open
  title={mode === 'ask'
    ? $t`Audio isn't on for this project`
    : mode === 'addAnother'
      ? $t`Add audio for another text?`
      : $t`Turn on audio for this project?`}
  contentProps={{class: 'max-w-lg', onCloseAutoFocus}}
>
  <div class="space-y-4 text-sm">
    {#if mode === 'ask'}
      <p>
        {$t`With audio, your team can record how words and example sentences sound. A project manager can turn it on for everyone.`}
      </p>
      <div class="space-y-2">
        <p class="font-medium">{$t`You can send your manager this message:`}</p>
        <p class="select-text rounded-md bg-muted p-3">{request}</p>
        <CopyButton variant="outline" size="sm" text={request}>{$t`Copy message`}</CopyButton>
      </div>
    {:else}
      <p>
        {recordingSupported
          ? $t`You'll be able to record words and example sentences, or choose sound files.`
          : $t`This device can't record, but you can choose sound files.`}
      </p>
      <p>
        <strong class="font-semibold">{$t`This changes the project for everyone.`}</strong>
        {$t`Everyone who works on it can then record, also in FieldWorks Classic after a sync. It can't be removed in FieldWorks Lite.`}
      </p>
      {#if recordings.length > 1}
        <div>
          <div id={radioLabelId} class="mb-2 font-medium">{$t`What will you record?`}</div>
          <RadioGroup.Root bind:value={selectedId} aria-labelledby={radioLabelId} disabled={saving}>
            {#each recordings as ws (ws.wsId)}
              <RadioGroup.Option value={ws.wsId}>{label(ws)}</RadioGroup.Option>
            {/each}
          </RadioGroup.Root>
        </div>
      {:else if recordings.length}
        {@const language = label(recordings[0])}
        <p>{$t`Language: ${language}`}</p>
      {/if}
    {/if}
    <div class="flex flex-wrap justify-end gap-2">
      {#if canHide}
        <Button variant="ghost" class="max-sm:order-last sm:me-auto" disabled={saving} onclick={() => close('hide')}>
          {$t`Don't show this again`}
        </Button>
      {/if}
      {#if mode === 'ask'}
        <Button variant="secondary" onclick={() => close(undefined)}>{$t`Close`}</Button>
      {:else}
        <Button variant="secondary" disabled={saving} onclick={() => close(undefined)}>{$t`Not now`}</Button>
        <Button loading={saving} disabled={!selectedId} onclick={turnOn}>
          {mode === 'addAnother' ? $t`Add audio` : $t`Turn on audio`}
        </Button>
      {/if}
    </div>
  </div>
</ResponsiveDialog>
