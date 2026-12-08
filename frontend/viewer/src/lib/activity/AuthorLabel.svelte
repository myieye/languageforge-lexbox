<script lang="ts">
  import {T, t} from 'svelte-i18n-lingui';
  import {Icon} from '$lib/components/ui/icon';
  import {cn} from '$lib/utils';
  import flexLogo from '$lib/assets/flex-logo.png';
  import {FIELDWORKS_AUTHOR_KEY, SYSTEM_AUTHOR_KEY, UNKNOWN_AUTHOR_KEY, authorFilterKey, wellKnownAuthorKeyToLabel, type CommitPlugin} from './utils';
  import {useAuthorColors} from './author-color-service.svelte';

  const authorColors = useAuthorColors();

  let {authorId, authorName, plugin, class: className}: {
    authorId?: string;
    authorName?: string;
    plugin?: CommitPlugin;
    class?: string;
  } = $props();

  const key = $derived(authorFilterKey({authorId, authorName}));
  // Well-known authors (System) get a translated label; FieldWorks and people fall back to their stored name.
  const label = $derived(wellKnownAuthorKeyToLabel(key) ?? authorName);
  const pluginName = $derived(plugin?.name?.trim());
</script>

<!-- Icon trails the name in every case (consistent side): FieldWorks → its logo, System → a cog, a person →
     a person icon in their author colour (an at-a-glance "who"). Unknown → a muted person. -->
<span class={cn('inline-flex items-center gap-1', className)}>
  {#if key === UNKNOWN_AUTHOR_KEY}
    <span class="italic opacity-75 truncate">{$t`Unknown`}</span>
  {:else}
    <span class="truncate">{label}</span>
  {/if}
  {#if key === FIELDWORKS_AUTHOR_KEY}
    <Icon class="size-5 shrink-0" src={flexLogo} alt={$t`FieldWorks logo`} />
  {:else if key === SYSTEM_AUTHOR_KEY}
    <Icon icon="i-mdi-cog" class="size-4 shrink-0" />
  {:else if key === UNKNOWN_AUTHOR_KEY}
    <Icon icon="i-mdi-account-circle" class="size-4 shrink-0 text-muted-foreground" />
  {:else}
    <Icon icon="i-mdi-account-circle" class="size-4 shrink-0 {authorColors.colorFor({authorId, authorName}).icon}" />
  {/if}
  {#if plugin}
    <span class="inline-flex min-w-0 items-center gap-1 font-normal" title={pluginName ? $t`Plugin: ${pluginName}` : undefined}>
      {#if pluginName}
        <T msg="via #" cmt="# is the name of a plugin (a small tool made by the team) that the person named just before used to make this change, e.g. 'Pat via Word importer'"><bdi class="min-w-0 truncate">{pluginName}</bdi></T>
      {:else}
        {$t`via a plugin`}
      {/if}
      <Icon icon="i-mdi-puzzle" class="size-4 shrink-0" aria-hidden="true" />
    </span>
  {/if}
</span>
