import {expect, test} from '@playwright/test';
import {examplePlugins, listedExamplePlugins} from '../../../src/lib/plugins/examples';
import {DemoProjectPage} from '../demo-project.page';
import {STORAGE_KEY as RELEASE_CHANNEL_KEY} from '../../../src/lib/feature-flags/feature-flags';
import type {UserProjectRole} from '../../../src/lib/dotnet-types/generated-types/LcmCrdt/UserProjectRole';
import {addPluginViaStudio, clickInPlugin, enablePlugins, gotoPlugins, pasteIntoStudio, pluginHtml, projectCard, readDownload} from './plugin-helpers';

test.beforeEach(async ({page}) => enablePlugins(page));

function writeButtonPlugin(title: string) {
  return pluginHtml(title, {
  head: '<meta name="fwlite-plugin-permissions" content="edit">',
  body: [
    '<button id="add" disabled>Add word</button><div id="status">idle</div>',
    '<script>fwlite.ready.then(async () => {',
    '  const ws = await fwlite.getWritingSystems();',
    '  const add = document.getElementById("add");',
    '  add.addEventListener("click", async () => {',
    '    try {',
    '      const entry = await fwlite.createEntry({lexemeForm: {[ws.vernacular[0].wsId]: "pluginword"}, senses: [{gloss: {[ws.analysis[0].wsId]: "made by plugin"}}]});',
    '      document.getElementById("status").textContent = "created:" + entry.id;',
    '    } catch (error) {',
    '      document.getElementById("status").textContent = "error:" + error.code;',
    '    }',
    '  });',
    '  add.disabled = false;', // a click before this point would do nothing
    '});</script>',
  ].join('\n'),
  });
}

test('plugins are hidden outside the beta channel', async ({page}) => {
  await page.addInitScript((key) => localStorage.removeItem(key), RELEASE_CHANNEL_KEY);
  const demo = new DemoProjectPage(page);
  await demo.goto();
  await expect(page.getByRole('button', {name: 'Tasks'})).toBeVisible();
  await expect(page.getByRole('button', {name: 'Plugins'})).toHaveCount(0);
});

test('the plugins page explains what a plugin can and cannot do', async ({page}) => {
  await gotoPlugins(page);
  const abilities = page.getByTestId('plugin-abilities');
  await expect(abilities.getByText("Read this project's dictionary")).toBeHidden();

  await abilities.getByRole('button', {name: 'What can a plugin do?'}).click();
  await expect(abilities.getByText("Read this project's dictionary")).toBeVisible();
  await expect(abilities.getByText('Use the internet', {exact: true})).toBeVisible();
});

test('runs a project plugin after consent', async ({page}) => {
  await gotoPlugins(page);

  const card = projectCard(page, 'Dictionary Stats');
  await expect(card).toBeVisible();
  await card.getByRole('button', {name: 'Run'}).click();

  // First run requires consent and states the sandbox guarantees
  await expect(page.getByText('Run this plugin?')).toBeVisible();
  await expect(page.getByText('Not allowed to use the internet')).toBeVisible();
  await page.getByRole('button', {name: 'Run plugin'}).click();

  // The plugin talks to the project through the sandboxed bridge and renders real data
  const frame = page.frameLocator('iframe[title="Dictionary Stats"]');
  await expect(frame.locator('body')).toContainText(/entr/i, {timeout: 15000});
});

test('a manager tries an example in one click, and non-managers see no examples', async ({page}) => {
  await gotoPlugins(page);
  const shelf = page.getByRole('region', {name: 'Examples'});
  await expect(shelf).toBeVisible();

  await shelf.getByRole('button', {name: 'Try it: Sentence Sprint'}).click();
  await expect(page).toHaveURL(/\/plugins\/examples\/sentence-sprint$/);
  await expect(page.getByText('Example, not in this project')).toBeVisible();
  // Previewing needs no consent card: the example runs straight away, nothing added yet.
  await expect(page.frameLocator('iframe[title="Sentence Sprint"]').getByRole('heading', {name: 'Sentence Sprint'})).toBeVisible({timeout: 15000});
  await expect(page.getByRole('button', {name: 'Add to project'})).toBeEnabled();

  await page.getByTestId('plugin-studio').getByRole('button', {name: 'Close', exact: true}).click();
  await expect(page.getByRole('heading', {name: 'Plugins', exact: true})).toBeVisible();
  await page.evaluate((role) => window.__PLAYWRIGHT_UTILS__.setProjectRole(role), 'Editor' as UserProjectRole);
  await expect(shelf).toBeHidden();
  await expect(page.getByRole('button', {name: 'New plugin'})).toBeHidden();
  await expect(projectCard(page, 'Dictionary Stats').getByRole('button', {name: 'Edit'})).toBeHidden();
  await expect(projectCard(page, 'Dictionary Stats').getByRole('button', {name: 'Run'})).toBeVisible();
});

test('the examples shelf filters across categories by function', async ({page}) => {
  await gotoPlugins(page);
  const shelf = page.getByRole('region', {name: 'Examples'});

  await shelf.getByRole('button', {name: 'Play & learn', pressed: false}).click();
  await expect(shelf.getByRole('button', {name: 'Try it: Crossword'})).toBeVisible();
  // Sentence Sprint's primary function is Enrich, but it also serves Play, so it shows here too.
  await expect(shelf.getByRole('button', {name: 'Try it: Sentence Sprint'})).toBeVisible();
  // A pure Explore example is excluded.
  await expect(shelf.getByRole('button', {name: 'Try it: Browse Grid'})).toBeHidden();

  await shelf.getByRole('button', {name: 'All', pressed: false}).click();
  await shelf.getByRole('button', {name: `See all ${listedExamplePlugins.length} examples`}).click();
  await expect(shelf.getByTestId('plugin-example-card')).toHaveCount(listedExamplePlugins.length);
});

test('creates a plugin from a pasted AI reply and exchanges data over the bridge', async ({page}) => {
  await gotoPlugins(page);
  await page.getByRole('button', {name: 'New plugin'}).click();
  await expect(page.getByText('Your plugin will run here')).toBeVisible();

  await pasteIntoStudio(page, pluginHtml('Bridge test', {
    body: [
      '<h1 id="msg">Loading...</h1>',
      '<script>fwlite.ready.then(async () => {',
      '  const count = await fwlite.countEntries();',
      '  const ws = await fwlite.getWritingSystems();',
      '  document.getElementById("msg").textContent = `Counted ${count} entries, default vernacular: ${ws.vernacular[0].wsId}`;',
      '});</script>',
    ].join('\n'),
  }));

  // It runs in the preview before anyone else can see it, named from its <title>.
  const preview = page.frameLocator('iframe[title="Bridge test"]');
  await expect(preview.locator('#msg')).toContainText(/Counted \d+ entries, default vernacular: \w+/, {timeout: 15000});
  await page.getByRole('tab', {name: 'Details'}).click();
  await expect(page.getByLabel('Name')).toHaveValue('Bridge test');

  await page.getByRole('button', {name: 'Add to project'}).click();
  await expect(page.getByText('Added for the team')).toBeVisible();
  await page.getByRole('button', {name: 'Back to plugins'}).click();
  await projectCard(page, 'Bridge test').getByRole('button', {name: 'Run'}).click();

  // Adding a plugin yourself counts as run consent — no consent card for the author.
  const frame = page.frameLocator('iframe[title="Bridge test"]');
  await expect(frame.locator('#msg')).toContainText(/Counted \d+ entries/, {timeout: 15000});
});

test('a preview write shows what would change and saves nothing', async ({page}) => {
  await gotoPlugins(page);
  const countBefore = await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries());
  await page.getByRole('button', {name: 'New plugin'}).click();
  await pasteIntoStudio(page, writeButtonPlugin('Preview write'));

  const frame = page.frameLocator('iframe[title="Preview write"]');
  await frame.locator('#add').click();

  const dialog = page.getByTestId('plugin-preview-write-dialog');
  await expect(dialog.getByText('Preview: the plugin would add an entry')).toBeVisible();
  await expect(dialog.getByText('Word (')).toBeVisible();
  await expect(dialog.getByRole('button', {name: 'Always allow for this plugin'})).toHaveCount(0);
  await dialog.getByRole('button', {name: 'Keep previewing'}).click();

  await expect(frame.locator('#status')).toHaveText('error:preview');
  expect(await page.evaluate(() => window.__PLAYWRIGHT_UTILS__.demoApi.countEntries())).toBe(countBefore);
});

test('plugin writes require user approval and apply after it', async ({page}) => {
  await addPluginViaStudio(page, writeButtonPlugin('Write test'));
  await projectCard(page, 'Write test').getByRole('button', {name: 'Run'}).click();

  const frame = page.frameLocator('iframe[title="Write test"]');
  await clickInPlugin(frame.locator('#add'));

  // Denying leaves the dictionary untouched and rejects the plugin's promise
  await expect(page.getByText('Plugin wants to add an entry')).toBeVisible();
  await expect(page.getByText('Word (')).toBeVisible();
  await page.getByRole('button', {name: `Don't allow`}).click();
  await expect(frame.locator('#status')).toHaveText('error:permission-denied');

  // Approving applies the write
  await clickInPlugin(frame.locator('#add'));
  await expect(page.getByText('Plugin wants to add an entry')).toBeVisible();
  await page.getByRole('button', {name: 'Add entry'}).click();
  await expect(frame.locator('#status')).toContainText('created:');

  // "Always allow" applies the pending write AND stops asking: the next write shows no dialog
  await clickInPlugin(frame.locator('#add'));
  await expect(page.getByText('Plugin wants to add an entry')).toBeVisible();
  await page.getByRole('button', {name: 'Always allow for this plugin'}).click();
  await expect(frame.locator('#status')).toContainText('created:');
  await frame.locator('#status').evaluate(element => element.textContent = 'idle');
  await clickInPlugin(frame.locator('#add'));
  await expect(frame.locator('#status')).toContainText('created:');
  await expect(page.getByText('Plugin wants to add an entry')).toBeHidden();
});

test('fast clicks approve only the write that was shown', async ({page}) => {
  await addPluginViaStudio(page, pluginHtml('Two writes', {
    head: '<meta name="fwlite-plugin-permissions" content="edit">',
    body: [
      '<button id="add" disabled>Add two words</button><div id="first">idle</div><div id="second">idle</div>',
      '<script>fwlite.ready.then(async () => {',
      '  const ws = await fwlite.getWritingSystems();',
      '  const add = document.getElementById("add");',
      '  const create = (id) => fwlite.createEntry({lexemeForm: {[ws.vernacular[0].wsId]: id + "word"}})',
      '    .then(() => "created", (error) => "error:" + error.code)',
      '    .then((status) => { document.getElementById(id).textContent = status; });',
      '  add.addEventListener("click", () => { create("first"); create("second"); });',
      '  add.disabled = false;',
      '});</script>',
    ].join('\n'),
  }));
  await projectCard(page, 'Two writes').getByRole('button', {name: 'Run'}).click();
  const frame = page.frameLocator('iframe[title="Two writes"]');
  await clickInPlugin(frame.locator('#add'));

  // The second request takes the place of the first at once, with its buttons under the same pointer
  const dialog = page.getByTestId('plugin-write-dialog');
  await expect(dialog.getByText('firstword')).toBeVisible();
  await expect(dialog.getByRole('button', {name: 'Add entry'})).toBeEnabled();
  await dialog.getByRole('button', {name: 'Add entry'}).click({clickCount: 5, delay: 150});
  await expect(frame.locator('#first')).toHaveText('created');
  await expect(dialog.getByText('secondword')).toBeVisible();
  await expect(dialog.getByRole('button', {name: 'Add entry'})).toBeEnabled();
  await expect(frame.locator('#second')).toHaveText('idle');

  await dialog.getByRole('button', {name: `Don't allow`}).click();
  await expect(frame.locator('#second')).toHaveText('error:permission-denied');
});

/** A plugin that asks to add "hiddenword" once its button is clicked; `then` runs right after asking. */
function askingPlugin(title: string, then = '') {
  return pluginHtml(title, {
    head: '<meta name="fwlite-plugin-permissions" content="edit">',
    body: [
      '<button id="add" disabled>Add</button><div id="status">idle</div>',
      '<script>fwlite.ready.then(async () => {',
      '  const ws = await fwlite.getWritingSystems();',
      '  const [entry] = await fwlite.getEntries({count: 1});',
      '  const add = document.getElementById("add");',
      '  add.addEventListener("click", () => {',
      '    fwlite.createEntry({lexemeForm: {[ws.vernacular[0].wsId]: "hiddenword"}})',
      '      .then(() => "created", (error) => "error:" + error.code)',
      '      .then((status) => { document.getElementById("status").textContent = status; });',
      `    ${then}`,
      '  });',
      '  add.disabled = false;',
      '});</script>',
    ].join('\n'),
  });
}

test('a write request waits while the plugin shows an entry over it', async ({page}) => {
  await addPluginViaStudio(page, askingPlugin('Covering', 'fwlite.openEntry(entry.id, {mode: "view"});'));
  await projectCard(page, 'Covering').getByRole('button', {name: 'Run'}).click();
  const frame = page.frameLocator('iframe[title="Covering"]');
  await clickInPlugin(frame.locator('#add'));

  const entryDialog = page.getByRole('dialog', {name: /^View /});
  const request = page.getByTestId('plugin-write-dialog');
  await expect(entryDialog).toBeVisible();
  await expect(request).toHaveCount(0);

  // Closing the entry isn't an answer: the request appears, and only then its wait starts
  await entryDialog.getByRole('button', {name: 'Close'}).last().click();
  const approve = request.getByRole('button', {name: 'Add entry'});
  await request.getByRole('button', {name: 'Always allow for this plugin'}).click({force: true});
  await approve.click({force: true});
  await expect(frame.locator('#status')).toHaveText('idle');
  await expect(approve).toBeEnabled();
  await approve.click();
  await expect(frame.locator('#status')).toHaveText('created');
});

test('a waiting write request survives a step back in the history', async ({page}) => {
  await addPluginViaStudio(page, askingPlugin('Stepping back', 'fwlite.openEntry(entry.id, {mode: "view"});'));
  await projectCard(page, 'Stepping back').getByRole('button', {name: 'Run'}).click();
  const frame = page.frameLocator('iframe[title="Stepping back"]');
  await clickInPlugin(frame.locator('#add'));
  const entryDialog = page.getByRole('dialog', {name: /^View /});
  await expect(entryDialog).toBeVisible();

  // As when a dialog that was opened from the entry closes, such as a picture
  await page.evaluate(() => new Promise<void>((resolve) => {
    history.pushState(null, '');
    window.addEventListener('popstate', () => resolve(), {once: true});
    history.back();
  }));
  await entryDialog.getByRole('button', {name: 'Close'}).last().click();
  const approve = page.getByTestId('plugin-write-dialog').getByRole('button', {name: 'Add entry'});
  await expect(approve).toBeEnabled();
  await approve.click();
  await expect(frame.locator('#status')).toHaveText('created');
});

test('a write request cannot be approved before the browser has drawn it', async ({page}) => {
  await addPluginViaStudio(page, askingPlugin('Not drawn'));
  await projectCard(page, 'Not drawn').getByRole('button', {name: 'Run'}).click();
  const frame = page.frameLocator('iframe[title="Not drawn"]');
  await expect(frame.locator('#add')).toBeEnabled();
  // No animation frames, as in a hidden tab or a minimized window
  await page.evaluate(() => {
    const original = window.requestAnimationFrame;
    const held: FrameRequestCallback[] = [];
    window.requestAnimationFrame = (callback) => held.push(callback);
    Object.assign(window, {drawAgain: () => {
      window.requestAnimationFrame = original;
      held.forEach(callback => original(callback));
    }});
  });
  await frame.locator('#add').dispatchEvent('click');

  const approve = page.getByTestId('plugin-write-dialog').getByRole('button', {name: 'Add entry'});
  await expect(approve).toBeVisible();
  await page.waitForTimeout(1000);
  await expect(approve).toBeDisabled();
  await page.evaluate(() => (window as unknown as {drawAgain(): void}).drawAgain());
  await expect(approve).toBeEnabled();
});

test('every part of a write request can be reached at 400% zoom', async ({page}) => {
  await addPluginViaStudio(page, askingPlugin('Small screen'));
  await projectCard(page, 'Small screen').getByRole('button', {name: 'Run'}).click();
  const frame = page.frameLocator('iframe[title="Small screen"]');
  await expect(frame.locator('#add')).toBeEnabled();
  await page.setViewportSize({width: 320, height: 256});
  await frame.locator('#add').dispatchEvent('click');

  const request = page.getByTestId('plugin-write-dialog');
  // Off the screen and in nothing that scrolls, it could never be seen
  for (const part of [request.getByRole('heading'), request.getByRole('button', {name: `Don't allow`})]) {
    await part.scrollIntoViewIfNeeded();
    await expect(part).toBeInViewport({ratio: 1});
  }
  const approve = request.getByRole('button', {name: 'Add entry'});
  await expect(approve).toBeEnabled();
  await approve.press('Enter');
  await expect(frame.locator('#status')).toHaveText('created');
});

test('holding Enter approves only one write', async ({page}) => {
  await addPluginViaStudio(page, pluginHtml('Held key', {
    head: '<meta name="fwlite-plugin-permissions" content="edit">',
    body: [
      '<button id="add" disabled>Add</button><div id="status"></div>',
      '<script>fwlite.ready.then(async () => {',
      '  const ws = await fwlite.getWritingSystems();',
      '  const create = (word) => fwlite.createEntry({lexemeForm: {[ws.vernacular[0].wsId]: word}})',
      '    .then(() => { document.getElementById("status").textContent += word + " created;"; });',
      '  const add = document.getElementById("add");',
      '  add.addEventListener("click", () => { create("firstword"); create("secondword"); });',
      '  add.disabled = false;',
      '});</script>',
    ].join('\n'),
  }));
  await projectCard(page, 'Held key').getByRole('button', {name: 'Run'}).click();
  const frame = page.frameLocator('iframe[title="Held key"]');
  await clickInPlugin(frame.locator('#add'));

  const dialog = page.getByTestId('plugin-write-dialog');
  await expect(dialog.getByRole('button', {name: 'Add entry'})).toBeEnabled();
  await dialog.getByRole('button', {name: 'Add entry'}).focus();
  await page.keyboard.down('Enter');
  await expect(dialog.getByText('secondword')).toBeVisible();
  await page.waitForTimeout(600); // the usual pause before a held key repeats, and longer than the wait
  for (let i = 0; i < 10; i++) {
    await page.keyboard.down('Enter');
    await page.waitForTimeout(30);
  }
  await page.keyboard.up('Enter');
  await expect(frame.locator('#status')).toHaveText('firstword created;');
  await expect(dialog.getByText('secondword')).toBeVisible();
});

test('a plugin without the edit permission cannot even ask to write', async ({page}) => {
  await addPluginViaStudio(page, pluginHtml('No-edit test', {
    body: [
      '<div id="status">idle</div>',
      '<script>fwlite.ready.then(async () => {',
      '  try {',
      '    await fwlite.createEntry({lexemeForm: {en: "nope"}});',
      '    document.getElementById("status").textContent = "created";',
      '  } catch (error) {',
      '    document.getElementById("status").textContent = "error:" + error.code;',
      '  }',
      '});</script>',
    ].join('\n'),
  }));

  const card = projectCard(page, 'No-edit test');
  await expect(card.getByText('Read-only')).toBeVisible();
  await card.getByRole('button', {name: 'Run'}).click();

  // Rejected up front — no dialog ever appears
  const frame = page.frameLocator('iframe[title="No-edit test"]');
  await expect(frame.locator('#status')).toHaveText('error:permission-denied');
  await expect(page.getByText('Plugin wants to add an entry')).toBeHidden();
});

test('an example changed before adding is saved as its own "(custom)" plugin', async ({page}) => {
  await gotoPlugins(page);
  await page.getByRole('region', {name: 'Examples'}).getByRole('button', {name: 'Try it: Rapid Word Collection'}).click();
  await expect(page.getByRole('button', {name: 'Add to project'})).toBeEnabled();

  await page.getByRole('tab', {name: 'Ask AI'}).click();
  await pasteIntoStudio(page, pluginHtml('My rapid words', {body: '<h1>Mine</h1>'}));
  await expect(page.getByText('Your version, not added yet')).toBeVisible();
  await page.getByRole('button', {name: 'Add my version'}).click();
  await expect(page.getByText('Added for the team')).toBeVisible();

  await page.getByRole('button', {name: 'Back to plugins'}).click();
  await expect(projectCard(page, 'Rapid Word Collection (custom)')).toBeVisible();
});

test('editing flags a new permission in the pasted version before it is saved', async ({page}) => {
  await addPluginViaStudio(page, pluginHtml('Offline tool', {body: '<h1>v1</h1>'}));
  await projectCard(page, 'Offline tool').getByRole('button', {name: 'Edit'}).click();
  await expect(page.getByTestId('plugin-studio')).toBeVisible();
  await expect(page.getByRole('button', {name: 'Save for the team'})).toBeDisabled();

  await pasteIntoStudio(page, pluginHtml('Offline tool', {
    head: '<meta name="fwlite-plugin-permissions" content="edit">',
    body: '<h1>v2</h1>',
  }));
  const review = page.getByTestId('plugin-version-review');
  await expect(review.getByText('The new version asks to change the dictionary')).toBeVisible();
  await expect(page.getByText('Unsaved changes')).toBeVisible();

  // Both versions stay one click apart in the preview.
  const frame = page.frameLocator('iframe[title="Offline tool"]');
  await expect(frame.getByRole('heading')).toHaveText('v2');
  await page.getByRole('button', {name: 'Current version'}).click();
  await expect(frame.getByRole('heading')).toHaveText('v1');
  await page.getByRole('button', {name: 'New version'}).click();
  await expect(frame.getByRole('heading')).toHaveText('v2');

  await review.getByRole('button', {name: 'Keep it'}).click();
  await expect(review.getByText('The new version asks to change the dictionary')).toBeHidden();
  await expect(review.getByText('Now can change the dictionary')).toBeVisible();
  await page.getByRole('button', {name: 'Save for the team'}).click();
  await expect(page.getByText('Unsaved changes')).toBeHidden();

  await page.getByRole('button', {name: 'Plugins', exact: true}).first().click();
  await expect(projectCard(page, 'Offline tool').getByText('Edits — asks first')).toBeVisible();
});

test('a pasted version that wants the internet only runs once allowed', async ({page}) => {
  await addPluginViaStudio(page, pluginHtml('Offline tool', {body: '<h1>v1</h1>'}));
  await projectCard(page, 'Offline tool').getByRole('button', {name: 'Edit'}).click();
  const frame = page.frameLocator('iframe[title="Offline tool"]');
  await expect(frame.getByRole('heading')).toHaveText('v1');

  const online = pluginHtml('Offline tool', {
    head: '<meta name="fwlite-plugin-permissions" content="internet">',
    body: '<h1>v2</h1>',
  });
  await pasteIntoStudio(page, online);
  const prompt = page.getByTestId('plugin-internet-prompt');
  await expect(prompt.getByText('Let this version use the internet?')).toBeVisible();

  // Declining keeps the running version and the pasted reply.
  await prompt.getByRole('button', {name: "Don't run it"}).click();
  await expect(prompt).toBeHidden();
  await expect(frame.getByRole('heading')).toHaveText('v1');
  await expect(page.getByLabel("Paste the AI's reply")).toHaveValue(/<h1>v2<\/h1>/);
  await expect(page.getByText('Unsaved changes')).toBeHidden();

  // Asking the AI to take it out downloads a follow-up built from the pasted version.
  await page.getByRole('button', {name: 'Use this version'}).click();
  const downloadPromise = page.waitForEvent('download');
  await prompt.getByRole('button', {name: 'Ask the AI to remove it'}).click();
  const download = await downloadPromise;
  expect(download.suggestedFilename()).toBe('offline-tool-prompt.md');
  const followUp = await readDownload(download);
  expect(followUp).toContain('Remove the `internet` permission');
  expect(followUp).toContain('<h1>v2</h1>');
  await expect(prompt).toBeHidden();
  await expect(page.getByText('Follow-up prompt downloaded')).toBeVisible();
  await expect(frame.getByRole('heading')).toHaveText('v1');

  await page.getByRole('button', {name: 'Use this version'}).click();
  await prompt.getByRole('button', {name: 'Allow and run it'}).click();
  await expect(frame.getByRole('heading')).toHaveText('v2');
  const review = page.getByTestId('plugin-version-review');
  await expect(review.getByText('Now uses the internet')).toBeVisible();
  await expect(review.getByText('The new version asks to use the internet')).toBeHidden();

  // A later version that still uses the internet doesn't ask again.
  await pasteIntoStudio(page, online.replace('v2', 'v3'));
  await expect(frame.getByRole('heading')).toHaveText('v3');
  await expect(prompt).toBeHidden();
});

test('a new plugin that wants the internet does not run until allowed', async ({page}) => {
  await gotoPlugins(page);
  await page.getByRole('button', {name: 'New plugin'}).click();
  const preview = page.getByTestId('plugin-studio-preview');
  await pasteIntoStudio(page, pluginHtml('Online tool', {
    head: '<meta name="fwlite-plugin-permissions" content="internet">',
    body: '<h1>online</h1>',
  }));
  const prompt = page.getByTestId('plugin-internet-prompt');
  await expect(prompt.getByText('Let this version use the internet?')).toBeVisible();
  await expect(preview.locator('iframe')).toHaveCount(0);

  await prompt.getByRole('button', {name: "Don't run it"}).click();
  await expect(prompt).toBeHidden();
  await expect(preview.locator('iframe')).toHaveCount(0);
  await expect(page.getByLabel("Paste the AI's reply")).toHaveValue(/<h1>online<\/h1>/);

  await page.getByRole('button', {name: 'Use this version'}).click();
  await prompt.getByRole('button', {name: 'Allow and run it'}).click();
  await expect(page.frameLocator('iframe[title="Online tool"]').getByRole('heading')).toHaveText('online');
});

test('editing a plugin that has not run on this device asks before previewing it', async ({page}) => {
  await gotoPlugins(page);
  await projectCard(page, 'Dictionary Stats').getByRole('button', {name: 'Edit'}).click();
  const preview = page.getByTestId('plugin-studio-preview');
  await expect(preview.getByText('Run this plugin?')).toBeVisible();
  await expect(preview.locator('iframe')).toHaveCount(0);

  await preview.getByRole('button', {name: 'Run plugin'}).click();
  const frame = page.frameLocator('iframe[title="Dictionary Stats"]');
  await expect(frame.locator('body')).toContainText(/entr/i, {timeout: 15000});

  // The same consent as the Run page, so running it there doesn't ask again.
  await page.getByRole('button', {name: 'Plugins', exact: true}).first().click();
  await projectCard(page, 'Dictionary Stats').getByRole('button', {name: 'Run'}).click();
  await expect(frame.locator('body')).toContainText(/entr/i, {timeout: 15000});
  await expect(page.getByText('Run this plugin?')).toBeHidden();
});

test('leaving the studio with unsaved work asks first', async ({page}) => {
  await gotoPlugins(page);
  await page.getByRole('button', {name: 'New plugin'}).click();
  await pasteIntoStudio(page, pluginHtml('Unsaved', {body: '<h1>draft</h1>'}));

  await page.getByRole('button', {name: 'Tasks'}).click();
  await expect(page.getByText('Leave without saving?')).toBeVisible();
  await page.getByRole('button', {name: 'Keep editing'}).click();
  await expect(page.getByTestId('plugin-studio')).toBeVisible();

  await page.getByRole('button', {name: 'Tasks'}).click();
  await page.getByRole('button', {name: 'Leave', exact: true}).click();
  await expect(page).toHaveURL(/\/tasks$/);
});

test('the curated example gallery is offered in full', () => {
  expect(examplePlugins.length).toBeGreaterThanOrEqual(20);
});

// One isolated test per example so failures are attributable and the suite parallelises. Each runs in
// the studio preview without being added, which also exercises preview mode against every example.
for (const example of examplePlugins) {
  test(`example plugin “${example.name}” runs in the studio preview without erroring`, async ({page}) => {
    await page.goto(`/testing/project-view/plugins/examples/${example.key}`);
    await expect(page.getByTestId('plugin-studio')).toBeVisible();

    const frame = page.frameLocator(`iframe[title="${example.name}"]`);
    // The examples' shared state contract: #loading, #error, #empty/#app and an <h1> named like the example.
    // toBeHidden alone also passes when an element doesn't exist, so check each one is there first.
    await expect(frame.locator('#loading')).toBeAttached();
    // Loading clearing proves the plugin finished talking to the project over the bridge.
    await expect(frame.locator('#loading')).toBeHidden({timeout: 20000});
    await expect(frame.locator('#error')).toBeAttached();
    await expect(frame.locator('#error')).toBeHidden();
    await expect(frame.locator('h1').first()).toHaveText(example.name);
    await expect(frame.getByRole('heading', {name: example.name, exact: true, level: 1})).toBeVisible();
    await expect(frame.locator('#app:visible, #empty:visible').first()).toBeVisible();

    for (const width of [page.viewportSize()!.width, 390]) {
      await page.setViewportSize({width, height: 844});
      await expect.poll(() => frame.locator('html').evaluate(html => html.scrollWidth - html.clientWidth),
        {message: `horizontal overflow at a ${width}px viewport`}).toBeLessThanOrEqual(0);
    }
  });
}
