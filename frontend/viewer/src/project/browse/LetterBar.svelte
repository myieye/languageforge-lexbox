<script lang="ts">
  import type {IEntryLetter} from '$lib/dotnet-types';
  import {cn} from '$lib/utils';
  import {t} from 'svelte-i18n-lingui';
  import {letterLabels} from './letter-bar';

  let {
    letters,
    current,
    writingSystem,
    onJump,
    onSettle,
    fisheye = false,
    class: className,
  }: {
    letters: IEntryLetter[];
    /** The position in `letters` of the letter the list is at. */
    current: number;
    writingSystem?: string;
    /** Called for every letter passed while dragging, so it has to be cheap. */
    onJump: (letter: IEntryLetter) => void;
    /** The user let go at this letter. */
    onSettle: (letter: IEntryLetter) => void;
    class?: string;
    fisheye?: boolean;
  } = $props();

  const MAX_LETTER_HEIGHT = 24;
  const MIN_LABEL_HEIGHT = 16;

  const labels = $derived(letterLabels(letters, writingSystem));
  let barHeight = $state(0);
  const letterHeight = $derived(Math.min(MAX_LETTER_HEIGHT, barHeight / Math.max(1, letters.length)));
  // Too many letters for the height: every nth is written out, with a dot between them. All can still be reached.
  const labelEvery = $derived(letterHeight ? Math.ceil(MIN_LABEL_HEIGHT / letterHeight) : 1);

  let lettersElem = $state<HTMLElement>();
  let pressed = $state<number>();
  let hovered = $state<number>();
  // By touch the finger covers the letter, and with letters left out the mouse needs to be told where it is.
  const bubble = $derived(pressed ?? (labelEvery > 1 ? hovered : undefined));

  function letterAt(event: PointerEvent): number {
    const {top, height} = lettersElem!.getBoundingClientRect();
    return Math.min(letters.length - 1, Math.max(0, Math.floor((event.clientY - top) / height * letters.length)));
  }

  function press(position: number) {
    if (position === pressed) return;
    pressed = position;
    onJump(letters[position]);
  }

  function onpointerdown(event: PointerEvent & {currentTarget: HTMLElement}) {
    if (event.button !== 0 || !letters.length) return;
    event.currentTarget.setPointerCapture(event.pointerId);
    press(letterAt(event));
  }

  function onpointermove(event: PointerEvent) {
    if (!letters.length) return;
    if (pressed !== undefined) press(letterAt(event));
    else hovered = event.pointerType === 'mouse' ? letterAt(event) : undefined;
  }

  function onpointerup() {
    const letter = pressed === undefined ? undefined : letters[pressed];
    pressed = undefined;
    if (letter) onSettle(letter);
  }

  // One tab stop for the whole bar: the letter last moved to, else the one the list is at.
  let focused = $state<number>();
  const tabStop = $derived(focused !== undefined && focused < letters.length ? focused : current);

  function onkeydown(event: KeyboardEvent) {
    if (event.altKey || event.ctrlKey || event.metaKey) return;
    const last = letters.length - 1;
    let target: number | undefined;
    if (event.key === 'ArrowDown') target = Math.min(last, tabStop + 1);
    else if (event.key === 'ArrowUp') target = Math.max(0, tabStop - 1);
    else if (event.key === 'Home') target = 0;
    else if (event.key === 'End') target = last;
    else if (event.key.trim() && [...event.key].length === 1) {
      const key = event.key.toLowerCase();
      const matches = labels.flatMap((label, i) => label.toLowerCase().startsWith(key) ? [i] : []);
      target = matches.find(i => i > tabStop) ?? matches[0];
    }
    if (target === undefined) return;
    event.preventDefault();
    lettersElem?.querySelectorAll('button')[target]?.focus();
  }
</script>

<!-- Pointers are read off the whole bar: the letters are small, and dragging moves from one to the next. -->
<div class={cn('relative flex flex-col justify-center select-none touch-none cursor-pointer', className)}
     role="toolbar"
     tabindex="-1"
     aria-orientation="vertical"
     aria-label={$t`Jump to letter`}
     bind:clientHeight={barHeight}
     {onpointerdown}
     {onpointermove}
     {onpointerup}
     onpointercancel={() => pressed = undefined}
     onpointerleave={() => hovered = undefined}
     oncontextmenu={event => event.preventDefault()}
     onfocusout={() => focused = undefined}
     {onkeydown}>
  <div bind:this={lettersElem}>
    {#each letters as letter, i (letter.index)}
      <!-- The click comes from the keyboard or a screen reader. After a press it only repeats what the press did. -->
      <button type="button"
              class={cn('w-full flex items-center justify-center overflow-hidden text-xs leading-none text-muted-foreground rounded-sm outline-hidden',
                'focus-visible:ring-2 focus-visible:ring-ring focus-visible:text-foreground',
                i === current && 'bg-primary/15 font-bold text-primary')}
              style:height="{letterHeight}px"
              style:overflow={fisheye && pressed !== undefined ? 'visible' : undefined}
              tabindex={i === tabStop ? 0 : -1}
              lang={letter.letter ? writingSystem : undefined}
              aria-label={letter.letter ? labels[i] : $t`Other characters`}
              aria-current={i === current ? 'location' : undefined}
              onfocus={() => focused = i}
              onclick={() => {
                onJump(letter);
                onSettle(letter);
              }}>
        {#if fisheye && pressed !== undefined && Math.abs(i - pressed) <= 60 / letterHeight}
          {@const d = Math.abs(i - pressed) * letterHeight}
          {@const step = Math.max(1, Math.round(26 / letterHeight))}
          {#if (i - pressed) % step === 0}
          <bdi class="absolute rounded border bg-popover text-popover-foreground px-1.5 py-1 shadow" style="font-size:{d === 0 ? 34 : 18}px; right:{d === 0 ? 60 : 44}px; z-index:{d === 0 ? 5 : 1}; transform:translateY({(i - pressed) / step * (36 - 26) + Math.sign(i - pressed) * 8}px)">{labels[i]}</bdi>
          {/if}
        {:else if i % labelEvery === 0}
          <bdi>{labels[i]}</bdi>
        {:else if i % labelEvery === Math.floor(labelEvery / 2)}
          <span class="text-muted-foreground/60">·</span>
        {/if}
      </button>
    {/each}
  </div>
  {#if !fisheye && bubble !== undefined && labels[bubble]}
    <div class="absolute end-full me-3 z-20 size-14 -translate-y-1/2 flex items-center justify-center rounded-full border bg-popover text-popover-foreground text-2xl font-medium shadow-lg pointer-events-none"
         style:top="{(barHeight - letterHeight * letters.length) / 2 + (bubble + 0.5) * letterHeight}px"
         aria-hidden="true"
         data-testid="letter-bubble">
      <bdi>{labels[bubble]}</bdi>
    </div>
  {/if}
</div>
