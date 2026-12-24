<script lang="ts" module>
  import {type Snippet} from 'svelte';
  import type {LinkName} from './link-name.svelte';

  export type ItemListItemProps<T> = {
    item: T;
    items: T[];
    readonly: boolean;
    orderable?: boolean;
    getLinkName: (item: T) => LinkName;
    /** Shown less prominently after the name */
    getDetail?: (item: T) => string | undefined;
    onchange?: (value: T[]) => void;
    menuItems?: Snippet<[T]>;
    onMenuClose?: () => void;
  };
</script>

<script lang="ts" generics="T">
  import {t} from 'svelte-i18n-lingui';
  import {Icon} from '$lib/components/ui/icon';
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import {badgeVariants} from '$lib/components/ui/badge';
  import * as Reorderer from '$lib/components/reorderer';
  import LinkLabel from './LinkLabel.svelte';
  import {linkText} from './link-name.svelte';

  let {
    item,
    items = $bindable(),
    readonly,
    orderable = false,
    getLinkName,
    getDetail,
    onchange,
    menuItems,
    onMenuClose,
  } : ItemListItemProps<T> = $props();

  const linkName = $derived(getLinkName(item));
  const displayName = $derived(linkText(linkName) || '–');
  const detail = $derived(getDetail?.(item));

  function remove(item: T): void {
    items = items.filter((_item) => _item !== item);
    onchange?.(items);
  }
</script>

<DropdownMenu.Root onOpenChange={(open) => open || onMenuClose?.()}>
  <DropdownMenu.Trigger class={badgeVariants({ class: 'max-w-full space-x-2 pr-1 text-sm' })}>
    <span class="flex min-w-0 truncate" title={displayName}>
      <LinkLabel name={linkName} />
    </span>
    {#if detail}
      <!-- Gives way before the name does -->
      <span class="min-w-12 shrink-[999] truncate font-normal opacity-80" title={detail}>{detail}</span>
    {/if}
    <Icon icon="i-mdi-dots-vertical" class="shrink-0" />
  </DropdownMenu.Trigger>
  <DropdownMenu.Content>
    <DropdownMenu.Group>
      <!-- The button can cut the name off, and a phone has no tooltip -->
      <DropdownMenu.GroupHeading class="line-clamp-5 max-w-72 wrap-break-word font-normal">
        {displayName}{#if detail}<span class="block text-muted-foreground">{detail}</span>{/if}
      </DropdownMenu.GroupHeading>
      <DropdownMenu.Group>
        {@render menuItems?.(item)}
      </DropdownMenu.Group>
      {#if !readonly}
        <DropdownMenu.Group>
          {#if orderable}
          <DropdownMenu.Sub>
            <Reorderer.Root {item} bind:items getDisplayName={(item) => linkText(getLinkName(item))} {onchange}>
              <Reorderer.Trigger>
                {#snippet child({arrowIcon, props})}
                  <DropdownMenu.SubTrigger {...props}>
                    <Icon icon={arrowIcon} />
                    {$t`Move`}
                  </DropdownMenu.SubTrigger>
                {/snippet}
              </Reorderer.Trigger>
              <DropdownMenu.SubContent>
                <Reorderer.ItemList />
              </DropdownMenu.SubContent>
            </Reorderer.Root>
          </DropdownMenu.Sub>
          {/if}
          <DropdownMenu.Item class="cursor-pointer" onSelect={() => remove(item)}>
            <Icon icon="i-mdi-trash-can-outline" />
            {$t`Remove`}
          </DropdownMenu.Item>
        </DropdownMenu.Group>
      {/if}
    </DropdownMenu.Group>
  </DropdownMenu.Content>
</DropdownMenu.Root>
