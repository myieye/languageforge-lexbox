<script lang="ts" module>
  import {type Snippet} from 'svelte';

  export type ItemListItemProps<T> = {
    item: T;
    items: T[];
    readonly: boolean;
    orderable?: boolean;
    getDisplayName: (item: T) => string | undefined;
    /** Shown less prominently after the name */
    getDetail?: (item: T) => string | undefined;
    /** Markup in place of the plain display name. In full: wrapped instead of cut off */
    label?: Snippet<[item: T, full?: boolean]>;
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

  let {
    item,
    items = $bindable(),
    readonly,
    orderable = false,
    getDisplayName,
    getDetail,
    label,
    onchange,
    menuItems,
    onMenuClose,
  } : ItemListItemProps<T> = $props();

  const displayName = $derived(getDisplayName(item) || '–');
  const detail = $derived(getDetail?.(item));

  let trigger = $state<HTMLElement | null>(null);
  let isCutOff = $state(false);

  function checkIfCutOff() {
    isCutOff = [...trigger?.querySelectorAll('.truncate') ?? []].some(part => part.scrollWidth > part.clientWidth);
  }

  function remove(item: T): void {
    items = items.filter((_item) => _item !== item);
    onchange?.(items);
  }
</script>

<DropdownMenu.Root onOpenChange={(open) => open ? checkIfCutOff() : onMenuClose?.()}>
  <!-- The parts of a label are separate boxes, which would put spaces between them in the accessible name -->
  <DropdownMenu.Trigger bind:ref={trigger} aria-label={[displayName, detail].filter(Boolean).join(' ')}
    class={badgeVariants({ class: 'max-w-full space-x-2 pr-1 text-sm' })}>
    {#if label}
      {@render label(item)}
    {:else}
      <span class="truncate" dir="auto" title={displayName}>{displayName}</span>
    {/if}
    {#if detail}
      <!-- Gives way before the name does -->
      <span class="min-w-12 shrink-[999] truncate font-normal opacity-80" dir="auto" title={detail}>{detail}</span>
    {/if}
    <Icon icon="i-mdi-dots-vertical" class="shrink-0" />
  </DropdownMenu.Trigger>
  <DropdownMenu.Content>
    <DropdownMenu.Group>
      {#if isCutOff}
        <!-- A touch screen has no tooltip -->
        <DropdownMenu.GroupHeading class="max-w-80 wrap-anywhere">
          {#if label}{@render label(item, true)}{:else}{displayName}{/if}
          {#if detail}<span class="font-normal">{detail}</span>{/if}
        </DropdownMenu.GroupHeading>
      {/if}
      <DropdownMenu.Group>
        {@render menuItems?.(item)}
      </DropdownMenu.Group>
      {#if !readonly}
        <DropdownMenu.Group>
          {#if orderable}
          <DropdownMenu.Sub>
            <Reorderer.Root {item} bind:items {getDisplayName} {onchange}>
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
