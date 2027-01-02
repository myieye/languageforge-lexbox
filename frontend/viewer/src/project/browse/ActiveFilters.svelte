<script lang="ts">
  import {plural, t} from 'svelte-i18n-lingui';
  import {tick} from 'svelte';
  import {Icon} from '$lib/components/ui/icon';
  import {shortLabel} from '$lib/writing-system/short-label';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt, tvt} from '$lib/views/view-text';
  import {semanticDomainLabel} from '$project/data/semantic-domains';
  import {useCustomFieldService, useWritingSystemService} from '$project/data';
  import {isCustomFieldId} from '$lib/views/custom-fields';
  import {useMorphTypesService} from '$project/data/morph-types.svelte';
  import {MORPH_TYPE_GROUPS} from '$project/data/morph-type-groups';
  import {useBrowseState} from './browse-state.svelte';
  import {commentOptions} from './filter/CommentSelect.svelte';
  import {missingOptions} from './filter/MissingSelect.svelte';
  import {isNoFilter, offeredMorphTypes, sameFilter, viewDefaultMorphTypeFilter, type MorphTypeFilter} from './filter/morph-type-filter';
  import {opsFor} from './filter/OpFilter.svelte';
  import {filterFieldConfig} from './filter/filter-fields';
  import {isEmptyOp} from './filter/field-filter';
  import {morphTypesOf} from './list-query';

  const {onAllRemoved}: {onAllRemoved: () => void} = $props();

  const browseState = useBrowseState();
  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const morphTypesService = useMorphTypesService();
  const customFieldService = useCustomFieldService();

  const view = $derived(viewService.currentView);
  const filters = $derived(browseState.query.filters);

  function nameOf(item: {name: Parameters<typeof writingSystemService.pickBestAlternative>[0]}): string {
    return writingSystemService.pickBestAlternative(item.name, 'analysis') || $t`Untitled`;
  }

  // Kinds that aren't offered are left out, as in MorphTypeSelect
  function morphTypesLabel(filter: Exclude<MorphTypeFilter, 'all'>): string {
    const listed = offeredMorphTypes(filter, morphTypesService);
    const chosen = listed.filter(({kind}) => filter.includes(kind));
    const group = MORPH_TYPE_GROUPS.find(({kinds}) =>
      chosen.length && chosen.every(({kind}) => kinds.includes(kind)) && chosen.length === listed.filter(({kind}) => kinds.includes(kind)).length);
    if (group) return $t(group.label);
    if (chosen.length && chosen.length <= 3) return chosen.map(nameOf).join(', ');
    return $plural(chosen.length || filter.length, {one: '# morph type', other: '# morph types'});
  }

  const customField = $derived(customFieldService.searchable.find(({fieldId}) => fieldId === filters.field));
  const fieldLabel = $derived.by(() => {
    if (isCustomFieldId(filters.field)) return customField?.label;
    const {label, ws} = filterFieldConfig(filters.field);
    const name = pt($tvt(label), view);
    if (!filters.fieldWs?.length) return name;
    const offered = writingSystemService.pickWritingSystems(ws);
    return `${name} (${offered.filter(({wsId}) => filters.fieldWs!.includes(wsId)).map(ws => shortLabel(ws, offered)).join(', ')})`;
  });
  const fieldEntity = $derived(isCustomFieldId(filters.field) ? customField?.entity : filterFieldConfig(filters.field).entity);

  /** The same filters as hasUserFilters() counts */
  const active = $derived.by(() => {
    const list: {label: string, wraps?: boolean, remove: () => void}[] = [];
    const morphTypes = morphTypesOf(filters, view.base);
    if (morphTypes !== 'all' && !isNoFilter(morphTypes) && !sameFilter(morphTypes, viewDefaultMorphTypeFilter(view.base))) {
      // 'all', as clearedFilters() does, so that it brings back every entry it took away
      list.push({label: morphTypesLabel(morphTypes), remove: () => filters.morphTypes = {base: view.base, filter: 'all'}});
    }
    if (filters.semanticDomain) {
      const domain = semanticDomainLabel(filters.semanticDomain, writingSystemService) || $t`Untitled`;
      list.push({label: filters.includeSubDomains ? $t`${domain} and subdomains` : domain, remove: () => filters.semanticDomain = undefined});
    }
    if (filters.partOfSpeech) list.push({label: nameOf(filters.partOfSpeech), remove: () => filters.partOfSpeech = undefined});
    if (filters.publication) list.push({label: nameOf(filters.publication), remove: () => filters.publication = undefined});
    const missing = missingOptions.find(({id}) => id === filters.missing);
    if (missing) list.push({label: $t`Missing: ${pt($tvt(missing.label), view)}`, remove: () => filters.missing = undefined});
    const comments = commentOptions.find(({id}) => id === filters.comments);
    if (comments) list.push({label: $t(comments.label), remove: () => filters.comments = undefined});
    if (filters.needsReview) list.push({label: $t`To review`, remove: () => filters.needsReview = undefined});
    const op = opsFor(fieldEntity ?? 'entry').find(({value}) => value === filters.fieldOp);
    const opLabel = op ? pt($tvt(op.label), view) : '';
    if (fieldLabel && isEmptyOp(filters.fieldOp)) {
      list.push({label: `${fieldLabel}: ${opLabel}`, wraps: true, remove: () => Object.assign(filters, {fieldOp: 'contains', fieldText: ''})});
    } else if (fieldLabel && filters.fieldText) {
      list.push({label: `${fieldLabel}: ${opLabel} “${filters.fieldText}”`, remove: () => filters.fieldText = ''});
    }
    return list;
  });

  let listElem = $state<HTMLElement>();
  async function remove(index: number) {
    active[index].remove();
    await tick();
    if (!active.length) return onAllRemoved();
    // The pressed button is gone, so the one that took its place gets the focus
    const buttons = listElem?.querySelectorAll('button');
    buttons?.[Math.min(index, buttons.length - 1)]?.focus();
  }
</script>

{#if active.length}
  <ul bind:this={listElem} class="mb-2 mx-0.5 flex flex-wrap gap-1" aria-label={$t`Filters`} data-testid="active-filters">
    {#each active as {label, wraps}, index (index)}
      <li class="max-w-full">
        <button type="button" onclick={() => remove(index)} aria-label={$t`Remove filter: ${label}`} title={label}
          class="flex max-w-full items-center gap-1 rounded-3xl bg-secondary text-secondary-foreground ps-2.5 pe-1.5 py-1 max-md:py-1.5 text-xs hover:bg-secondary/80 outline-none focus-visible:ring-[3px] focus-visible:ring-ring/50">
          <!-- Without its end, “Is empty in a meaning” would say something else -->
          <bdi class={['min-w-0 text-start', wraps ? 'wrap-anywhere' : 'truncate']}>{label}</bdi>
          <Icon icon="i-mdi-close" class="size-3.5 shrink-0" />
        </button>
      </li>
    {/each}
  </ul>
{/if}
