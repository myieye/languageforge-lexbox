<script lang="ts">
  import {unwrittenName} from '$lib/components/dictionary/unwritten-word';
  import * as Editor from '$lib/components/editor';
  import {type IActivityChangeInfo, type IChangeContext, type IChangeEntity, type IEntry, type IExampleSentence, type ISense, type IVariant} from '$lib/dotnet-types';
  import type {IReviewMark} from '$lib/dotnet-types/generated-types/MiniLcm/Models/IReviewMark';
  import {T, t} from 'svelte-i18n-lingui';
  import {formatJsonForUi} from './utils';
  import {useViewService} from '$lib/views/view-service.svelte';
  import Headwords from '$lib/components/dictionary/Headwords.svelte';
  import DiffEntryPrimitive from '$lib/entry-editor/diff-view/DiffEntryPrimitive.svelte';
  import DiffSensePrimitive from '$lib/entry-editor/diff-view/DiffSensePrimitive.svelte';
  import DiffExamplePrimitive from '$lib/entry-editor/diff-view/DiffExamplePrimitive.svelte';
  import DiffFieldRows from '$lib/entry-editor/diff-view/DiffFieldRows.svelte';
  import DiffMultiSelect from '$lib/entry-editor/diff-view/DiffMultiSelect.svelte';
  import DiffNoVisibleChanges from '$lib/entry-editor/diff-view/DiffNoVisibleChanges.svelte';
  import {diffRowsFor, type ObjectType} from '$lib/entry-editor/diff-view/diff-fields';
  import DiffAnchor from '$lib/entry-editor/diff-view/DiffAnchor.svelte';
  import {entryAnchor, exampleAnchor, objectAnchor, senseAnchor, type AnchorText} from '$lib/entry-editor/diff-view/anchor-text';
  import {useVariantTypeNames, useWritingSystemService} from '$project/data';
  import ActivityChangeHeader from './ActivityChangeHeader.svelte';
  import {senseInEntry, senseLabel} from '$lib/entry-editor/sense-ref';
  import {changeLabel} from './change-labels';
  import {changeBadge, changeKind, EVERYONE_VIEW_ASSIGNMENT_ID, headwordMovedOn, isLink, isReorder, linkEnds, oncePerEntry, parentCrumb} from './change-header';
  import {pt, tvt} from '$lib/views/view-text';
  import {existing, type SinceThen} from './since-then';
  import {cn} from '$lib/utils';
  import {useFeatures} from '$lib/services/feature-service';
  import RestoreEntryButton from '$lib/restore/RestoreEntryButton.svelte';
  import RestoreNote from '$lib/restore/RestoreNote.svelte';
  import {useMergedInto} from '$lib/merge/merge-undo.svelte';
  import RestorePartButton from '$lib/restore/RestorePartButton.svelte';
  import {navigate, useRouter} from 'svelte-routing';
  import {entryBrowseParams} from '$lib/utils/search-params';

  type Props = {
    context: IChangeContext,
    /** The change itself, to tell a reorder from an edit */
    change?: IChangeEntity,
    /** The activity list's current names for what the change is about */
    info?: IActivityChangeInfo,
    /** Given for the Later changes tab: diffs the change's result against the entity as it is now */
    since?: SinceThen,
    /** For entry history inside the entry editor, where the change's entry is already open */
    hideEntryActions?: boolean,
    /** The commit merged this into another one, rather than only deleting it */
    isMerged?: boolean,
    /** Whether the change has left this device */
    synced?: boolean,
  }

  const { context, change, info, since, hideEntryActions = false, isMerged = false, synced = false }: Props = $props();

  const viewService = useViewService();
  const writingSystemService = useWritingSystemService();
  const variantTypeNames = useVariantTypeNames();

  const affectedEntry = $derived(context.affectedEntries.length === 1 ? context.affectedEntries[0] : undefined);

  // An edit to an already-deleted entity (one synced in from a client that didn't know about the delete) still
  // diffs: hiding it would hide that user's work.
  const editOfDeleted = $derived(!!context.previousSnapshot?.deletedAt && !!context.snapshot?.deletedAt);
  // No before means the commit created the entity, no after means it deleted it.
  const before = $derived(editOfDeleted ? context.previousSnapshot : existing(context.previousSnapshot));
  const after = $derived(editOfDeleted ? context.snapshot : existing(context.snapshot));
  const anySnapshot = $derived(context.snapshot ?? context.previousSnapshot);

  // What the diff compares: the change's before and after, or the result of the change and the entity now
  const diffBefore = $derived(since ? since.before : before);
  const diffAfter = $derived(since ? since.after : after);
  // Created or deleted whole: values show plain, the badge and an edge rule say which (see diffAdded)
  const gone = $derived(!!diffBefore && !diffAfter);
  const fresh = $derived(!diffBefore && !!diffAfter);

  const kind = $derived(changeKind(context.entityType));
  const reorder = $derived(isReorder(change));
  const showNote = $derived(!since && !reorder);
  // Later changes describes the entity as it stands now, not what this change did to it
  const ownBadge = $derived(anySnapshot && changeBadge(kind, {before, after, reorder, wasDeleted: !!context.previousSnapshot?.deletedAt}));
  const badge = $derived(since
    ? (since.status === 'deleted' ? 'deleted' : undefined)
    : ownBadge === 'deleted' && isMerged ? 'merged' : ownBadge);

  function sameName(name: string): AnchorText {
    return {before: name, after: name};
  }

  // The identity across the same span the diff shows
  const anchor = $derived.by((): AnchorText | undefined => {
    const currentView = viewService.currentView;
    switch (kind) {
      case 'entry': return entryAnchor(writingSystemService, currentView, diffBefore as IEntry | undefined, diffAfter as IEntry | undefined);
      case 'sense': return senseAnchor(writingSystemService, currentView, diffBefore as ISense | undefined, diffAfter as ISense | undefined);
      case 'example': return exampleAnchor(writingSystemService, currentView, diffBefore as IExampleSentence | undefined, diffAfter as IExampleSentence | undefined);
      case 'object':
        if (anySnapshot?.id === EVERYONE_VIEW_ASSIGNMENT_ID) return sameName($t`Default view`);
        return objectAnchor(writingSystemService, context.entityType as ObjectType, diffBefore, diffAfter);
      // The word that the mark is about: the mark itself has no name
      case 'reviewMark': return affectedEntry && entryAnchor(writingSystemService, currentView, affectedEntry, affectedEntry);
      default: return undefined;
    }
  });

  const link = $derived(linkEnds(kind, anySnapshot));
  const fromEntry = $derived(link && context.affectedEntries.find(e => e.id === link.from.id));
  const toEntry = $derived(link && context.affectedEntries.find(e => e.id === link.to.id));

  function live(e: IEntry | undefined): IEntry | undefined {
    return e && !e.deletedAt ? e : undefined;
  }
  const liveFrom = $derived(live(fromEntry));
  const liveTo = $derived(live(toEntry));

  // Something deleted, by this change or since, can't be edited or gone to
  const actionsEntry = $derived(isLink(kind) ? undefined : live(affectedEntry));

  const actions = $derived.by(() => {
    if (hideEntryActions) return [];
    const currentView = viewService.currentView;
    function headword(e: IEntry): string {
      return writingSystemService.viewBestHeadwordWithHomograph(e, currentView) || unwrittenName(e, writingSystemService.vernacular);
    }
    if (!isLink(kind)) return actionsEntry ? [{entryId: actionsEntry.id, headword: headword(actionsEntry)}] : [];
    const [from, to] = kind === 'variant' ? [
      {editLabel: $t`Edit variant`, goToLabel: $t`Go to variant`},
      {editLabel: pt($t`Edit main entry`, $t`Edit main word`, currentView), goToLabel: pt($t`Go to main entry`, $t`Go to main word`, currentView)},
    ] : [
      {editLabel: $t`Edit component`, goToLabel: $t`Go to component`},
      {editLabel: pt($t`Edit complex form`, $t`Edit whole word`, currentView), goToLabel: pt($t`Go to complex form`, $t`Go to whole word`, currentView)},
    ];
    // In the sentence's order
    return oncePerEntry([
      liveFrom && {entryId: liveFrom.id, headword: headword(liveFrom), ...from},
      liveTo && {entryId: liveTo.id, headword: headword(liveTo), ...to},
    ]);
  });

  const features = useFeatures();
  const restoreNoteId = $props.id();
  const missingEntry = $derived(kind === 'entry' && badge === 'deleted' && !since && !hideEntryActions && features.write && affectedEntry?.deletedAt
    ? affectedEntry
    : undefined);
  // A merged one has "Undo merge" instead
  const merged = useMergedInto(() => missingEntry?.id);
  const restorable = $derived(merged.state === 'deleted' ? missingEntry : undefined);
  const {base} = useRouter();
  const deletedPart = $derived((kind === 'sense' || kind === 'example') && badge === 'deleted' && !since && !hideEntryActions && features.write
    && context.currentSnapshot?.deletedAt ? context.currentSnapshot : undefined);
  const partNote = $derived({deletionSynced: synced, wordDeleted: !!affectedEntry?.deletedAt});
  const showPartNote = $derived(!!deletedPart && (partNote.deletionSynced || partNote.wordDeleted));

  const linkedSense = $derived.by(() => {
    const found = link && (senseInEntry(fromEntry, link.from.senseId) ?? senseInEntry(toEntry, link.to.senseId));
    if (!found) return undefined;
    if (found === 'deleted') return {deleted: true, label: pt($t`(deleted sense)`, $t`(deleted meaning)`, viewService.currentView)};
    const label = senseLabel(writingSystemService, viewService.currentView, found);
    return label ? {label: `(${label})`} : undefined;
  });

  // Not on Later changes, which already diffs against now. Only when the headword moved on, or it would repeat the anchor
  const now = $derived.by(() => {
    if (since || kind !== 'entry' || !before || !actionsEntry || !anchor) return undefined;
    const current = entryAnchor(writingSystemService, viewService.currentView, undefined, actionsEntry);
    return headwordMovedOn(anchor, current) ? actionsEntry : undefined;
  });

  const crumbs = $derived(isLink(kind) ? [] : parentCrumb(kind, info));

  const typesBefore = $derived(variantTypeRefs(before));
  const typesAfter = $derived(variantTypeRefs(after));
  function variantTypeRefs(variant: object | undefined): IVariant['types'] {
    return kind === 'variant' && variant ? (variant as IVariant).types : [];
  }
  // The comment and the "hide minor entry" flag of a link aren't shown anywhere yet
  const onlyHiddenVariantChanges = $derived(kind === 'variant' && !!before && !!after
    && typesBefore.map(type => type.id).join() === typesAfter.map(type => type.id).join());
</script>

{#snippet anchorIdentity()}
  <!-- The sense's current number, which can differ from its place when the change was made -->
  {#if kind === 'sense' && info?.sense?.number}{info.sense.number}&nbsp;·&nbsp;{/if}<DiffAnchor {...anchor} isSense={kind === 'sense'} />
{/snippet}

{#snippet commentIdentity()}
  {context.entityType === 'CommentThread' ? $t`Conversation` : $t({message: 'Comment', context: 'noun'})}
{/snippet}

{#snippet linkEnd(entry: IEntry | undefined, snapshotHeadword: string | undefined)}
  {@const liveEntry = live(entry)}
  <span class="text-lg font-semibold text-foreground">
    {#if liveEntry}
      <Headwords class="font-semibold" entry={liveEntry} placeholder={$t`Untitled`} />
    {:else}
      <span class="text-muted-foreground">{snapshotHeadword || (entry ? unwrittenName(entry, writingSystemService.vernacular) : $t`Untitled`)} <span class="text-base font-normal">{$t`(deleted)`}</span></span>
    {/if}
  </span>
{/snippet}

{#snippet senseSuffix(sense: {deleted?: boolean, label: string})}
  <span class={cn('ms-1', !sense.deleted && 'text-foreground')} data-testid="change-component-sense">
    {sense.label}
  </span>
{/snippet}

{#snippet linkIdentity()}
  <!-- Muted connector between equal-weight headwords: neither end of the link outranks the other -->
  <span class="wrap-break-word text-base font-normal text-muted-foreground">
    {#if kind === 'variant'}
    <T msg="# variant of #" cmt="A link between two dictionary entries: first # is the variant (e.g. another spelling, a dialect form or an irregular plural), second # is the main entry (a word plus maybe its sense)">
      {@render linkEnd(fromEntry, link?.from.headword)}
      {#snippet second()}{@render linkEnd(toEntry, link?.to.headword)}{#if linkedSense}{@render senseSuffix(linkedSense)}{/if}{/snippet}
    </T>
    {:else}
    <T msg="# part of #" cmt="A link between two dictionary entries: first # is the component (a word plus maybe its sense), second # is the complex form it belongs to">
      {@render linkEnd(fromEntry, link?.from.headword)}{#if linkedSense}{@render senseSuffix(linkedSense)}{/if}
      {#snippet second()}{@render linkEnd(toEntry, link?.to.headword)}{/snippet}
    </T>
    {/if}
  </span>
{/snippet}

{#snippet restoreButton()}
  {#if restorable}
    <RestoreEntryButton entryId={restorable.id}
                        headword={writingSystemService.viewBestHeadwordWithHomograph(restorable, viewService.currentView) || unwrittenName(restorable, writingSystemService.vernacular)}
                        describedby={synced ? restoreNoteId : undefined} />
  {:else if deletedPart}
    <RestorePartButton partId={deletedPart.id} size="xs" name={anchor?.before || $t`Untitled`}
                       describedby={showPartNote ? restoreNoteId : undefined}
                       onrestored={(entry) => navigate(`${$base.uri}/browse?${entryBrowseParams(entry.id)}`)} />
  {/if}
{/snippet}

{#snippet sinceNote()}
  {#if since}
    <p class="text-sm mb-2 text-muted-foreground">
      {#if since.status === 'deleted'}
        {$t`Compares the version right after this change with the last version before deletion.`}
      {:else}
        {$t`Compares the version right after this change with the current version.`}
      {/if}
    </p>
  {/if}
{/snippet}

<div class={cn(gone && 'diff-gone', fresh && 'diff-new')}>
  {#if anchor || link || kind === 'comment'}
    <div class="mb-3">
      <ActivityChangeHeader label={change ? pt($tvt(changeLabel(change, context)), viewService.currentView) : context.changeName} {crumbs} {badge} {actions} {now}
                            identity={link ? linkIdentity : kind === 'comment' ? commentIdentity : anchorIdentity}
                            restore={(restorable ?? deletedPart) && restoreButton} />
      {#if restorable && synced}
        <RestoreNote id={restoreNoteId} class="text-muted-foreground" />
      {:else if showPartNote}
        <RestoreNote id={restoreNoteId} part={partNote} class="text-muted-foreground" />
      {/if}
    </div>
  {/if}

  {#if !anySnapshot}
    <div class="text-muted-foreground p-4 text-center">
      {$t`Preview not available`}
    </div>
  {:else if kind === 'complexFormComponent'}
    <!-- The header says it all: which link, between which entries -->
  {:else if kind === 'variant'}
    {#if typesBefore.length || typesAfter.length}
      <div class="mb-1 text-sm text-muted-foreground">{$t`Variant types`}</div>
      <DiffMultiSelect before={typesBefore} after={typesAfter} sortValuesBy="selectionOrder"
        idSelector={(type) => type.id} labelSelector={(type) => variantTypeNames([type])[0] ?? '–'} />
    {/if}
    {#if onlyHiddenVariantChanges}
      <DiffNoVisibleChanges />
    {/if}
  {:else if kind === 'reviewMark'}
    <p>{#if (anySnapshot as IReviewMark).seen}{$t`Marked as reviewed`}{:else}{$t`Removed the reviewed mark`}{/if}</p>
  {:else if kind === 'unknown'}
    <div class="whitespace-pre-wrap font-mono text-sm">
      {formatJsonForUi(anySnapshot)}
    </div>
  {:else}
    {@render sinceNote()}
    <Editor.Root class={cn((gone || fresh) && 'border-s-2 ps-3', gone && 'border-destructive/40 dark:border-destructive/60', fresh && 'border-emerald-500/40 dark:border-emerald-500/60')}>
      <Editor.Grid>
        {#if kind === 'entry'}
          <DiffEntryPrimitive mode="changes" anchor={false} noVisibleChangesNote={showNote} before={diffBefore as IEntry | undefined} after={diffAfter as IEntry | undefined}/>
        {:else if kind === 'sense'}
          <DiffSensePrimitive mode="changes" anchor={false} noVisibleChangesNote={showNote} before={diffBefore as ISense | undefined} after={diffAfter as ISense | undefined}/>
        {:else if kind === 'example'}
          <DiffExamplePrimitive mode="changes" anchor={false} noVisibleChangesNote={showNote} before={diffBefore as IExampleSentence | undefined} after={diffAfter as IExampleSentence | undefined}/>
        {:else}
          <DiffFieldRows mode="changes" noVisibleChangesNote={showNote} rows={diffRowsFor(context.entityType) ?? {}} before={diffBefore} after={diffAfter}/>
        {/if}
      </Editor.Grid>
    </Editor.Root>
  {/if}
</div>
