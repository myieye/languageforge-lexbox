<script lang="ts">
  import {linkSegments, type LinkName, type LinkSegment} from './link-name.svelte';

  // The one display of a link to an entry or sense, for every kind of link and the picker
  const {name}: {name: LinkName} = $props();

  // Too long: the part of speech gives way first, then the gloss, then the headword, but never a number or a short text
  function shrink({text, kind}: LinkSegment): string {
    if (kind === 'fixed' || text.length <= 8) return 'shrink-0';
    // So far apart that one gives way completely before the next one starts
    const order = {headword: '', gloss: 'shrink-[9999]', partOfSpeech: 'shrink-[99999999]'};
    return `min-w-[3em] truncate ${order[kind]}`;
  }
</script>

<!-- No whitespace between the pieces: it would show -->
<span class="inline-flex min-w-0 max-w-full whitespace-pre" data-testid="link-label"
  >{#each linkSegments(name) as segment, i (i)}<bdi
      class={[shrink(segment), segment.kind === 'partOfSpeech' && 'italic', segment.kind === 'gloss' && 'font-normal']}>{segment.text}</bdi
    >{:else}–{/each}</span
>
