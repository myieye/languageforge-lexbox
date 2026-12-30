import {expect, test, type Page} from '@playwright/test';
import type {MorphTypeKind} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

function morphTypeTrigger(page: Page, name: string) {
  return page.getByRole('button', {name: `Morph type ${name}`, exact: true});
}

function setMorphType(page: Page, id: string, morphType: string) {
  return page.evaluate(async ({id, morphType}) => {
    const {demoApi} = window.__PLAYWRIGHT_UTILS__;
    const entry = (await demoApi.getEntry(id))!;
    await demoApi.updateEntry(entry, {...entry, morphType: morphType as MorphTypeKind});
  }, {id, morphType});
}

// The demo API ignores the morph type clause, so this covers the filter UI state, not the entry list.
test('Lite morph type preset follows the view and Reset', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();

  const hint = page.getByText('This view shows only whole words and phrases.');
  const resetButton = page.getByRole('button', {name: 'Reset'});

  await test.step('Lite starts with the words-and-phrases preset', async () => {
    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await expect(morphTypeTrigger(page, 'Words and phrases')).toBeVisible();
    await expect(hint).toBeVisible();
    await expect(resetButton).toBeDisabled();
  });

  await test.step('Show all clears it, Reset brings it back', async () => {
    await page.getByRole('button', {name: 'Show all'}).last().click();
    await expect(morphTypeTrigger(page, 'Any morph type')).toBeVisible();
    await expect(hint).toBeHidden();
    await expect(morphTypeTrigger(page, 'Any morph type')).toBeFocused();
    await expect(resetButton).toBeEnabled();
    // showing everything narrows nothing, so there is no filter to clear
    await expect(page.getByRole('button', {name: 'Toggle filters'}).locator('.i-mdi-filter-outline')).toBeAttached();

    await resetButton.click();
    await expect(morphTypeTrigger(page, 'Words and phrases')).toBeVisible();
    await expect(resetButton).toBeDisabled();
  });

  await test.step('Picking a kind or a group header updates the selection', async () => {
    await page.getByRole('button', {name: 'Show all'}).last().click();
    await morphTypeTrigger(page, 'Any morph type').click();
    // Each kind shows how many entries use it; the demo project's entries are mostly stems
    const stemOption = page.getByRole('option', {name: /^stem \(\d+\)$/});
    await expect(stemOption).toBeVisible();
    const stemCount = Number(/\((\d+)\)/.exec(await stemOption.innerText())?.[1]);
    expect(stemCount).toBeGreaterThan(0);
    // No word is a circumfix
    await expect(page.getByRole('option', {name: /^circumfix/})).toBeHidden();
    await stemOption.click();
    await expect(morphTypeTrigger(page, '6 morph types')).toBeVisible();

    await page.getByRole('option', {name: 'Words and phrases'}).click();
    await expect(morphTypeTrigger(page, 'Any morph type')).toBeVisible();
    await page.keyboard.press('Escape');
    await expect(page.getByRole('option', {name: 'Words and phrases'})).toBeHidden();
  });

  await test.step('Classic has no morph type filter', async () => {
    await page.keyboard.press('Escape');
    await page.getByRole('button').filter({has: page.locator('.i-mdi-layers')}).click();
    await page.getByRole('radio', {name: 'FieldWorks Classic'}).click();
    await expect(page.getByRole('radio', {name: 'FieldWorks Classic'})).toBeChecked();
    await page.keyboard.press('Escape');

    await page.getByRole('button', {name: 'Toggle filters'}).click();
    await expect(morphTypeTrigger(page, 'Any morph type')).toBeVisible();
    await expect(hint).toBeHidden();
  });
});

test('a morph type is offered once a word uses it, and stays while it is selected', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.getByRole('button', {name: 'Show all'}).last().click();
  await expect(morphTypeTrigger(page, 'Any morph type')).toBeVisible();
  const {id} = await projectPage.api.createEntryWithForms({seh: 'qcircumfix'});
  await setMorphType(page, id, 'Circumfix');
  const circumfix = page.getByRole('option', {name: /^circumfix/});
  await morphTypeTrigger(page, 'Any morph type').click();
  await expect(circumfix).toHaveText(/\(1\)/);
  await page.getByRole('option', {name: 'All morph types'}).click();
  await circumfix.click();
  await page.keyboard.press('Escape');
  await expect(circumfix).toBeHidden();

  await setMorphType(page, id, 'Stem');
  await morphTypeTrigger(page, 'circumfix').click();
  await expect(circumfix).toHaveText(/\(0\)/);
  await expect(circumfix).toHaveAttribute('aria-selected', 'true');
  await circumfix.click();
  await expect(circumfix).toBeHidden();
  await expect(page.getByRole('option', {name: /^prefix/})).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(morphTypeTrigger(page, 'Any morph type')).toBeVisible();
});

test('a morph type that comes into use belongs to the groups that stayed selected', async ({page}) => {
  const projectPage = new DemoProjectPage(page);
  await projectPage.goto();
  await page.getByRole('button', {name: 'Toggle filters'}).click();
  await page.getByRole('button', {name: 'Show all'}).last().click();
  await morphTypeTrigger(page, 'Any morph type').click();
  await page.getByRole('option', {name: 'Affixes'}).click();
  await expect(page.getByRole('option', {name: 'Affixes'})).not.toHaveAttribute('aria-selected', 'true');
  await page.keyboard.press('Escape');
  const {id} = await projectPage.api.createEntryWithForms({seh: 'qparticle'});
  await setMorphType(page, id, 'Particle');
  await page.getByRole('button', {name: /^Morph type/}).click();
  await expect(page.getByRole('option', {name: 'particle (1)'})).toHaveAttribute('aria-selected', 'true');
  await expect(page.getByRole('option', {name: /^prefix/})).not.toHaveAttribute('aria-selected', 'true');
  await page.getByRole('option', {name: 'Affixes'}).click();
  await page.keyboard.press('Escape');
  await expect(morphTypeTrigger(page, 'Any morph type')).toBeVisible();
});
