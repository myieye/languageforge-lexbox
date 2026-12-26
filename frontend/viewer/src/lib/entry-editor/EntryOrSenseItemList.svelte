<script lang="ts" generics="T">
  import type {Snippet} from 'svelte';
  import * as DropdownMenu from '$lib/components/ui/dropdown-menu';
  import { Icon } from '$lib/components/ui/icon';
  import {t} from 'svelte-i18n-lingui';
  import LinkLabel from './LinkLabel.svelte';
  import {linkLabel, type LinkLabelParts} from './sense-ref';
  import ItemList, { type ItemListProps } from './ItemList.svelte';

  import { Link } from 'svelte-routing';
  import {pt} from '$lib/views/view-text';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {useMultiWindowService} from '$lib/services/multi-window-service';
  import {entryBrowseParams} from '$lib/utils/search-params';

  const viewService = useViewService();
  const multiWindowService = useMultiWindowService();

  interface Props extends Omit<ItemListProps<T>, 'getDisplayName' | 'label' | 'menuItems'> {
    getEntryId: (item: T) => string;
    getLabel: (item: T) => LinkLabelParts;
    /** More menu items, after the ones that open the entry */
    extraMenuItems?: Snippet<[T]>;
  }

  let { items = $bindable(), getEntryId, getLabel, extraMenuItems, ...rest }: Props = $props();
</script>

<ItemList
  bind:items
  {...rest}
  getDisplayName={(item) => linkLabel(getLabel(item))}>
  {#snippet label(item, full)}
    {@const parts = getLabel(item)}
    <LinkLabel parts={linkLabel(parts) ? parts : {headword: '–'}} {full} />
  {/snippet}
  {#snippet menuItems(entry)}
    {@const entryId = getEntryId(entry)}
    <DropdownMenu.Item class="cursor-pointer">
      {#snippet child({props})}
        <Link {...props} to="browse?{entryBrowseParams(entryId)}">
          <Icon icon="i-mdi-book-arrow-right-outline" />
          {$t`Go to ${pt($t`Entry`, $t`Word`, viewService.currentView)}`}
        </Link>
      {/snippet}
    </DropdownMenu.Item>
    {#if multiWindowService}
      <DropdownMenu.Item class="cursor-pointer" onclick={() => multiWindowService.openEntryInNewWindow(entryId)}>
        <Icon icon="i-mdi-open-in-new" />
        {$t`Open in new Window`}
      </DropdownMenu.Item>
    {/if}
    {@render extraMenuItems?.(entry)}
  {/snippet}
</ItemList>
