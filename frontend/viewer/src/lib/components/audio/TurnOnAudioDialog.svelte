<script lang="ts">
  import ResponsiveDialog from '$lib/components/responsive-dialog/responsive-dialog.svelte';
  import {Button} from '$lib/components/ui/button';
  import * as RadioGroup from '$lib/components/ui/radio-group';
  import type {IWritingSystem} from '$lib/dotnet-types';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useAudioSetupService} from '$project/data/audio-setup-service.svelte';
  import {t} from 'svelte-i18n-lingui';
  import {recordingSupported} from './recorder';

  const audioSetup = useAudioSetupService();
  const viewService = useViewService();
  const radioLabelId = $props.id();

  let open = $state(false);
  let saving = $state(false);
  let additional = $state(false);
  // Fixed while open, so the content doesn't change while the dialog closes
  let languages = $state.raw<IWritingSystem[]>([]);
  let selectedId = $state('');
  let turnedOn = false;
  let resolveTurnedOn: ((turnedOn: boolean) => void) | undefined;

  /** Resolves once the dialog is gone. */
  export function prompt(): Promise<boolean> {
    turnedOn = false;
    languages = audioSetup.missing;
    additional = !!audioSetup.isOn;
    selectedId = languages[0]?.wsId ?? '';
    open = true;
    return new Promise((resolve) => (resolveTurnedOn = resolve));
  }

  async function turnOn() {
    const language = languages.find((ws) => ws.wsId === selectedId);
    if (!language || saving) return;
    saving = true;
    try {
      await audioSetup.turnOn(language.wsId);
    } finally {
      saving = false;
    }
    turnedOn = true;
    open = false;
    const view = viewService.currentView;
    const hiddenByView = !!view.vernacular && !view.vernacular.some((ws) => ws.wsId === language.wsId);
    AppNotification.display($t`Audio is on for ${language.name}`, {
      type: hiddenByView ? 'info' : 'success',
      timeout: hiddenByView ? 'long' : 'short',
      description: hiddenByView ? $t`The view ${view.name} doesn't show it. Change the view to see it.` : undefined,
    });
  }

  // The dialog hands back focus here, as the last step of closing. After turning audio on, the opener picks the target.
  function onCloseAutoFocus(event: Event) {
    if (turnedOn) event.preventDefault();
    resolveTurnedOn?.(turnedOn);
  }
</script>

<ResponsiveDialog
  bind:open
  title={additional ? $t`Add audio for another language?` : $t`Turn on audio for this project?`}
  contentProps={{class: 'max-w-lg', onCloseAutoFocus}}
>
  <div class="space-y-4 text-sm">
    <p>
      {recordingSupported
        ? $t`You'll be able to record words and example sentences, or choose sound files.`
        : $t`This device can't record, but you can choose sound files.`}
    </p>
    <p>
      <strong class="font-semibold">{$t`This changes the project for everyone.`}</strong>
      {$t`Everyone who works on it gets an audio row, also in FieldWorks Classic after a sync. It can't be removed in FieldWorks Lite.`}
    </p>
    {#if languages.length > 1}
      <div>
        <div id={radioLabelId} class="mb-2 font-medium">{$t`Which language will you record?`}</div>
        <RadioGroup.Root bind:value={selectedId} aria-labelledby={radioLabelId} disabled={saving}>
          {#each languages as ws (ws.wsId)}
            <RadioGroup.Option value={ws.wsId}>{ws.name}</RadioGroup.Option>
          {/each}
        </RadioGroup.Root>
      </div>
    {:else if languages.length}
      <p>{$t`Language: ${languages[0].name}`}</p>
    {/if}
    <div class="flex flex-wrap justify-end gap-2">
      <Button variant="secondary" disabled={saving} onclick={() => (open = false)}>{$t`Not now`}</Button>
      <Button loading={saving} disabled={!selectedId} onclick={turnOn}>
        {additional ? $t`Add audio` : $t`Turn on audio`}
      </Button>
    </div>
  </div>
</ResponsiveDialog>
