import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

test('a word without text says in the list what it has, and can be heard and seen where it is written down', async ({page}) => {
  const project = new DemoProjectPage(page);
  await project.goto();
  await page.evaluate(async () => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const all = await demoApi.getEntries({offset: 0, count: 100000} as never);
    for (const entry of all) await demoApi.deleteEntry(entry.id);
    const template = all.find(entry => entry.senses.length)!;
    const options = {includeComplexFormsAndComponents: true, autoAddMainPublication: true};
    const add = (lexemeForm: object, pictures: object[]) => {
      const id = crypto.randomUUID();
      const sense = {...template.senses[0], id: crypto.randomUUID(), entryId: id, gloss: {}, definition: {}, exampleSentences: [], partOfSpeech: undefined, partOfSpeechId: undefined, pictures};
      return demoApi.createEntry({...template, id, lexemeForm, citationForm: {}, components: [], complexForms: [], senses: [sense]} as never, options);
    };
    await add({'seh-Zxxx-x-audio': 'demo-audio'}, []);
    await add({}, [{id: crypto.randomUUID(), mediaUri: 'demo-photo', caption: {}}]);
  });
  await expect(page.getByText('Recorded word')).toBeVisible();
  await expect(page.getByText('Photo without a word')).toBeVisible();
  await expect(page.getByText('Untitled')).toBeHidden();

  for (const name of ['Recorded word', 'Photo without a word']) {
    await page.getByRole('row', {name}).click();
    await expect(page.getByTitle(name, {exact: true})).toBeVisible();
    await expect(page.getByText('Untitled')).toBeHidden();
  }
  await page.getByRole('button', {name: 'More options'}).first().click();
  await page.getByRole('menuitem', {name: 'Delete word'}).click();
  await expect(page.getByRole('alertdialog')).toContainText('Photo without a word');
  await page.getByRole('alertdialog').getByRole('button', {name: /^(Cancel|Don't delete)/}).click();

  await page.getByRole('button', {name: 'Tasks', exact: true}).click();
  await page.getByRole('button', {name: /^(Word or Display as|Headword)/}).click();
  await page.getByRole('button', {name: /^Sena seh/}).click();
  await page.getByRole('row', {name: 'Recorded word'}).click();
  const media = page.getByTestId('unwritten-media');
  await expect(media.getByRole('button', {name: /^Play audio/})).toBeVisible();
  await page.getByRole('dialog').getByRole('button', {name: 'Close'}).last().click();
  await page.getByRole('row', {name: 'Photo without a word'}).click();
  await expect(media.locator('> *')).toHaveCount(1);
  await expect(media.getByRole('button', {name: /^Play audio/})).toBeHidden();
});
