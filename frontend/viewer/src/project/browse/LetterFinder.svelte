<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Icon} from '$lib/components/ui/icon';
  import ResponsivePopup from '$lib/components/responsive-popup/responsive-popup.svelte';
  import type {IEntryLetter} from '$lib/dotnet-types';
  import {cn} from '$lib/utils';
  import {watch} from 'runed';
  import {tick} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import {letterLabels, letterOfRow, letterSize, sameOrNextLetter, thinOut} from './letter-finder';

  let {
    letters,
    old = false,
    current,
    writingSystem,
    open = $bindable(false),
    onJump,
    onJumped,
  }: {
    letters: IEntryLetter[];
    /** They are from before an edit. New ones come once this is open. */
    old?: boolean;
    /** The position in `letters` of the letter the list is at. */
    current: number;
    writingSystem?: string;
    open?: boolean;
    onJump: (letter: IEntryLetter) => void;
    /** The grid is gone, so the word can take the focus. */
    onJumped: () => void;
  } = $props();

  function named(shown: IEntryLetter[]) {
    const labels = letterLabels(shown, writingSystem);
    return shown.map((letter, i) => ({letter, label: labels[i], name: letter.letter ? labels[i] : $t`Other characters`}));
  }
  const all = $derived(named(letters));
  const now = $derived(all[current]);
  const nowName = $derived(now?.name ?? '');

  // The grid stays as it was opened, so no letter moves away under the finger when the list changes.
  // Only when it was opened with old letters do the new ones replace them, once.
  let cells = $state.raw<ReturnType<typeof named>>([]);
  let currentCell = $state(0);
  let tabStop = $state(0);
  let picked: IEntryLetter | undefined;
  let gridElem = $state<HTMLElement>();
  const buttons = () => [...gridElem?.querySelectorAll('button') ?? []];

  let openedWithOld = false;
  function onOpen() {
    openedWithOld = old;
    showCells();
    picked = undefined;
  }

  watch(() => letters, () => {
    if (!open || !openedWithOld || old || !letters.length) return;
    openedWithOld = false;
    const hadFocus = gridElem?.contains(document.activeElement);
    showCells();
    if (hadFocus) void focusCurrent();
  }, {lazy: true});

  function showCells() {
    const shown = thinOut(letters);
    const isShown = new Set(shown);
    cells = all.filter(({letter}) => isShown.has(letter));
    currentCell = tabStop = letterOfRow(shown, letters[current]?.index ?? 0);
  }

  async function focusCurrent() {
    await tick();
    const cell = buttons()[currentCell];
    cell?.scrollIntoView({block: 'nearest'});
    cell?.focus({preventScroll: true});
  }

  function pick(letter: IEntryLetter) {
    picked = sameOrNextLetter(letter, cells.map(cell => cell.letter), letters);
    if (picked) onJump(picked);
    open = false;
  }

  function onclosed(event: Event) {
    if (!picked) return;
    event.preventDefault();
    onJumped();
    picked = undefined;
  }

  function onkeydown(event: KeyboardEvent) {
    if (event.altKey || event.ctrlKey || event.metaKey || !gridElem) return;
    const {direction, gridTemplateColumns} = getComputedStyle(gridElem);
    const columns = gridTemplateColumns.split(' ').length;
    const last = cells.length - 1;
    const forward = direction === 'rtl' ? 'ArrowLeft' : 'ArrowRight';
    let target: number | undefined;
    if (event.key === forward) target = tabStop + 1;
    else if (event.key === 'ArrowLeft' || event.key === 'ArrowRight') target = tabStop - 1;
    else if (event.key === 'ArrowDown') target = tabStop + columns;
    else if (event.key === 'ArrowUp') target = tabStop - columns;
    else if (event.key === 'Home') target = 0;
    else if (event.key === 'End') target = last;
    else if (event.key.trim() && [...event.key].length === 1) {
      const key = event.key.toLowerCase();
      const matches = cells.flatMap(({label}, i) => label.toLowerCase().startsWith(key) ? [i] : []);
      target = matches.find(i => i > tabStop) ?? matches[0];
    }
    if (target === undefined) return;
    event.preventDefault();
    buttons()[target]?.focus();
  }
</script>

<ResponsivePopup
  bind:open={() => open, value => {
    if (value) onOpen();
    open = value;
  }}
  title={$t`Go to letter`}
  contentProps={{
    align: 'end',
    class: 'md:w-[23rem] md:max-h-(--bits-popover-content-available-height)',
    onOpenAutoFocus: event => {
      event.preventDefault();
      void focusCurrent();
    },
    onCloseAutoFocus: onclosed,
  }}>
  {#snippet trigger({props})}
    <Button {...props}
            variant="outline"
            class="h-12 min-w-12 gap-1.5 px-3 rounded-xl text-xl font-semibold shadow-lg bg-popover dark:bg-popover hover:bg-accent dark:hover:bg-accent"
            title={$t`Go to letter`}
            aria-label={$t`Go to letter, now at ${nowName}`}>
      <bdi lang={now?.letter.letter ? writingSystem : undefined}>{now?.label}</bdi>
      <Icon icon="i-mdi-apps" class="size-5 text-muted-foreground" />
    </Button>
  {/snippet}
  <!-- By its content, so an Arabic alphabet runs from right to left in an English app too. -->
  <div bind:this={gridElem}
       class="grid grid-cols-[repeat(auto-fill,minmax(3rem,1fr))] gap-1.5"
       dir="auto"
       role="toolbar"
       tabindex="-1"
       aria-label={$t`Go to letter`}
       {onkeydown}>
    {#each cells as {letter, label, name}, i (letter.index)}
      <button type="button"
              class={cn('min-h-12 min-w-0 rounded-md border bg-background wrap-anywhere outline-hidden transition-colors',
                'hover:bg-accent hover:text-accent-foreground active:bg-accent focus-visible:border-ring focus-visible:ring-[3px] focus-visible:ring-ring/50',
                letterSize(label),
                i === currentCell && 'border-primary bg-primary text-primary-foreground font-bold hover:bg-primary/90 hover:text-primary-foreground')}
              lang={letter.letter ? writingSystem : undefined}
              tabindex={i === tabStop ? 0 : -1}
              aria-label={name}
              aria-current={i === currentCell ? 'location' : undefined}
              onfocus={() => tabStop = i}
              onclick={() => pick(letter)}>
        {label}
      </button>
    {/each}
  </div>
</ResponsivePopup>
