<!-- Prototypes to compare. localStorage "finder": bar | wide | grid | steps | mix; "place": fab | row | edge -->
<script lang="ts">
  import type {IEntryLetter} from '$lib/dotnet-types';
  import {cn} from '$lib/utils';
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import ResponsivePopup from '$lib/components/responsive-popup/responsive-popup.svelte';
  import {letterLabels} from './letter-bar';

  let {letters, current, writingSystem, onJump, onSettle, steps = false, place = 'fab'}: {
    letters: IEntryLetter[]; current: number; writingSystem?: string;
    onJump: (letter: IEntryLetter) => void; onSettle: (letter: IEntryLetter) => void;
    steps?: boolean; place?: string;
  } = $props();
  const labels = $derived(letterLabels(letters, writingSystem));
  let open = $state(false);
  let group = $state<number>();
  type Group = {from: number, to: number};
  const groups = $derived.by<Group[]>(() => {
    const result: Group[] = [];
    const ethiopic = letters.filter(l => /\p{Script=Ethiopic}/u.test(l.letter)).length > letters.length / 2;
    const size = Math.ceil(Math.sqrt(letters.length));
    letters.forEach((l, i) => {
      const last = result.at(-1);
      const same = last && (ethiopic ? letters[last.from].letter.charCodeAt(0) >> 3 === l.letter.charCodeAt(0) >> 3 : i - last.from < size);
      if (same) last.to = i; else result.push({from: i, to: i});
    });
    return result;
  });
  const shown = $derived(steps && group === undefined ? undefined : steps ? groups[group!] : {from: 0, to: letters.length - 1});
  function pick(i: number) {
    open = false; onJump(letters[i]); setTimeout(() => onSettle(letters[i]), 60);
  }
  $effect(() => { if (open) { group = undefined; setTimeout(() => document.querySelector('[data-now]')?.scrollIntoView({block: 'center'}), 50); } });
</script>

<ResponsivePopup bind:open title="Go to letter" contentProps={{class: 'w-[23rem]', align: 'end'}}>
  {#snippet trigger({props})}
    <Button {...props} variant="outline" data-finder
            class={cn('bg-popover dark:bg-popover font-bold text-xl', place === 'fab' && 'h-14 min-w-14 rounded-xl shadow-lg px-3', place === 'row' && 'h-9 min-w-12 px-2', place === 'edge' && 'h-14 w-12 rounded-e-none shadow-lg px-1')}>
      <bdi>{labels[current]}</bdi><Icon icon="i-mdi-apps" class="size-5 text-muted-foreground" />
    </Button>
  {/snippet}
  <div class="grid grid-cols-[repeat(auto-fill,minmax(3rem,1fr))] gap-2" dir="auto" data-grid>
    {#if shown}
      {#each letters.slice(shown.from, shown.to + 1) as letter, n (letter.index)}
        {@const i = n + shown.from}
        <button data-now={i === current ? '' : undefined} class={cn('min-h-12 rounded-md border bg-background text-xl', [...labels[i]].length > 2 && 'text-sm', i === current && 'bg-primary text-primary-foreground font-bold')} onclick={() => pick(i)}>{labels[i]}</button>
      {/each}
    {:else}
      {#each groups as g, n (g.from)}
        <button data-now={current >= g.from && current <= g.to ? '' : undefined} class={cn('min-h-12 rounded-md border bg-background text-xl', current >= g.from && current <= g.to && 'bg-primary text-primary-foreground')} onclick={() => g.from === g.to ? pick(g.from) : group = n}>{labels[g.from]}…</button>
      {/each}
    {/if}
  </div>
</ResponsivePopup>
