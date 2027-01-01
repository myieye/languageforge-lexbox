<script lang="ts">
  import type {IEntry, ISense} from '$lib/dotnet-types';
  import {Icon} from '$lib/components/ui/icon';
  import {isAudioWs} from '$lib/utils/media-filename';
  import {entityConfig} from '$lib/views/entity-config';
  import {useViewService} from '$lib/views/view-service.svelte';
  import {pt, tvt} from '$lib/views/view-text';
  import {useMorphTypesService, morphTypeLabel} from '$project/data/morph-types.svelte';
  import {useCustomFieldService, usePublications, useWritingSystemService} from '$project/data';
  import {t} from 'svelte-i18n-lingui';
  import {knownGloss, leftOut, type LeftOut} from './add-meaning';

  /** What to know before the typed meaning is added to an existing word */
  const {id, entry, sense, target}: {id: string, entry: IEntry, sense?: ISense, target: IEntry} = $props();

  const writingSystemService = useWritingSystemService();
  const publications = usePublications();
  const customFieldService = useCustomFieldService();
  const morphTypes = useMorphTypesService();
  const viewService = useViewService();
  const view = $derived(viewService.currentView);

  const hasText = $derived(!!sense && !!(writingSystemService.firstGloss(sense) || writingSystemService.firstDef(sense)));
  const gloss = $derived(knownGloss(sense, target.senses));
  const lost = $derived(leftOut(entry, target, writingSystemService, publications.mainPublication?.id));

  function label(item: LeftOut): string {
    const field = item.field === 'customField'
      ? customFieldService.find(item.fieldId)?.label ?? $t`Custom field`
      : pt($tvt(entityConfig.entry[item.field].label), view);
    if (!('wsId' in item) || writingSystemService.vernacular.length < 2) return field;
    // As beside the field it was typed in
    const ws = writingSystemService.allWritingSystems().find(({wsId}) => wsId === item.wsId);
    return `${field} (${ws?.abbreviation || item.wsId})`;
  }

  function value(item: LeftOut): string {
    if (item.field === 'morphType') {
      const type = morphTypes.byKind(entry.morphType);
      return type ? morphTypeLabel(type, writingSystemService) : entry.morphType;
    }
    if (item.field === 'publishIn') {
      return entry.publishIn.filter(({id}) => item.publicationIds.includes(id))
        .map(({name}) => writingSystemService.pickBestAlternative(name, 'analysis')).join(', ');
    }
    return isAudioWs(item.wsId) ? $t`Recording` : item.text;
  }
</script>

<div {id} class="space-y-1.5 text-sm wrap-anywhere empty:hidden" data-testid="add-meaning-notice">
  {#if !hasText}
    <p class="text-muted-foreground">
      {pt($t`To add a sense to this entry, fill in a gloss or definition first.`, $t`To add a meaning to this word, fill in a gloss or definition first.`, view)}
    </p>
  {:else}
    {#if gloss}
      <p class="flex gap-1.5">
        <Icon icon="i-mdi-information-outline" class="size-5 shrink-0 text-muted-foreground" />
        <span>{pt($t`This entry already has a sense with the gloss "${gloss}".`, $t`This word already has a meaning with the gloss "${gloss}".`, view)}</span>
      </p>
    {/if}
    {#if lost.length}
      <div class="flex gap-1.5">
        <Icon icon="i-mdi-alert-outline" class="size-5 shrink-0 text-amber-600 dark:text-amber-400" />
        <div class="min-w-0">
          <p>{pt($t`Only the sense is added. This is left out:`, $t`Only the meaning is added. This is left out:`, view)}</p>
          <ul>
            {#each lost as item (item)}
              <li><span class="text-muted-foreground">{label(item)}:</span> {value(item)}</li>
            {/each}
          </ul>
        </div>
      </div>
    {/if}
  {/if}
</div>
