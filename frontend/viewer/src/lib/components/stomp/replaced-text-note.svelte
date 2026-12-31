<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {onMount} from 'svelte';
  import CopyButton from '$lib/components/ui/button/copy-button.svelte';
  import {useSubjectContext} from '$lib/entry-editor/object-editors/subject-context';
  import {tryUseFieldBody} from '../editor/field/field-root.svelte';
  import {replacedTextFields} from './replaced-text-fields';
  import type {StompGuard} from './stomp-guard.svelte';

  const {
    guard,
    wsId,
  }: {guard: Pick<StompGuard<unknown>, 'replacedText' | 'showReplaced'>; wsId: string | null | undefined} = $props();
  const text = $derived(guard.replacedText);

  let element: HTMLElement;
  const subject = useSubjectContext();
  const field = tryUseFieldBody();
  const fields = replacedTextFields.getOr(undefined);
  onMount(() =>
    fields?.add({
      isFor: (replaced) =>
        replaced.subjectId === subject?.current?.id &&
        replaced.fieldId === field?.fieldId &&
        (!replaced.wsId || replaced.wsId === wsId),
      // The view can hide the field, and the word before stays there, inert, until the next one is loaded
      show: ({own, text}) =>
        element.parentElement?.getClientRects().length && !element.closest('[inert]')
          ? guard.showReplaced(own, text)
          : undefined,
      isShown: ({text}) => guard.replacedText === text,
    }),
  );
</script>

<!-- Always there, because many screen readers don't announce a status that is added with its text -->
<div role="status" class="contents" bind:this={element}>
  {#if text !== undefined}
    <div class="flex items-start gap-1 text-sm text-amber-700 dark:text-amber-300 @lg/editor:-col-end-1">
      {#if text}
        <p class="min-w-0 grow line-clamp-4 break-words">
          {$t`This was also changed somewhere else. Your text replaces "${text}"`}
        </p>
        <CopyButton
          {text}
          notify={false}
          variant="ghost"
          size="icon-xs"
          iconProps={{class: 'size-4'}}
          aria-label={$t`Copy`}
        />
      {:else}
        <p>{$t`This was cleared somewhere else. Your text is kept.`}</p>
      {/if}
    </div>
  {/if}
</div>
