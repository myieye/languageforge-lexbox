<script lang="ts">
  import {tick, untrack} from 'svelte';
  import {prefersReducedMotion} from 'svelte/motion';
  import {openNotifications} from './notification-offset.svelte';

  /**
   * At the end of a scroll area: room as tall as the messages over it, so that the last buttons can be scrolled out
   * from under them. Whoever is at the end stays there.
   */
  const MARGIN = 16;
  const NEAR_END = 48;

  let element = $state<HTMLElement>();
  let room = $state(0);
  const scroller = $derived(element?.closest<HTMLElement>('[data-slot="scroll-area-viewport"]'));
  let wanted = 0;

  /** Below what is in the scroll area, without the room */
  const belowContent = (scroller: HTMLElement) => scroller.getBoundingClientRect().bottom - element!.getBoundingClientRect().top;

  /** Room that is in sight stays until somebody scrolls away from it, or the page would jump when a message goes */
  function giveBack() {
    if (scroller && element && room > wanted) room = Math.max(wanted, Math.min(room, Math.ceil(belowContent(scroller))));
  }

  async function makeRoom(scroller: HTMLElement, height: number) {
    const before = wanted;
    const bottom = height && height - (window.innerHeight - scroller.getBoundingClientRect().bottom);
    wanted = bottom > 0 ? bottom + MARGIN : 0;
    // More than half of it would leave no place for the field above the keyboard of a phone
    scroller.style.scrollPaddingBottom = wanted ? `${Math.min(wanted, scroller.clientHeight / 2)}px` : '';
    if (wanted <= before) return giveBack();

    const isNearEnd = belowContent(scroller) >= room - NEAR_END;
    room = Math.max(room, wanted);
    await tick();
    const area = scroller.getBoundingClientRect();
    const field = scroller.querySelector(':is(input, textarea, [contenteditable="true"]):focus');
    const box = field?.getBoundingClientRect();
    // What somebody types in stays in sight, but the page isn't moved to a field that they scrolled away from
    const typingIn = box && box.bottom > area.top && box.top < area.bottom ? field : undefined;
    if (isNearEnd) {
      const toEnd = scroller.scrollHeight - scroller.clientHeight - scroller.scrollTop;
      const top = typingIn ? Math.min(toEnd, Math.max(0, box!.top - area.top - MARGIN)) : toEnd;
      scroller.scrollBy({top, behavior: prefersReducedMotion.current ? 'auto' : 'smooth'});
    } else {
      typingIn?.scrollIntoView({block: 'nearest'});
    }
  }

  $effect(() => {
    const {height} = openNotifications;
    if (scroller) untrack(() => void makeRoom(scroller, height));
  });

  $effect(() => {
    scroller?.addEventListener('scroll', giveBack, {passive: true});
    return () => scroller?.removeEventListener('scroll', giveBack);
  });
</script>

<div bind:this={element} aria-hidden="true" style:height="{room}px"></div>
