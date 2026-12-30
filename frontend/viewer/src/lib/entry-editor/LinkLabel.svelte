<script lang="ts">
  import {linkLabel, type LinkLabelParts} from './sense-ref';

  /** full: wraps instead of cutting parts off */
  const {parts, full = false}: {parts: LinkLabelParts; full?: boolean} = $props();

  const headword = $derived({text: parts.headword, class: 'truncate shrink-[9999]'});
  // Far apart, so that each gives way completely before the next one loses a pixel
  const senseParts = $derived([
    {text: parts.number?.toString(), class: 'shrink-0'},
    {text: parts.partOfSpeech, class: `truncate italic font-normal ${isShort(parts.partOfSpeech) ? '' : 'min-w-12 shrink-[999999999999]'}`},
    {text: parts.text, class: `truncate ${isShort(parts.text) ? '' : 'min-w-12 shrink-[99999999]'}`},
  ].filter(part => part.text));

  const segments = $derived([
    headword,
    ...senseParts.flatMap((part, i) => [separator(i > 0 ? ' · ' : headword.text && ' ('), part]),
    separator(headword.text && senseParts.length ? ')' : undefined),
  ].filter(segment => segment.text));

  function separator(text: string | undefined) {
    return {text, class: 'shrink-0 whitespace-pre'};
  }

  // Cut last, as little of it would be left to recognise
  function isShort(text = ''): boolean {
    return text.length <= 6;
  }
</script>

<!-- bdi: a right-to-left part must not reorder its neighbours -->
<span class={full ? undefined : 'flex min-w-0'} title={full ? undefined : linkLabel(parts)}>
  {#each segments as segment, i (i)}<bdi class={full ? undefined : segment.class}>{segment.text}</bdi>{/each}
</span>
