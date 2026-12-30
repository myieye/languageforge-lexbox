<script lang="ts">
  import {Icon} from '$lib/components/ui/icon';
  import {watch} from 'runed';
  import {useRowPhotos} from './row-photos.svelte';

  interface Props {
    mediaUri: string;
    /** Says that there is a photo when it isn't on this device */
    placeholder?: boolean;
    /** Whether its word is open. There the photo can be downloaded. */
    opened?: boolean;
  }

  const {mediaUri, placeholder = false, opened = false}: Props = $props();

  /** Longer than a row stays when somebody flings past it */
  const STAYS_MS = 150;

  const photos = useRowPhotos();
  let url = $state<string>();

  watch([() => mediaUri, () => opened], ([uri], [previousUri]) => {
    if (url && uri === previousUri) return;
    url = photos.kept(uri);
    if (url) return;
    const abort = new AbortController();
    async function load() {
      const loaded = await photos.load(uri, abort.signal);
      if (!abort.signal.aborted) url = loaded;
    }
    const timer = setTimeout(() => void load(), STAYS_MS);
    return () => {
      clearTimeout(timer);
      abort.abort();
    };
  });
</script>

<!-- Negative margins: a photo makes a row with two lines no higher -->
{#if url}
  <img src={url} alt="" class="-my-1 size-12 shrink-0 rounded object-cover" data-testid="row-photo" onerror={() => (url = undefined)} />
{:else if placeholder}
  <span class="-my-1 grid size-12 shrink-0 place-items-center rounded border border-dashed border-muted-foreground/40 text-muted-foreground" data-testid="no-row-photo">
    <Icon icon="i-mdi-image" class="size-6" />
  </span>
{/if}
