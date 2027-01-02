<script lang="ts">
  import AppBar from './AppBar.svelte';
  import flexLogo from '$lib/assets/flex-logo.png';
  import storybookIcon from '../stories/assets/storybook-icon.svg';
  import DevContent, {devModeToggle} from '$lib/layout/DevContent.svelte';
  import {
    useImportFwdataService,
    useProjectsService,
  } from '$lib/services/service-provider';
  import TroubleshootDialog from '$lib/troubleshoot/TroubleshootDialog.svelte';
  import ServersList from './ServersList.svelte';
  import {t} from 'svelte-i18n-lingui';
  import LocalizationPicker from '$lib/i18n/LocalizationPicker.svelte';
  import type {IProjectModel} from '$lib/dotnet-types';
  import {deleteProjectAndUnsaved, hasUnsavedOnDevice, localProjects as loadLocalProjects} from '$lib/open-project/unsaved-on-device';
  import ThemePicker from '$lib/components/ThemePicker.svelte';
  import {Button} from '$lib/components/ui/button';
  import FwLiteLogo from '$lib/components/FwLiteLogo.svelte';
  import * as ResponsiveMenu from '$lib/components/responsive-menu';
  import {Icon} from '$lib/components/ui/icon';
  import FeedbackDialog from '$lib/about/FeedbackDialog.svelte';
  import PrivacyDialog from '$lib/about/PrivacyDialog.svelte';
  import DeleteDialog from '$lib/entry-editor/DeleteDialog.svelte';
  import NewDictionaryDialog from './new-dictionary/NewDictionaryDialog.svelte';
  import FlagContent from '$lib/feature-flags/FlagContent.svelte';
  import NameDialog from '$lib/author/NameDialog.svelte';
  import {useLocalAuthorName} from '$lib/author/local-author-name.svelte';
  import {featureFlags} from '$lib/feature-flags/feature-flags.svelte';
  import HomeMessage from './HomeMessage.svelte';
  import HomeRow from './HomeRow.svelte';
  import HomeRowPlaceholders from './HomeRowPlaceholders.svelte';
  import HomeSectionHeading from './HomeSectionHeading.svelte';
  import {Loader} from './loader.svelte';
  import OpenFromFolderItem from './OpenFromFolderItem.svelte';
  import {docsUrl} from '$lib/updates/utils';
  import {guideStartPage} from '$project/guide-pages';
  import UpdateDialog from '$lib/updates/UpdateDialog.svelte';
  import WhatsNewDialog from '$lib/whats-new/WhatsNewDialog.svelte';
  import WhatsNewHomeRow from '$lib/whats-new/WhatsNewHomeRow.svelte';
  import {SYNC_DIALOG_QUERY_PARAM} from '../project/SyncDialog.svelte';
  import {markFirstScreenReady} from '$lib/first-screen';
  import {SvelteSet} from 'svelte/reactivity';

  const projectsService = useProjectsService();
  const importFwdataService = useImportFwdataService();
  const exampleProjectName = 'Example-Project';
  let createDemoProjectLoading = $state(false);

  async function createDemoProject() {
    try {
      createDemoProjectLoading = true;
      await projectsService.createDemoProject(exampleProjectName);
      await refreshProjects();
    } finally {
      createDemoProjectLoading = false;
    }
  }

  let newDictionaryDialog = $state<NewDictionaryDialog>();
  let nameDialog = $state<NameDialog>();
  const authorName = useLocalAuthorName();

  const deleting = new SvelteSet<string>();

  /** Its data couldn't be read, so its server isn't known */
  function mayBeOnLexbox(project: IProjectModel): boolean {
    return !project.server && (!project.id || project.lexbox);
  }

  async function deleteProject(project: IProjectModel) {
    if (!deleteDialog) throw new Error('Delete dialog not initialized');
    const syncDialogUrl = `/project/${project.code}/browse?${SYNC_DIALOG_QUERY_PARAM}=true`;
    if (!await deleteDialog.prompt($t`project`, $t`${project.name}`, {
      isDangerous: true,
      warning: await hasUnsavedOnDevice('crdt', project.code)
        ? $t`Some of what was typed or recorded here isn't saved in the project yet. It will be deleted too. To save it, whoever typed or recorded it has to open the project first.`
        : undefined,
      details: project.server
        ? $t`Make sure your [changes are synced](${syncDialogUrl}) to Lexbox.`
        : mayBeOnLexbox(project)
          ? $t`FieldWorks Lite doesn't know if this project is on Lexbox. If this is the only copy, all its words will be lost.`
          : $t`This project isn't on Lexbox. If this is the only copy, all its words will be lost.`,
    })) return;
    deleting.add(project.code);
    try {
      await deleteProjectAndUnsaved(projectsService, project.code);
    } finally {
      await refreshProjects();
      deleting.delete(project.code);
    }
  }

  let importing = $state('');

  async function importFwDataProject(code: string) {
    if (importing) return;
    importing = code;
    try {
      await importFwdataService.import(code);
      await refreshProjects();
    } finally {
      importing = '';
    }
  }

  const localProjects = new Loader(async () =>
    (await loadLocalProjects(projectsService)).sort((p1, p2) => p1.name.localeCompare(p2.name)));
  const refreshProjects = () => localProjects.load();
  void refreshProjects().finally(markFirstScreenReady);

  const status = $derived.by(() => {
    if (!localProjects.value && localProjects.loading) return $t`Loading projects...`;
    if (deleting.size) return $t`Deleting...`;
    if (createDemoProjectLoading) return $t`Creating...`;
    if (importing) return $t`Importing...`;
  });

  let troubleshootDialog = $state<TroubleshootDialog>();

  let feedbackOpen = $state(false);
  let updateDialogOpen = $state(false);
  let whatsNewOpen = $state(false);
  let menuTrigger = $state<HTMLElement | null>(null);
  let privacyOpen = $state(false);

  let deleteDialog = $state<DeleteDialog>();
</script>

{#snippet projectIcon()}
  <FwLiteLogo/>
{/snippet}
{#snippet openArrow()}
  <Icon icon="i-mdi-chevron-right"/>
{/snippet}

<DeleteDialog bind:this={deleteDialog}/>
<NewDictionaryDialog bind:this={newDictionaryDialog}/>

<AppBar tabTitle={$t`Dictionaries`}>
  {#snippet title()}
    <div class="text-lg flex gap-2 items-center min-w-0">
      <FwLiteLogo {@attach devModeToggle} size={32}/>
      <h1 class="truncate">{$t`Dictionaries`}</h1>
    </div>
  {/snippet}

  {#snippet actions()}
    <div class="flex gap-1">
      {#if import.meta.env.DEV}
        <Button href="http://localhost:6006/" target="_blank"
                variant="ghost" size="icon" iconProps={{src: storybookIcon, alt: 'Storybook icon'}}/>
      {/if}
      <DevContent>
        <Button href="/sandbox" variant="ghost" size="icon" icon="i-mdi-test-tube" title="Sandbox"/>
        <Button href="/scalar" variant="ghost" size="icon" icon="i-mdi-api" target="_blank" title="API docs"/>
      </DevContent>
      <LocalizationPicker/>
      <ThemePicker />
      <ResponsiveMenu.Root>
        <ResponsiveMenu.Trigger bind:ref={menuTrigger}/>
        <ResponsiveMenu.Content>
          <!-- the name is first asked for where it's needed, so there's nothing to change before that -->
          {#if authorName.current || featureFlags.isDev}
            <ResponsiveMenu.Item onSelect={() => void nameDialog?.ask({fromMenu: true})} icon="i-mdi-account-edit">
              {$t`Your name`}
            </ResponsiveMenu.Item>
          {/if}
          <ResponsiveMenu.Item href={docsUrl(guideStartPage)} target="_blank" icon="i-mdi-book-open-page-variant">
            {$t`User guide`}
            <Icon icon="i-mdi-open-in-new" class="ms-auto size-4" />
          </ResponsiveMenu.Item>
          <ResponsiveMenu.Item onSelect={() => whatsNewOpen = true} icon="i-mdi-gift-outline">
            {$t`What's new`}
          </ResponsiveMenu.Item>
          <ResponsiveMenu.Item onSelect={() => updateDialogOpen = true} icon="i-mdi-update">
            {$t`Updates`}
          </ResponsiveMenu.Item>
          <ResponsiveMenu.Item onSelect={() => feedbackOpen = true} icon="i-mdi-message">
            {$t`Feedback & support`}
          </ResponsiveMenu.Item>
          <ResponsiveMenu.Item onSelect={() => privacyOpen = true} icon="i-mdi-shield-account-outline">
            {$t`Privacy`}
          </ResponsiveMenu.Item>
          <ResponsiveMenu.Item
            icon="i-mdi-help-circle"
            onSelect={() => troubleshootDialog?.open()}>
            {$t`Troubleshoot`}
          </ResponsiveMenu.Item>
        </ResponsiveMenu.Content>
      </ResponsiveMenu.Root>
      <WhatsNewDialog bind:open={whatsNewOpen} returnFocusTo={menuTrigger}/>
      <UpdateDialog bind:open={updateDialogOpen}/>
      <NameDialog bind:this={nameDialog}/>
      <FeedbackDialog bind:open={feedbackOpen}/>
      <PrivacyDialog bind:open={privacyOpen}/>
      <TroubleshootDialog bind:this={troubleshootDialog}/>
    </div>
    {/snippet}
</AppBar>
<main class="mx-auto md:w-full md:py-4 max-w-2xl">
  <div class="grow hidden md:block"></div>
  <div class="space-y-4 md:space-y-8">
    {#if localProjects.value}
      <WhatsNewHomeRow onOpen={() => whatsNewOpen = true} onHide={() => menuTrigger?.focus()}/>
      {#if !localProjects.value.length}
        <p class="mx-2 mt-4 md:mt-0">
          {$t`Is your dictionary on Lexbox? You can download it below. To look around first, create the example project.`}
        </p>
      {/if}
    {/if}
    <section>
      <HomeSectionHeading title={$t`Local`}>
        <Button icon="i-mdi-refresh"
                title={$t`Refresh local projects`}
                loading={localProjects.loading}
                size="icon"
                variant="ghost"
                onclick={() => void refreshProjects()}/>
      </HomeSectionHeading>
      <span role="status" class="sr-only">{status}</span>
      {#if localProjects.value}
        {#each localProjects.value.filter((p) => p.crdt) as project (project.code)}
          {@const row = {
            icon: projectIcon,
            title: project.name,
            code: project.code,
            subtitle: project.server ? $t`Syncs with ${project.server.displayName}` : mayBeOnLexbox(project) ? undefined : $t`Only on this device`,
          }}
          {#if deleting.has(project.code)}
            <HomeRow {...row} busy={$t`Deleting...`}/>
          {:else}
            <ResponsiveMenu.Root contextMenu>
              <ResponsiveMenu.Trigger>
                {#snippet child({props})}
                  <!-- tabindex: the menu's trigger takes itself out of the tab order -->
                  <HomeRow {...props} tabindex={0} {...row} action={openArrow} href={`/project/${project.code}`}/>
                {/snippet}
              </ResponsiveMenu.Trigger>
              <ResponsiveMenu.Content>
                <ResponsiveMenu.Item icon="i-mdi-bug" onSelect={() => troubleshootDialog?.open(project.code)}>
                  {$t`Troubleshoot`}
                </ResponsiveMenu.Item>
                <ResponsiveMenu.Item icon="i-mdi-delete" onSelect={() => void deleteProject(project)}>
                  {$t`Delete`}
                </ResponsiveMenu.Item>
              </ResponsiveMenu.Content>
            </ResponsiveMenu.Root>
          {/if}
        {/each}
        <DevContent>
          <HomeRow href="/testing/project-view" icon="i-mdi-test-tube" title="Test Project" action={openArrow}/>
        </DevContent>
        <FlagContent flag="new-dictionary">
          <HomeRow icon="i-mdi-book-plus-outline"
                   title={$t`New dictionary`}
                   subtitle={$t`Start an empty dictionary on this device`}
                   onclick={() => newDictionaryDialog?.openDialog()}/>
        </FlagContent>
        {#if !localProjects.value.some(p => p.name === exampleProjectName)}
          <HomeRow icon="i-mdi-book-plus-outline"
                   title={$t`Create example project`}
                   busy={createDemoProjectLoading ? $t`Creating...` : undefined}
                   onclick={() => void createDemoProject()}/>
        {/if}
        <OpenFromFolderItem {refreshProjects}/>
      {:else if localProjects.failed}
        <HomeMessage message={$t`The projects on this device couldn't be loaded.`}>
          <Button variant="secondary" icon="i-mdi-refresh" loading={localProjects.loading} onclick={() => void refreshProjects()}>
            {$t`Try again`}
          </Button>
        </HomeMessage>
      {:else}
        <HomeRowPlaceholders/>
      {/if}
    </section>
    {#if localProjects.value}
      <ServersList localProjects={localProjects.value} {refreshProjects}/>
      {#if localProjects.value.some((p) => p.fwdata)}
        <section>
          <HomeSectionHeading title={$t`Classic FieldWorks projects`}/>
          {#each localProjects.value.filter((p) => p.fwdata) as project (project.code)}
            <HomeRow href={`/fwdata/${project.code}`}
                     title={project.name}
                     code={project.code}
                     busy={importing === project.code ? $t`Importing...` : undefined}>
              {#snippet icon()}
                <Icon src={flexLogo} alt={$t`FieldWorks logo`}/>
              {/snippet}
              {#snippet extra()}
                <DevContent invisible>
                  <Button icon="i-mdi-book-arrow-left-outline"
                          size="icon"
                          variant="ghost"
                          title={$t`Import`}
                          disabled={!!importing}
                          onclick={() => void importFwDataProject(project.code)}/>
                </DevContent>
              {/snippet}
            </HomeRow>
          {/each}
        </section>
      {/if}
    {/if}
  </div>

  <div class="md:grow-2"></div>

  <p class="text-center text-xs text-muted-foreground px-4 py-6">
    {$t`FieldWorks Lite collects usage data to help us improve it.`}
    <button class="text-primary underline underline-offset-4 hover:no-underline" onclick={() => privacyOpen = true}>
      {$t`Learn more`}
    </button>
  </p>
</main>
