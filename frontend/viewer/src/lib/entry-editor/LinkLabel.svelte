<script lang="ts">
  import {cn} from '$lib/utils';
  import {linkSegments, type LinkName, type LinkSegment} from './link-name';

  // The one display of a link to an entry or sense, for every kind of link and the picker
  const {name}: {name: LinkName} = $props();

  // Too long: the part of speech gives way first, then the gloss, then the headword, but never a number or a short text
  function shrink({text, kind}: LinkSegment): string {
    if (kind === 'fixed' || text.length <= 8) return 'shrink-0';
    return cn('min-w-[3em] truncate', kind === 'partOfSpeech' && 'shrink-[9999]', kind === 'gloss' && 'shrink-[99]');
  }
</script>

<!-- No whitespace between the pieces: it would show -->
<span class="inline-flex min-w-0 max-w-full whitespace-pre" data-testid="link-label"
  >{#each linkSegments(name) as segment, i (i)}<bdi
      class={cn(shrink(segment), segment.kind === 'partOfSpeech' && 'italic', segment.kind === 'gloss' && 'font-normal')}>{segment.text}</bdi
    >{:else}–{/each}</span
>
