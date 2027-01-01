<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {cn} from '$lib/utils';
  import {t} from 'svelte-i18n-lingui';
  import {useRowPlayer} from './row-player.svelte';

  /** Beside the row and not in it, because a row is a button itself. Never plays before it is pressed and let go. */
  const {mediaUri, word, row}: {mediaUri: string; word: string; row: HTMLElement | null} = $props();

  const player = useRowPlayer();
  const sound = $derived(player.stateOf(mediaUri));
  const busy = $derived(sound === 'loading' || sound === 'playing');

  // The row scrolled away, or shows another word now
  $effect(() => {
    const uri = mediaUri;
    return () => player.stop(uri);
  });

  /** A finger that stays longer opens the menu of the word */
  const LONG_PRESS_MS = 650;
  let pressedAt = -Infinity;
  function click(event: MouseEvent) {
    const byKeyboard = !event.detail;
    if (byKeyboard || event.timeStamp - pressedAt < LONG_PRESS_MS) player.toggle(mediaUri);
  }

  let button = $state<HTMLElement | null>(null);

  // The list is one Tab stop, so the arrows lead here
  $effect(() => {
    if (!row) return;
    function enter(event: KeyboardEvent) {
      if (event.key === 'ArrowRight' && event.target === row) button?.focus();
    }
    row.addEventListener('keydown', enter);
    return () => row.removeEventListener('keydown', enter);
  });
  function leave(event: KeyboardEvent) {
    if (!row || !['ArrowLeft', 'ArrowUp', 'ArrowDown'].includes(event.key)) return;
    event.preventDefault();
    event.stopPropagation();
    row.focus();
    if (event.key !== 'ArrowLeft') row.dispatchEvent(new KeyboardEvent('keydown', {key: event.key, bubbles: true, cancelable: true}));
  }
</script>

<Button
  bind:ref={button}
  variant="ghost"
  size="icon"
  tabindex={-1}
  class="absolute end-1 top-1/2 z-10 size-12 max-h-none max-w-none -translate-y-1/2 rounded-full"
  icon={sound === 'loading' ? 'i-mdi-loading' : sound === 'playing' ? 'i-mdi-pause' : sound === 'failed' ? 'i-mdi-cloud-off-outline' : 'i-mdi-volume-high'}
  iconProps={{class: cn('size-7', sound === 'loading' && 'animate-spin')}}
  title={busy ? $t`Pause audio (${word})` : $t`Play audio (${word})`}
  data-testid="row-play"
  onpointerdown={(event) => (pressedAt = event.timeStamp)}
  onclick={click}
  onkeydown={leave}
/>
