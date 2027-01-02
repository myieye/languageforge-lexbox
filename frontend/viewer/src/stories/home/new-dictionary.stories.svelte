<script module lang="ts">
  import {setupServiceProvider} from '$lib/services/service-provider';
  import {defineMeta} from '@storybook/addon-svelte-csf';
  import {expect, screen, userEvent, waitFor} from 'storybook/test';
  import NewDictionaryStory, {createProject} from './NewDictionaryStory.svelte';

  const {Story} = defineMeta({title: 'home/new-dictionary'});
  setupServiceProvider();

  async function openPicker(field: string) {
    // The label's text also names the drawer or popover
    await userEvent.click(await screen.findByRole('combobox', {name: field}));
    return await screen.findByPlaceholderText('Search by language name or code');
  }

  async function choose(field: string, search: string, language: RegExp) {
    await userEvent.type(await openPicker(field), search);
    await userEvent.click(await screen.findByRole('option', {name: language}));
    await waitFor(() => expect(screen.queryByPlaceholderText('Search by language name or code')).toBeNull());
  }

  async function create() {
    await userEvent.click(await screen.findByRole('button', {name: 'Create dictionary'}));
  }

  async function expectCreated(...args: Parameters<typeof createProject>) {
    await expect(createProject).toHaveBeenCalledTimes(1);
    await expect(createProject).toHaveBeenCalledWith(...args);
  }
</script>
<script lang="ts">
  import StoryState from '../StoryState.svelte';
</script>

<Story name="Start a dictionary" play={async () => {
  await choose('Language of the words', 'sena', /Mozambique/);
  await expect(await screen.findByText('Mozambique')).toBeVisible();
  await expect(screen.getByLabelText('Dictionary name')).toHaveValue('Sena');
  await userEvent.type(screen.getByLabelText('Dictionary name'), ' words');

  // a language that is chosen later doesn't replace a name that was typed
  await choose('Language of the words', 'malawi', /swk/);
  await expect(screen.getByLabelText('Dictionary name')).toHaveValue('Sena words');

  await choose('Language of the meanings', 'pt', /Portuguese/);
  await create();
  await expectCreated('Sena words', {code: 'swk', name: 'Sena, Malawi'}, {code: 'pt', name: 'Portuguese'}, undefined);
}}>
  <StoryState channel="" authorName="Pat">
    <NewDictionaryStory />
  </StoryState>
</Story>

<Story name="A language without a code" play={async () => {
  await userEvent.type(await openPicker('Language of the words'), 'My village');
  await expect(await screen.findByText(/^No languages found/)).toBeVisible();
  await userEvent.click(screen.getByRole('button', {name: "My language isn't listed"}));
  await expect(await screen.findByLabelText('Language name')).toHaveValue('My village');
  await expect(screen.getByText(/qaa-x-myvillag/)).toBeVisible();
  await userEvent.keyboard('{Enter}');
  await waitFor(() => expect(screen.getByLabelText('Dictionary name')).toHaveValue('My village'));
  await expect(createProject).not.toHaveBeenCalled(); // Enter only chose the language

  await create();
  await expectCreated('My village', {code: 'qaa-x-myvillag', name: 'My village'}, {code: 'en', name: 'English'}, undefined);
}}>
  <StoryState channel="" authorName="Pat">
    <NewDictionaryStory />
  </StoryState>
</Story>

<Story name="Nothing filled in" play={async () => {
  await screen.findByLabelText('Your name');
  await create();
  // the dialog may still be fading in
  await waitFor(() => expect(screen.getByText('Select the language of the words')).toBeVisible());
  await expect(screen.getByText('Enter a name for the dictionary')).toBeVisible();
  await expect(screen.getByRole('combobox', {name: 'Language of the words'})).toHaveFocus();
  await expect(createProject).not.toHaveBeenCalled();
}}>
  <StoryState channel="" authorName="">
    <NewDictionaryStory />
  </StoryState>
</Story>
