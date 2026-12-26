<!--
@component
A quiet microphone at the end of a text, where the recorder will be, in a project without audio.
For the row of a text input with `rowWithAudioClass`.
-->
<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {IsMobile} from '$lib/hooks/is-mobile.svelte';
  import {AppNotification} from '$lib/notifications/notifications';
  import {useDialogsService} from '$lib/services/dialogs-service';
  import {useProjectStorage} from '$lib/storage';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useAudioSetupService} from '$project/data/audio-setup-service.svelte';
  import {t} from 'svelte-i18n-lingui';

  const audioSetup = useAudioSetupService();
  const dialogsService = useDialogsService();
  const viewService = useViewService();
  const hidden = useProjectStorage().audioOfferHidden;
  // A view with its own languages wouldn't show the recorder
  const offer = $derived(
    hidden.loading || hidden.current || viewService.currentView.vernacular ? undefined : audioSetup.offer,
  );

  let anchor = $state<HTMLElement>();

  async function open() {
    // This button can be gone afterwards, so remember what is around it
    const row = anchor?.parentElement;
    const field = row?.parentElement;
    const result = await dialogsService.offerAudio({canHide: true});
    if (result === 'turnedOn') field?.querySelector<HTMLElement>('[data-add-audio]')?.focus();
    if (result === 'hide') await hide(row);
  }

  async function hide(row?: HTMLElement | null) {
    const focusText = () => {
      // It would open the keyboard of a phone
      if (!IsMobile.value) row?.querySelector('input')?.focus();
    };
    await hidden.set('true');
    focusText();
    AppNotification.displayAction(
      $t`Microphone hidden on this device`,
      {
        label: $t`Undo`,
        callback: () => {
          void hidden.set('').then(focusText);
          return {dismiss: true};
        },
      },
      {description: $t`You'll still find audio in the view options.`, timeout: 10_000},
    );
  }
</script>

<div
  bind:this={anchor}
  data-audio-buttons={offer ? 1 : undefined}
  class="row-start-2 col-start-1 @lg/editor:row-start-1 @lg/editor:col-start-2 self-start justify-self-end m-1"
>
  {#if offer}
    <Button
      variant="ghost"
      size="icon-xs"
      icon="i-mdi-microphone-plus"
      iconProps={{class: 'size-5'}}
      class="text-muted-foreground"
      title={offer === 'turnOn' ? $t`Turn on audio` : $t`Ask for audio`}
      onclick={open}
    />
  {/if}
</div>
