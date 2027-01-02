<script lang="ts">
  import {Button} from '$lib/components/ui/button';
  import {Textarea} from '$lib/components/ui/textarea';
  import {reportUnsavedText} from '$lib/open-project/unsaved-text';
  import {useCommentAuthor} from '$project/data';
  import {tick} from 'svelte';
  import {t} from 'svelte-i18n-lingui';
  import CommentAuthorAvatar from './CommentAuthorAvatar.svelte';

  let {
    value = $bindable(''),
    saving = false,
    placeholder,
    variant = 'default',
    autofocus = false,
    onSubmit,
  }: {
    value?: string;
    saving?: boolean;
    placeholder?: string;
    variant?: 'default' | 'inline';
    autofocus?: boolean;
    onSubmit: (text: string) => void | Promise<void>;
  } = $props();

  const commentAuthor = useCommentAuthor();
  const authorId = $derived(commentAuthor.current?.id);
  const authorName = $derived(commentAuthor.current?.name);

  let focused = $state(false);
  let textareaEl = $state<HTMLTextAreaElement | null>(null);

  const replyPlaceholder = $derived(placeholder ?? $t`Reply...`);
  const showActions = $derived(focused || value.trim().length > 0);
  reportUnsavedText(() => !!value.trim());
  const canSend = $derived(Boolean(value.trim()) && !saving);

  async function submit(withKeyboard: boolean): Promise<void> {
    if (!canSend) return;
    const text = value.trim();
    if (!text) return;
    await onSubmit(text);
    if (withKeyboard) {
      await tick(); // it can't have the focus while it saves
      textareaEl?.focus();
      return;
    }
    focused = false;
    textareaEl?.blur();
  }

  function cancel(): void {
    value = '';
    focused = false;
    textareaEl?.blur();
  }

  function onFocusOut(event: FocusEvent): void {
    const next = event.relatedTarget as Node | null;
    if (event.currentTarget instanceof Node && next && event.currentTarget.contains(next)) return;
    focused = false;
  }

  function onKeyDown(e: KeyboardEvent): void {
    if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) {
      e.preventDefault();
      void submit(true);
    }
    if (e.key === 'Escape') {
      e.preventDefault();
      textareaEl?.blur();
    }
  }
</script>

{#if variant === 'inline'}
  <div class="flex items-start gap-2" onfocusin={() => (focused = true)} onfocusout={onFocusOut}>
    <CommentAuthorAvatar {authorName} {authorId} size="md" class="mt-1.5 shrink-0" />
    <Textarea
      {autofocus}
      bind:ref={textareaEl}
      bind:value
      placeholder={replyPlaceholder}
      rows={1}
      dir="auto"
      disabled={saving}
      class="min-h-9 max-h-40 flex-1 overflow-y-auto py-[7px] text-sm leading-5 md:text-sm"
      onkeydown={onKeyDown}
    />
    <Button
      variant="default"
      size="icon"
      class="size-9 max-h-9 max-w-9 min-h-9 min-w-9 shrink-0"
      icon="i-mdi-send"
      aria-label={$t`Reply`}
      onclick={(e) => void submit(e.detail === 0)}
      disabled={!canSend}
      loading={saving}
    />
  </div>
{:else}
  <div class="flex items-start gap-2" onfocusin={() => (focused = true)} onfocusout={onFocusOut}>
    <CommentAuthorAvatar {authorName} {authorId} size="md" class="mt-1 shrink-0" />
    <div class="flex flex-1 flex-col gap-1.5">
      <Textarea
        {autofocus}
        bind:ref={textareaEl}
        bind:value
        placeholder={replyPlaceholder}
        rows={1}
        dir="auto"
        disabled={saving}
        class="min-h-8 max-h-40 overflow-y-auto py-1.5 text-sm"
        onkeydown={onKeyDown}
      />
      {#if showActions}
        <div class="flex justify-end gap-1.5">
          <Button variant="outline" size="sm" onclick={cancel} disabled={saving}>
            {$t`Cancel`}
          </Button>
          <Button size="sm" onclick={(e) => void submit(e.detail === 0)} disabled={!canSend} loading={saving}>
            {$t`Reply`}
          </Button>
        </div>
      {/if}
    </div>
  </div>
{/if}
