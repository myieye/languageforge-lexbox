<script lang="ts" module>
  import {SortField} from '$lib/dotnet-types';
  import {msg} from 'svelte-i18n-lingui';
  import {pt, tvt, vt} from '$lib/views/view-text';
  import type {IconClass} from '$lib/icon-class';
  import {GLOSS_SORT, type ListSortField, type SortDirection} from './options';

  const sortLabels = {
    [SortField.SearchRelevance]: {asc: msg`Best match`, desc: msg`Best match`},
    [SortField.Headword]: {asc: vt(msg`Headword A-Z`, msg`Word A-Z`), desc: vt(msg`Headword Z-A`, msg`Word Z-A`)},
    [GLOSS_SORT]: {asc: msg`Gloss A-Z`, desc: msg`Gloss A-Z`},
  } as const;

  // On the button the icon shows the direction, and a narrow list has no room for more.
  const shortLabels = {
    [SortField.SearchRelevance]: msg`Best match`,
    [SortField.Headword]: vt(msg`Headword`, msg`Word`),
    [GLOSS_SORT]: msg`Gloss`,
  } as const;

  const sortIcons: Partial<Record<ListSortField, Partial<Record<SortDirection, IconClass>>>> = {
    [SortField.Headword]: {
      asc: 'i-mdi-sort-alphabetical-ascending',
      desc: 'i-mdi-sort-alphabetical-descending'
    },
    [GLOSS_SORT]: {asc: 'i-mdi-sort-alphabetical-ascending'},
  };
</script>

<script lang="ts">
  import {t} from 'svelte-i18n-lingui';
  import {badgeVariants} from '$lib/components/ui/badge';
  import * as ResponsiveMenu from '$lib/components/responsive-menu';
  import {cn} from '$lib/utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {Icon} from '$lib/components/ui/icon';
  import {sortOptions, type SortChoice} from './options';
  import {Button, buttonVariants} from '$lib/components/ui/button';

  type Props = {
    /** Undefined = auto */
    choice?: SortChoice;
    autoField: SortField;
  };

  let {
    choice = $bindable(),
    autoField,
  }: Props = $props();

  const viewService = useViewService();
  const shown = $derived<SortChoice>(choice ?? {field: autoField, dir: 'asc'});
</script>

<ResponsiveMenu.Root>
  <ResponsiveMenu.Trigger class={cn(buttonVariants({variant: 'secondary', size: 'xs'}), badgeVariants({ variant: 'secondary' }), 'border-none h-7')}>
    {#snippet child({props})}
      <Button {...props}
        data-testid="sort-menu-trigger"
        aria-label={pt($tvt(sortLabels[shown.field][shown.dir]), viewService.currentView)}
        icon={sortIcons[shown.field]?.[shown.dir] ?? 'i-mdi-arrow-down'}
        iconProps={{ class: 'size-4' }}>
        {pt($tvt(shortLabels[shown.field]), viewService.currentView)}
      </Button>
    {/snippet}
  </ResponsiveMenu.Trigger>
  <ResponsiveMenu.Content align="start">
    <ResponsiveMenu.Item
        onSelect={() => choice = undefined}
        class={cn(!choice && 'bg-muted')}
        >
        {$t`Auto`}
        <span class="text-muted-foreground ml-auto">
          ({pt($tvt(sortLabels[autoField].asc), viewService.currentView)})
        </span>
    </ResponsiveMenu.Item>
    {#each sortOptions as option (option)}
      {@const icon = sortIcons[option.field]?.[option.dir]}
      <ResponsiveMenu.Item
        onSelect={() => choice = {...option}}
        class={cn(choice?.field === option.field && choice.dir === option.dir && 'bg-muted')}
        >
        {#if icon}
          <Icon {icon} />
        {/if}
        {pt($tvt(sortLabels[option.field][option.dir]), viewService.currentView)}
      </ResponsiveMenu.Item>
    {/each}
  </ResponsiveMenu.Content>
</ResponsiveMenu.Root>
