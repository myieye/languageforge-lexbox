<script lang="ts">
  import {linkLabel, type LinkLabelParts} from './sense-ref';

  /** full: wraps instead of cutting parts off */
  const {parts, full = false}: {parts: LinkLabelParts; full?: boolean} = $props();

  const headword = $derived({text: parts.headword, class: 'truncate'});
  // Far apart, so that each gives way completely before the next one loses a pixel
  const senseParts = $derived([
    {text: parts.number?.toString(), class: 'shrink-0'},
    {text: parts.partOfSpeech, class: `italic font-normal ${isShort(parts.partOfSpeech) ? 'shrink-0' : 'truncate min-w-12 shrink-[99999999]'}`},
    {text: parts.text, class: isShort(parts.text) ? 'shrink-0' : 'truncate min-w-12 shrink-[9999]'},
  ].filter(part => part.text));

  const segments = $derived([
    headword,
    ...senseParts.flatMap((part, i) => [separator(i > 0 ? ' · ' : headword.text && ' ('), part]),
    separator(headword.text && senseParts.length ? ')' : undefined),
  ].filter(segment => segment.text));

  function separator(text: string | undefined) {
    return {text, class: 'shrink-0 whitespace-pre'};
  }

  // Cutting it would leave nothing to recognise
  function isShort(text = ''): boolean {
    return text.length <= 6;
  }
</script>

<!-- bdi: a right-to-left part must not reorder its neighbours -->
<span class={full ? undefined : 'flex min-w-0'} title={full ? undefined : linkLabel(parts)}>
  {#each segments as segment, i (i)}<bdi class={full ? undefined : segment.class}>{segment.text}</bdi>{/each}
</span>
