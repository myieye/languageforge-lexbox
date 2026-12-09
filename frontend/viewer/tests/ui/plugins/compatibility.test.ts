import {expect, test} from '@playwright/test';
import {PLUGIN_API_VERSION} from '../../../src/lib/plugins/plugin-api-types';
import {addPluginViaStudio, enablePlugins, previewInStudio, pluginHtml, projectCard, readDownload} from './plugin-helpers';

test.beforeEach(async ({page}) => enablePlugins(page));

const newerApi = PLUGIN_API_VERSION + 1;

function newerPlugin(title: string) {
  return pluginHtml(title, {
    head: `<meta name="fwlite-plugin-api" content="${newerApi}">`,
    body: '<h1>From the future</h1>',
  });
}

test('a plugin made for a newer FieldWorks Lite stays listed but does not run', async ({page}) => {
  await addPluginViaStudio(page, newerPlugin('Future tool'));
  const card = projectCard(page, 'Future tool');
  await expect(card.getByText('Needs a newer version of FieldWorks Lite')).toBeVisible();
  await expect(projectCard(page, 'Dictionary Stats').getByText('Needs a newer version of FieldWorks Lite')).toBeHidden();

  // Saving counted as consent, so only the compatibility gate stands between it and running.
  await card.getByRole('button', {name: 'Run'}).click();
  const blocked = page.getByTestId('plugin-needs-newer-app');
  await expect(blocked.getByText('This plugin needs a newer version of FieldWorks Lite')).toBeVisible();
  await expect(blocked.getByText(`Made for plugin API ${newerApi}. This FieldWorks Lite has plugin API ${PLUGIN_API_VERSION}.`)).toBeVisible();
  await expect(blocked.getByRole('button', {name: 'Check for updates'})).toBeVisible();
  await expect(page.locator('iframe')).toHaveCount(0);
  await expect(page.getByRole('button', {name: 'Reload plugin'})).toHaveCount(0);

  await blocked.getByRole('button', {name: 'Back to plugins'}).click();
  await card.getByRole('button', {name: 'More'}).click();
  await page.getByRole('menuitem', {name: 'Delete'}).click();
  const confirm = page.getByRole('alertdialog');
  await confirm.getByRole('switch', {name: "I understand that this can't be undone"}).click();
  await confirm.getByRole('button', {name: 'Delete Plugin'}).click();
  await expect(card).toHaveCount(0);
});

test('the studio refuses to preview an unknown permission and asks the AI to fix it', async ({page}) => {
  await previewInStudio(page, pluginHtml('Shouty tool', {
    head: '<meta name="fwlite-plugin-permissions" content="Edit">',
    body: '<h1>Shouty</h1>',
  }));
  const preview = page.getByTestId('plugin-studio-preview');
  const blocked = preview.getByTestId('plugin-needs-newer-app');
  await expect(blocked.getByText("FieldWorks Lite doesn't recognize part of this plugin")).toBeVisible();
  await expect(blocked.getByText('Unknown permission: Edit')).toBeVisible();
  await expect(preview.locator('iframe')).toHaveCount(0);
  await expect(page.getByRole('button', {name: 'Add to project'})).toBeEnabled();

  const downloadPromise = page.waitForEvent('download');
  await blocked.getByRole('button', {name: 'Ask the AI to fix it'}).click();
  const followUp = await readDownload(await downloadPromise);
  expect(followUp).toContain("tokens FieldWorks Lite doesn't recognize: `Edit`");
  expect(followUp).toContain('<h1>Shouty</h1>');
  await expect(page.getByText('Follow-up prompt downloaded')).toBeVisible();
});

test('an unknown requirement is a warning on the consent card, not a block', async ({page}) => {
  await previewInStudio(page, pluginHtml('Other tool', {body: '<h1>Other</h1>'}));
  // As if synced in from another device: saved, but never run here.
  await page.evaluate(async (html) => {
    const api = window.__PLAYWRIGHT_UTILS__.demoApi;
    const bytes = new TextEncoder().encode(html);
    const {mediaUri} = await api.saveFile(bytes, {filename: 'needy-tool.html', mimeType: 'text/html', extraFields: {}});
    await api.createPlugin({
      id: crypto.randomUUID(), name: 'Needy tool', mediaUri: mediaUri!, fileSize: bytes.byteLength,
      permissions: [], contexts: [], requires: ['blockchain'], apiVersion: 1,
    });
  }, pluginHtml('Needy tool', {head: '<meta name="fwlite-plugin-requires" content="blockchain">', body: '<h1>Needy</h1>'}));
  // Adding the other plugin refetches the list, which picks up the synced one too.
  await page.getByRole('button', {name: 'Add to project'}).click();
  await expect(page.getByText('Added for the team')).toBeVisible();
  await page.getByRole('button', {name: 'Back to plugins'}).click();

  const card = projectCard(page, 'Needy tool');
  await expect(card).toBeVisible();
  await expect(card.getByText('Needs a newer version of FieldWorks Lite')).toBeHidden();
  await card.getByRole('button', {name: 'Run'}).click();
  const consent = page.getByTestId('plugin-consent');
  await expect(consent.getByText("Needs a feature this version of FieldWorks Lite doesn't have (blockchain), so it may not work properly")).toBeVisible();
  await consent.getByRole('button', {name: 'Run plugin'}).click();
  await expect(page.frameLocator('iframe[title="Needy tool"]').getByRole('heading')).toHaveText('Needy');
});
