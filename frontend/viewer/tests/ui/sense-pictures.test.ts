import {readFile} from 'node:fs/promises';
import {expect, test, type Locator, type Page} from '@playwright/test';

import type {IEntry, IPicture} from '$lib/dotnet-types';
import {DemoProjectPage} from './demo-project.page';

// A valid 96x96 PNG, used to exercise the upload flow without a real image file. It has real
// dimensions (not 1x1) so the rendered image — and the trash button anchored to its corner —
// occupy a realistic, clickable area.
const TEST_PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAGAAAABgCAIAAABt+uBvAAAAjklEQVR42u3QMQ0AAAgDsKlDGJoQiANOriZV0FQPhygQJEiQIEGCBAlCkCBBggQJEiQIQYIECRIkSJAgBAkSJEiQIEGCBCFIkCBBggQJEoQgQYIECRIkSBCCBAkSJEiQIEGCECRIkCBBggQJQpAgQYIECRIkCEGCBAkSJEiQIEEIEiRIkCBBggQhSJCgPwuoEXMcuO2DAAAAAABJRU5ErkJggg==',
  'base64',
);

/**
 * Verifies the Sense "Pictures" field:
 * - a sense with pictures renders the image (loaded via getFileStream into a blob url) + caption
 * - a sense without pictures shows the enabled "+ Add picture" add button, and uploading a file
 *   through it adds a picture that then renders
 *
 * The demo "nyumba" entry (allWsEntry) has two demo pictures on its sense; other demo
 * entries (e.g. "ambuka") have none.
 */
test.describe('Sense pictures', () => {
  test('displays a picture (and its caption) for a sense that has pictures', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();

    await projectPage.selectEntryByFilter('!nyumba');

    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await expect(picturesField).toBeVisible({timeout: 5000});

    // The demo's pre-seeded pictures stand in for a remote media service, so they aren't available
    // locally: the field shows a "Load picture" placeholder rather than auto-loading.
    await expect(picturesField.getByRole('button', {name: 'Load picture'}).first()).toBeVisible({timeout: 5000});
    await expect(picturesField.locator('img')).toHaveCount(0);

    // Clicking downloads it — a blob: src proves the full pipeline ran (getFileStream -> Blob -> object url).
    await loadFirstPicture(picturesField);

    // Caption is rendered from the best analysis alternative (shown regardless of image load).
    await expect(picturesField.getByText(/A traditional house|Uma casa tradicional/)).toBeVisible();
  });

  test('shows an enabled "+ Add picture" button for a sense with no pictures', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();

    // "ambuka" has no pictures, so its Pictures field shows the add button.
    await projectPage.selectEntryByFilter('ambuka');

    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await expect(picturesField).toBeVisible({timeout: 5000});

    const addButton = picturesField.getByRole('button', {name: 'Add picture'});
    await expect(addButton).toBeVisible();
    await expect(addButton).toBeEnabled();
    // The add button is the empty state, so no image should be present yet.
    await expect(picturesField.locator('img')).toHaveCount(0);
  });

  test('uploading a picture through the "+ Add picture" button adds and renders it', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();

    await projectPage.selectEntryByFilter('ambuka');

    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await expect(picturesField).toBeVisible({timeout: 5000});
    await expect(picturesField.locator('img')).toHaveCount(0);

    // Clicking the button opens the OS file picker; drive the hidden input directly instead.
    await picturesField.locator('input[type="file"]').setInputFiles({
      name: 'photo.png',
      mimeType: 'image/png',
      buffer: TEST_PNG,
    });

    // Adding a picture now opens the "Add picture" dialog on an in-memory draft; the picture isn't
    // added to the sense (nor rendered in the field) until it is saved.
    const dialog = page.getByRole('dialog');
    await expect(dialog.getByRole('heading', {name: 'Add picture'})).toBeVisible({timeout: 5000});
    await expect(picturesField.locator('img')).toHaveCount(0);
    await dialog.getByRole('button', {name: 'Add picture'}).click();
    await expect(dialog).toHaveCount(0);

    // An uploaded picture is available locally, so it loads automatically (no "Load picture"
    // placeholder) and renders into a blob url.
    const image = picturesField.locator('img').first();
    await expect(image).toBeVisible({timeout: 5000});
    await expect(image).toHaveAttribute('src', /^blob:/);
    await expect(picturesField.getByRole('button', {name: 'Load picture'})).toHaveCount(0);
  });

  test('re-uploading an existing file adds a second picture that reuses it', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('ambuka');

    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await expect(picturesField).toBeVisible({timeout: 5000});
    const fileInput = picturesField.locator('input[type="file"]');
    const dialog = page.getByRole('dialog');

    // First upload opens the "Add picture" dialog; its button adds the picture. Uploaded files are local,
    // so it loads automatically.
    await fileInput.setInputFiles({name: 'shared.png', mimeType: 'image/png', buffer: TEST_PNG});
    await dialog.getByRole('button', {name: 'Add picture'}).click();
    await expect(picturesField.locator('img').first()).toHaveAttribute('src', /^blob:/, {timeout: 5000});

    // Uploading the same filename again -> Add picture -> server reports AlreadyExists with the existing
    // mediaUri; it's already cached, so the second picture also renders immediately.
    await fileInput.setInputFiles({name: 'shared.png', mimeType: 'image/png', buffer: TEST_PNG});
    await dialog.getByRole('button', {name: 'Add picture'}).click();

    // Both pictures now render an image.
    await expect(picturesField.locator('img')).toHaveCount(2, {timeout: 5000});

    // Both pictures point at the same uploaded file (mediaUri), so the entry-scoped cache backs
    // them with a single shared object URL — the image is loaded once, not once per picture.
    const sources = await picturesField
      .locator('img')
      .evaluateAll((images) => images.map((image) => image.getAttribute('src')));
    expect(sources[0]).toMatch(/^blob:/);
    expect(sources[1]).toBe(sources[0]);
  });

  /** Uploads one picture to "ambuka" (which starts empty) and returns the pictures-field locator. */
  async function addOnePicture(page: Page) {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('ambuka');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await expect(picturesField).toBeVisible({timeout: 5000});
    await picturesField.locator('input[type="file"]').setInputFiles({
      name: 'photo.png', mimeType: 'image/png', buffer: TEST_PNG,
    });
    // Adding a picture now opens the "Add picture" dialog on an in-memory draft; nothing is uploaded
    // or added to the sense until it is saved.
    const dialog = page.getByRole('dialog');
    await dialog.getByRole('button', {name: 'Add picture'}).click();
    await expect(dialog).toHaveCount(0);
    // Once submitted the uploaded picture is local, so it loads automatically; wait for it.
    await expect(picturesField.locator('img').first()).toHaveAttribute('src', /^blob:/, {timeout: 5000});
    return picturesField;
  }

  /** Opens the three-dots actions menu on the first picture in the field. */
  async function openPictureMenu(page: Page, picturesField: Locator) {
    await picturesField.getByRole('button', {name: 'Picture actions'}).first().click();
    // The menu content is portaled to the body (a dropdown at this viewport), so query from the page.
    await expect(page.getByRole('menuitem', {name: 'Edit'})).toBeVisible({timeout: 5000});
  }

  /** Clicks the first "Load picture" placeholder in a scope and waits for its image to load. */
  async function loadFirstPicture(scope: Locator) {
    await scope.getByRole('button', {name: 'Load picture'}).first().click();
    await expect(scope.locator('img').first()).toHaveAttribute('src', /^blob:/, {timeout: 5000});
  }

  /** Adds a picture, opens the edit dialog via the three-dots menu, and returns [picturesField, dialog]. */
  async function openEditor(page: Page) {
    const picturesField = await addOnePicture(page);
    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Edit'}).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible({timeout: 5000});
    return {picturesField, dialog};
  }

  test('the three-dots menu offers Edit/Download/Delete and Edit opens the editor', async ({page}) => {
    const picturesField = await addOnePicture(page);

    // The add button is still present even though a picture now exists...
    await expect(picturesField.getByRole('button', {name: 'Add picture', exact: true})).toBeVisible();
    // ...and there are no field-level Replace/Delete buttons (those live inside the edit dialog).
    await expect(picturesField.getByRole('button', {name: 'Replace picture'})).toHaveCount(0);
    await expect(picturesField.getByRole('button', {name: 'Delete picture'})).toHaveCount(0);

    // The corner three-dots menu exposes the three picture actions.
    await openPictureMenu(page, picturesField);
    await expect(page.getByRole('menuitem', {name: 'Edit'})).toBeVisible();
    await expect(page.getByRole('menuitem', {name: 'Download'})).toBeVisible();
    await expect(page.getByRole('menuitem', {name: 'Delete'})).toBeVisible();

    // Edit reveals the caption editor and the Replace/Delete actions inside the dialog.
    await page.getByRole('menuitem', {name: 'Edit'}).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog.getByText('Caption')).toBeVisible();
    await expect(dialog.getByRole('button', {name: 'Replace picture'})).toBeVisible();
    await expect(dialog.getByRole('button', {name: 'Delete picture'})).toBeVisible();
    await expect(dialog.getByRole('button', {name: 'Cancel'})).toBeVisible();
    await expect(dialog.getByRole('button', {name: 'Save'})).toBeVisible();

    // Save dismisses the dialog (leaving the picture in place).
    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect(dialog).toHaveCount(0);
    await expect(picturesField.getByRole('button', {name: 'Picture actions'})).toBeVisible();
  });

  test('right-clicking a picture opens the actions menu', async ({page}) => {
    const picturesField = await addOnePicture(page);

    await picturesField.getByRole('button', {name: 'View picture'}).click({button: 'right'});
    await expect(page.getByRole('menuitem', {name: 'Edit'})).toBeVisible({timeout: 5000});
    await expect(page.getByRole('menuitem', {name: 'Download'})).toBeVisible();
    await expect(page.getByRole('menuitem', {name: 'Delete'})).toBeVisible();
  });

  test('the three-dots menu Delete removes the picture after confirmation', async ({page}) => {
    const picturesField = await addOnePicture(page);

    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Delete'}).click();
    // Confirm in the delete alert dialog (its confirm button is labelled "Delete picture").
    await page.getByRole('alertdialog').getByRole('button', {name: 'Delete picture', exact: true}).click();

    await expect(picturesField.locator('img')).toHaveCount(0, {timeout: 5000});
    await expect(picturesField.getByRole('button', {name: 'Add picture', exact: true})).toBeVisible();
  });

  test('Delete picture (in the dialog) removes the picture after confirmation', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);

    await dialog.getByRole('button', {name: 'Delete picture'}).click();
    // Confirm in the delete alert dialog (its confirm button is also labelled "Delete picture").
    await page.getByRole('alertdialog').getByRole('button', {name: 'Delete picture', exact: true}).click();

    // Picture is gone and the edit dialog closes; the add button remains.
    await expect(picturesField.locator('img')).toHaveCount(0, {timeout: 5000});
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await expect(picturesField.getByRole('button', {name: 'Add picture', exact: true})).toBeVisible();
  });

  test('Replace, buffered until it is saved, swaps the picture in place', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);
    const fieldImage = picturesField.locator('img').first();
    const originalSrc = await fieldImage.getAttribute('src');

    await dialog.getByRole('button', {name: 'Replace picture'}).click();
    await dialog.locator('input[type="file"]').setInputFiles({
      name: 'replacement.png', mimeType: 'image/png', buffer: TEST_PNG,
    });

    // The replacement is an uploaded (local) file, so the dialog previews it immediately; the field
    // picture is unchanged until it is saved.
    await expect(dialog.locator('img')).toHaveAttribute('src', /^blob:/, {timeout: 5000});
    await expect(fieldImage).toHaveAttribute('src', originalSrc ?? '');

    await dialog.getByRole('button', {name: 'Save'}).click();

    // Now committed: still one picture (replaced, not added), re-loaded into a fresh blob url.
    await expect(picturesField.locator('img')).toHaveCount(1);
    await expect(fieldImage).toHaveAttribute('src', /^blob:/);
    await expect(fieldImage).not.toHaveAttribute('src', originalSrc ?? '', {timeout: 5000});
  });

  test('editing the caption and pressing Save shows it under the picture', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);

    // Type into the first writing system's caption editor and commit the field value (blur).
    const captionEditor = dialog.locator('[contenteditable="true"]').first();
    await captionEditor.click();
    await captionEditor.pressSequentially('Riverbank');
    await captionEditor.evaluate((el) => (el as HTMLElement).blur());

    // Buffered: nothing shows under the field picture until it is saved.
    await expect(picturesField.getByText('Riverbank')).toHaveCount(0);

    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect(picturesField.getByText('Riverbank')).toBeVisible({timeout: 5000});
  });

  test('Cancel discards caption edits', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);

    const captionEditor = dialog.locator('[contenteditable="true"]').first();
    await captionEditor.click();
    await captionEditor.pressSequentially('Discarded');
    await captionEditor.evaluate((el) => (el as HTMLElement).blur());

    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toHaveCount(0);

    // The edit never reached the model, so it isn't shown under the picture.
    await expect(picturesField.getByText('Discarded')).toHaveCount(0);
  });

  test('Download picture (in the dialog) saves the image under its media-server filename', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // "nyumba" has demo pictures whose media-server filename is deterministic (demo-picture.svg).
    await projectPage.selectEntryByFilter('!nyumba');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    // Download works without loading the image; act on the (unloaded) placeholder's actions menu.
    await expect(picturesField.getByRole('button', {name: 'Load picture'}).first()).toBeVisible({timeout: 5000});

    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Edit'}).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible({timeout: 5000});

    const downloadPromise = page.waitForEvent('download');
    await dialog.getByRole('button', {name: 'Download picture'}).click();
    const download = await downloadPromise;
    expect(download.suggestedFilename()).toBe('demo-picture.svg');
  });

  test('the three-dots menu Download saves the image under its media-server filename', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('!nyumba');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await expect(picturesField.getByRole('button', {name: 'Load picture'}).first()).toBeVisible({timeout: 5000});

    const downloadPromise = page.waitForEvent('download');
    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Download'}).click();
    const download = await downloadPromise;
    expect(download.suggestedFilename()).toBe('demo-picture.svg');
  });

  test('clicking a picture opens the fullscreen viewer', async ({page}) => {
    const picturesField = await addOnePicture(page);

    await picturesField.getByRole('button', {name: 'View picture'}).click();
    const viewer = page.getByRole('dialog');
    await expect(viewer).toBeVisible({timeout: 5000});
    await expect(viewer.getByRole('heading', {name: 'Picture', exact: true})).toBeVisible();

    // The picture is shown (loaded into a blob url) and the same three-dots menu is available.
    await expect(viewer.locator('img')).toHaveAttribute('src', /^blob:/, {timeout: 5000});
    await expect(viewer.getByRole('button', {name: 'Picture actions'})).toBeVisible();

    // Focus must move into the dialog on open (APG dialog pattern).
    await expect.poll(() => page.evaluate(() => !!document.activeElement?.closest('[role="dialog"]'))).toBe(true);

    // A freshly-uploaded picture has no caption, and a single picture has no navigation arrows.
    await expect(viewer.getByRole('button', {name: 'Previous picture'})).toHaveCount(0);
    await expect(viewer.getByRole('button', {name: 'Next picture'})).toHaveCount(0);
  });

  test('the fullscreen viewer navigates between pictures and shows their non-empty captions', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // "nyumba" has two pictures, each with an English and Portuguese caption.
    await projectPage.selectEntryByFilter('!nyumba');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    // Load the first picture (click), then click it again to open the viewer.
    await loadFirstPicture(picturesField);

    await picturesField.getByRole('button', {name: 'View picture'}).first().click();
    const viewer = page.getByRole('dialog');
    await expect(viewer).toBeVisible({timeout: 5000});

    await expect(viewer.getByRole('heading', {name: 'Picture 1 / 2'})).toBeVisible();

    // Both non-empty captions of the first picture are shown.
    await expect(viewer.getByText('A traditional house')).toBeVisible();
    await expect(viewer.getByText('Uma casa tradicional')).toBeVisible();

    // At the first picture, Previous is disabled and Next is enabled.
    const previous = viewer.getByRole('button', {name: 'Previous picture'});
    const next = viewer.getByRole('button', {name: 'Next picture'});
    await expect(previous).toBeDisabled();
    await expect(next).toBeEnabled();

    // Next swaps in the second picture's captions and reaches the end.
    await next.click();
    await expect(viewer.getByText('A modern house')).toBeVisible();
    await expect(viewer.getByText('A traditional house')).toHaveCount(0);
    await expect(viewer.getByRole('heading', {name: 'Picture 2 / 2'})).toBeVisible();
    await expect(next).toBeDisabled();
    await expect(previous).toBeEnabled();

    // Picture 2 wasn't pre-loaded, so the viewer shows its own "Load picture" placeholder; loading works here too.
    await expect(viewer.getByRole('button', {name: 'Load picture'})).toBeVisible();
    await loadFirstPicture(viewer);

    // Previous returns to the first picture.
    await previous.click();
    await expect(viewer.getByText('A traditional house')).toBeVisible();
    await expect(previous).toBeDisabled();

    // Arrow keys must work even now, when the just-disabled Previous button has dropped focus to the body.
    await page.keyboard.press('ArrowRight');
    await expect(viewer.getByText('A modern house')).toBeVisible();
    await page.keyboard.press('ArrowLeft');
    await expect(viewer.getByText('A traditional house')).toBeVisible();
  });

  test('deleting the current picture in the viewer advances to the next', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // "nyumba" has two pictures.
    await projectPage.selectEntryByFilter('!nyumba');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await loadFirstPicture(picturesField);
    await picturesField.getByRole('button', {name: 'View picture'}).first().click();
    const viewer = page.getByRole('dialog');
    await expect(viewer).toBeVisible({timeout: 5000});
    await expect(viewer.getByText('A traditional house')).toBeVisible();

    await viewer.getByRole('button', {name: 'Picture actions'}).click();
    await page.getByRole('menuitem', {name: 'Delete'}).click();
    await page.getByRole('alertdialog').getByRole('button', {name: 'Delete picture', exact: true}).click();
    await expect(viewer.getByText('A modern house')).toBeVisible({timeout: 5000});
    await expect(viewer.getByText('A traditional house')).toHaveCount(0);

    // Deleting the last picture closes the viewer.
    await viewer.getByRole('button', {name: 'Picture actions'}).click();
    await page.getByRole('menuitem', {name: 'Delete'}).click();
    await page.getByRole('alertdialog').getByRole('button', {name: 'Delete picture', exact: true}).click();
    await expect(viewer).toHaveCount(0, {timeout: 5000});
  });

  test('the fullscreen viewer Edit hands off to the edit dialog', async ({page}) => {
    const picturesField = await addOnePicture(page);

    await picturesField.getByRole('button', {name: 'View picture'}).click();
    const viewer = page.getByRole('dialog');
    await expect(viewer).toBeVisible({timeout: 5000});

    await viewer.getByRole('button', {name: 'Picture actions'}).click();
    await page.getByRole('menuitem', {name: 'Edit'}).click();

    // The edit dialog takes over (Replace/Save live only there).
    await expect(page.getByRole('button', {name: 'Replace picture'})).toBeVisible({timeout: 5000});
    await expect(page.getByRole('button', {name: 'Save'})).toBeVisible();
  });

  test('the viewer reuses the thumbnail image from the entry-scoped cache (loaded once)', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('!nyumba');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    // Load the thumbnail (click), capture its object URL, then open the viewer.
    await loadFirstPicture(picturesField);
    const thumbnailSrc = await picturesField.locator('img').first().getAttribute('src');

    await picturesField.getByRole('button', {name: 'View picture'}).first().click();
    const viewer = page.getByRole('dialog');
    await expect(viewer).toBeVisible({timeout: 5000});

    // Identical object URL => the cache served the image rather than re-fetching it.
    await expect(viewer.locator('img')).toHaveAttribute('src', thumbnailSrc ?? '', {timeout: 5000});
  });

  test('a caption being typed is there again after Escape and a hidden page, but not after Cancel', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);
    const caption = dialog.locator('.ProseMirror').first();
    async function reopen() {
      await openPictureMenu(page, picturesField);
      await page.getByRole('menuitem', {name: 'Edit'}).click();
    }
    await caption.click();
    await page.keyboard.type('half a caption');
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    expect(await page.evaluate(() => JSON.stringify({...sessionStorage}))).toContain('half a caption');
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);

    await reopen();
    await expect(caption).toHaveText('half a caption');
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toHaveCount(0);

    await reopen();
    await expect(dialog.locator('.ProseMirror').first()).toHaveText('');
  });

  test('a caption of a new picture comes back with the same file only', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('ambuka');
    async function choose(name: string) {
      await page.locator('[data-field-id="pictures"]').first().locator('input[type="file"]')
        .setInputFiles({name, mimeType: 'image/png', buffer: TEST_PNG});
    }
    const dialog = page.getByRole('dialog');
    const caption = dialog.locator('.ProseMirror').first();
    await choose('one.png');
    await caption.click();
    await page.keyboard.type('caption one');
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await choose('two.png');
    await expect(caption).toHaveText('');
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toHaveCount(0);
    await choose('one.png');
    await expect(caption).toHaveText('caption one');
  });

  test('a caption stays in the dialog when the backend refuses it', async ({page}) => {
    const {dialog} = await openEditor(page);
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.demoApi.updatePicture = () => Promise.reject(new Error('Simulated refusal'));
    });
    const caption = dialog.locator('.ProseMirror').first();
    await caption.click();
    await page.keyboard.type('refused caption');
    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect(page.getByText('Simulated refusal').first()).toBeVisible();
    await page.waitForTimeout(500); // by now a closing dialog would be gone
    await expect(caption).toHaveText('refused caption');
  });

  test('a kept caption does not replace one that was changed elsewhere, but is shown to copy', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);
    await dialog.locator('.ProseMirror').first().click();
    await page.keyboard.type('mine');
    await page.keyboard.press('Escape');
    await expect(dialog).toHaveCount(0);
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => Object.values(e.lexemeForm).includes('ambuka') || Object.values(e.citationForm).includes('ambuka'))!;
      const after = structuredClone(entry);
      const {analysis, vernacular} = await api.getWritingSystems();
      after.senses[0].pictures[0].caption = Object.fromEntries(
        [...analysis, ...vernacular].map(({wsId}) => [wsId, {spans: [{text: 'theirs', ws: wsId}]}]));
      await api.updateEntry(entry, after);
    });
    await expect(picturesField).toContainText('theirs');
    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Edit'}).click();
    await expect(dialog.locator('.ProseMirror').first()).toHaveText('theirs');
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'were not saved'})).toContainText('mine');
  });

  for (const isShown of [true, false]) {
    test(`Save does not replace a caption that was changed elsewhere ${isShown ? 'while the dialog was open' : 'just now'}, but shows the own one to copy`, async ({page}) => {
      const {picturesField, dialog} = await openEditor(page);
      await dialog.locator('.ProseMirror').first().click();
      await page.keyboard.type('mine');
      await page.evaluate(async (isShown) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => Object.values(e.lexemeForm).includes('ambuka') || Object.values(e.citationForm).includes('ambuka'))!;
        const after = structuredClone(entry);
        const {analysis, vernacular} = await api.getWritingSystems();
        after.senses.find((s) => s.pictures.length)!.pictures[0].caption = Object.fromEntries(
          [...analysis, ...vernacular].map(({wsId}) => [wsId, {spans: [{text: 'theirs', ws: wsId}]}]));
        if (isShown) await api.updateEntry(entry, after);
        else (api as unknown as {_entries: IEntry[]})._entries = (api as unknown as {_entries: IEntry[]})._entries.map((e) => e.id === after.id ? after : e);
      }, isShown);
      if (isShown) await expect(picturesField).toContainText('theirs');
      await dialog.getByRole('button', {name: 'Save'}).click();
      await expect(dialog).toHaveCount(0);
      await expect(page.locator('[data-sonner-toast]').filter({hasText: 'were not saved'})).toContainText('mine');
      await expect(picturesField).toContainText('theirs');
      await expect(picturesField).not.toContainText('mine');
    });
  }

  test('Save keeps what changed in another language elsewhere while the dialog was open', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);
    await dialog.locator('.ProseMirror').first().click();
    await page.keyboard.type('mine');
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    expect(await page.evaluate(() => JSON.stringify({...sessionStorage}))).toContain('mine');
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => Object.values(e.lexemeForm).includes('ambuka') || Object.values(e.citationForm).includes('ambuka'))!;
      const after = structuredClone(entry);
      const ws = (await api.getWritingSystems()).analysis.at(-1)!.wsId;
      after.senses.find((s) => s.pictures.length)!.pictures[0].caption = {[ws]: {spans: [{text: 'theirs', ws}]}};
      await api.updateEntry(entry, after);
    });
    await expect(picturesField).toContainText('theirs');
    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect(dialog).toHaveCount(0);
    expect(await page.evaluate(() => JSON.stringify({...sessionStorage}))).not.toContain('mine');
    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Edit'}).click();
    await expect(dialog.locator('.ProseMirror').first()).toHaveText('mine');
    await expect(dialog.locator('.ProseMirror').filter({hasText: 'theirs'})).toHaveCount(1);
  });

  for (const isNew of [false, true]) {
    test(`a ${isNew ? 'new' : 'changed'} picture can be submitted again after the connection was lost`, async ({page}) => {
      const projectPage = new DemoProjectPage(page);
      await projectPage.goto();
      await projectPage.selectEntryByFilter('ambuka');
      const picturesField = page.locator('[data-field-id="pictures"]').first();
      const dialog = page.getByRole('dialog');
      const submit = dialog.getByRole('button', {name: isNew ? 'Add picture' : 'Save'});
      async function choose() {
        await picturesField.locator('input[type="file"]').setInputFiles({name: 'one.png', mimeType: 'image/png', buffer: TEST_PNG});
        await expect(dialog).toBeVisible();
      }
      await choose();
      if (!isNew) {
        await dialog.getByRole('button', {name: 'Add picture'}).click();
        await expect(dialog).toHaveCount(0);
        await openPictureMenu(page, picturesField);
        await page.getByRole('menuitem', {name: 'Edit'}).click();
      }
      await dialog.locator('.ProseMirror').first().click();
      await page.keyboard.type('sent twice');
      // Blazor never settles a call whose connection drops, though the backend may have done it
      await page.evaluate((method) => {
        const api = window.__PLAYWRIGHT_UTILS__.demoApi;
        const send = api[method] as (...args: unknown[]) => Promise<IPicture>;
        Object.assign(api, {
          [method]: async (...args: unknown[]) => {
            Object.assign(api, {[method]: send});
            await send.apply(api, args);
            return new Promise(() => {});
          },
        });
      }, isNew ? 'createPicture' as const : 'updatePicture' as const);
      await submit.click();
      await expect(submit).toBeDisabled();
      await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-lost')));
      await expect(page.getByText('The change may not have been saved.')).toBeVisible();
      await expect(submit).toBeEnabled();
      await expect(dialog.locator('.ProseMirror').first()).toHaveText('sent twice');
      await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
      await submit.press('Enter'); // the message is in front of the button
      await expect(dialog).toHaveCount(0);
      await expect(picturesField).toContainText('sent twice');
      await expect(picturesField.locator('img')).toHaveCount(1);
      const stored = await page.evaluate(() => (window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]})._entries
        .find((e) => Object.values(e.lexemeForm).includes('ambuka') || Object.values(e.citationForm).includes('ambuka'))!
        .senses.flatMap((s) => s.pictures).length);
      expect(stored).toBe(1);
    });
  }

  /** Submits a new picture of "ambuka" that is saved, but whose answer never comes. */
  async function addWithoutAnswer(page: Page, caption: string) {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('ambuka');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    const dialog = page.getByRole('dialog');
    async function choose() {
      await picturesField.locator('input[type="file"]').setInputFiles({name: 'one.png', mimeType: 'image/png', buffer: TEST_PNG});
      await expect(dialog).toBeVisible();
    }
    await choose();
    await dialog.locator('.ProseMirror').first().click();
    await page.keyboard.type(caption);
    await page.evaluate(() => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const createPicture = api.createPicture.bind(api);
      api.createPicture = async (...args) => {
        api.createPicture = createPicture;
        await createPicture(...args);
        return new Promise(() => {});
      };
    });
    await dialog.getByRole('button', {name: 'Add picture'}).click();
    await expect(picturesField).toContainText(caption);
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-lost')));
    await expect(page.getByText('The change may not have been saved.')).toBeVisible();
    await page.evaluate(() => window.dispatchEvent(new Event('fwlite-connection-restored')));
    return {projectPage, picturesField, dialog, choose};
  }

  for (const close of ['Escape', 'Cancel']) test(`a new picture that got no answer is found again when its file is chosen again after ${close}, with what others added`, async ({page}) => {
    const {dialog, choose} = await addWithoutAnswer(page, 'mine');
    if (close === 'Escape') await page.keyboard.press('Escape');
    else await dialog.getByRole('button', {name: 'Cancel'}).press('Enter');
    await expect(dialog).toHaveCount(0);
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => Object.values(e.lexemeForm).includes('ambuka') || Object.values(e.citationForm).includes('ambuka'))!;
      const after = structuredClone(entry);
      const ws = (await api.getWritingSystems()).analysis.at(-1)!.wsId;
      after.senses.find((s) => s.pictures.length)!.pictures[0].caption[ws] = {spans: [{text: 'theirs', ws}]};
      await api.updateEntry(entry, after);
    });
    await choose();
    await expect(dialog.locator('.ProseMirror').first()).toHaveText('mine');
    await dialog.getByRole('button', {name: 'Add picture'}).press('Enter');
    await expect(dialog).toHaveCount(0);
    const captions = await page.evaluate(() => (window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]})._entries
      .find((e) => Object.values(e.lexemeForm).includes('ambuka') || Object.values(e.citationForm).includes('ambuka'))!
      .senses.flatMap((s) => s.pictures).map((p) => Object.values(p.caption).map((text) => text.spans[0].text).sort()));
    expect(captions).toEqual([['mine', 'theirs']]);
  });

  test('the file of a new picture that got no answer makes another picture in another word, or once that one is deleted', async ({page}) => {
    const {projectPage, picturesField, dialog, choose} = await addWithoutAnswer(page, 'first');
    await dialog.getByRole('button', {name: 'Cancel'}).press('Enter');
    await expect(dialog).toHaveCount(0);
    const submit = dialog.getByRole('button', {name: 'Add picture'});
    function idsOf(word: string) {
      return page.evaluate((text) => (window.__PLAYWRIGHT_UTILS__.demoApi as unknown as {_entries: IEntry[]})._entries
        .find((e) => Object.values(e.lexemeForm).includes(text) || Object.values(e.citationForm).includes(text))!
        .senses.flatMap((s) => s.pictures ?? []).map((p) => p.id), word);
    }
    const [first] = await idsOf('ambuka');

    await projectPage.selectEntryByFilter('!nyumba');
    await expect(picturesField).toContainText('A traditional house');
    await choose();
    await submit.press('Enter');
    await expect(dialog).toHaveCount(0);
    const others = await idsOf('nyumba');
    expect(others).toHaveLength(3);
    expect(others).not.toContain(first);

    await projectPage.selectEntryByFilter('ambuka');
    await expect(picturesField).toContainText('first');
    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Delete'}).click();
    await page.getByRole('alertdialog').getByRole('button', {name: 'Delete picture', exact: true}).click();
    await expect(picturesField.locator('figure')).toHaveCount(0);
    await choose();
    await submit.press('Enter');
    await expect(dialog).toHaveCount(0);
    const again = await idsOf('ambuka');
    expect(again).toHaveLength(1);
    expect(again).not.toContain(first);
  });

  test('a caption takes no typing while it is being saved', async ({page}) => {
    const {dialog} = await openEditor(page);
    await page.evaluate(() => {
      window.__PLAYWRIGHT_UTILS__.demoApi.updatePicture = () => new Promise(() => {});
    });
    const caption = dialog.locator('.ProseMirror').first();
    await caption.click();
    await page.keyboard.type('sent');
    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect(caption).toHaveAttribute('contenteditable', 'false');
    await expect(caption).toHaveText('sent');
  });

  test('Save says so when the picture was deleted elsewhere, and keeps the caption to copy', async ({page}) => {
    const {picturesField, dialog} = await openEditor(page);
    await dialog.locator('.ProseMirror').first().click();
    await page.keyboard.type('late caption');
    await page.evaluate(async () => {
      const api = window.__PLAYWRIGHT_UTILS__.demoApi;
      const entry = (api as unknown as {_entries: IEntry[]})._entries.find((e) => Object.values(e.lexemeForm).includes('ambuka') || Object.values(e.citationForm).includes('ambuka'))!;
      const sense = entry.senses.find((s) => s.pictures.length)!;
      await api.deletePicture(entry.id, sense.id, sense.pictures[0].id);
    });
    await expect(picturesField.locator('img')).toHaveCount(0);
    await dialog.getByRole('button', {name: 'Save'}).click();
    await expect(page.locator('[data-sonner-toast]').filter({hasText: 'This picture was deleted'})).toBeVisible();
    await expect(dialog.locator('.ProseMirror').first()).toHaveText('late caption');
  });

  test('says so when the meaning is deleted elsewhere while a new picture is open, and shows the caption to copy', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('ambuka');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await picturesField.locator('input[type="file"]').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer: TEST_PNG});
    const dialog = page.getByRole('dialog');
    await dialog.locator('[contenteditable="true"]').first().click();
    await page.keyboard.type('typed caption');

    await page.evaluate(async () => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const [entry] = await demoApi.searchEntries('ambuka');
      await demoApi.deleteSense(entry.id, entry.senses[0].id);
    });

    await expect(dialog).toHaveCount(0);
    const toast = page.locator('[data-sonner-toast]');
    await expect(toast).toContainText('The picture was not saved, because its meaning was deleted or moved');
    await expect(toast).toContainText('typed caption');
    const downloading = page.waitForEvent('download');
    await toast.getByRole('button', {name: 'Download picture'}).click();
    const download = await downloading;
    expect(download.suggestedFilename()).toBe('photo.png');
    expect(await readFile(await download.path())).toEqual(TEST_PNG);
    await expect(toast).toBeVisible(); // the first try can fail or be cancelled
  });

  test('offers the replacement of a picture whose meaning is deleted elsewhere before it is saved', async ({page}) => {
    const {dialog} = await openEditor(page);
    await dialog.locator('input[type="file"]').setInputFiles({name: 'better.png', mimeType: 'image/png', buffer: TEST_PNG});
    await expect(dialog.getByRole('button', {name: 'Save'})).toBeEnabled();

    await page.evaluate(async () => {
      const {demoApi} = window.__PLAYWRIGHT_UTILS__;
      const [entry] = await demoApi.searchEntries('ambuka');
      await demoApi.deleteSense(entry.id, entry.senses[0].id);
    });
    const downloading = page.waitForEvent('download');
    await page.locator('[data-sonner-toast]').getByRole('button', {name: 'Download picture'}).click();
    expect((await downloading).suggestedFilename()).toBe('better.png');
  });

  test('says nothing of a deleted meaning when another word is opened over the dialog', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('ambuka');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await picturesField.locator('input[type="file"]').setInputFiles({name: 'photo.png', mimeType: 'image/png', buffer: TEST_PNG});
    await expect(page.getByRole('dialog')).toBeVisible();
    const other = await page.evaluate(async () => (await window.__PLAYWRIGHT_UTILS__.demoApi.searchEntries('nyumba'))[0].id);
    await page.evaluate((id) => {
      const url = new URL(location.href);
      url.searchParams.set('entryId', id);
      history.pushState(null, '', url);
      dispatchEvent(new PopStateEvent('popstate'));
    }, other);
    await expect(page.getByRole('dialog')).toHaveCount(0);
    await page.waitForTimeout(500);
    await expect(page.locator('[data-sonner-toast]')).toHaveCount(0);
  });

  test('Cancel also discards a caption that was kept before the new picture was replaced', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await projectPage.selectEntryByFilter('ambuka');
    const dialog = page.getByRole('dialog');
    const caption = dialog.locator('.ProseMirror').first();
    async function choose(within: Locator, name: string) {
      await within.locator('input[type="file"]').setInputFiles({name, mimeType: 'image/png', buffer: TEST_PNG});
    }
    const field = page.locator('[data-field-id="pictures"]').first();
    await choose(field, 'one.png');
    await caption.click();
    await page.keyboard.type('discarded');
    // Android hides the page while its file picker is open
    await page.evaluate(() => window.dispatchEvent(new Event('pagehide')));
    expect(await page.evaluate(() => JSON.stringify({...sessionStorage}))).toContain('discarded');
    const preview = await dialog.locator('img').getAttribute('src');
    await choose(dialog, 'two.png');
    await expect(dialog.locator('img')).not.toHaveAttribute('src', preview ?? '');
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toHaveCount(0);
    await choose(field, 'one.png');
    await expect(caption).toHaveText('');
  });

  test('loading a remote-only picture from inside the edit dialog updates the field thumbnail', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // "nyumba"'s pictures are remote-only, so the field starts showing a "Load picture" placeholder.
    await projectPage.selectEntryByFilter('!nyumba');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    const firstPicture = picturesField.locator('figure').first();
    await expect(firstPicture.getByRole('button', {name: 'Load picture'})).toBeVisible({timeout: 5000});

    // Open the edit dialog on the (still unloaded) picture and load it from *inside* the dialog.
    await openPictureMenu(page, picturesField);
    await page.getByRole('menuitem', {name: 'Edit'}).click();
    const dialog = page.getByRole('dialog');
    await expect(dialog).toBeVisible({timeout: 5000});
    await loadFirstPicture(dialog);

    // The field and dialog share one entry-scoped image cache, so loading in the dialog must light up
    // the field thumbnail too — no placeholder, no second download — even once the dialog is closed.
    await dialog.getByRole('button', {name: 'Cancel'}).click();
    await expect(dialog).toHaveCount(0);
    await expect(firstPicture.locator('img')).toHaveAttribute('src', /^blob:/, {timeout: 5000});
    await expect(firstPicture.getByRole('button', {name: 'Load picture'})).toHaveCount(0);
  });

  test('clicking the viewer captions collapses to the first caption and expands again', async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    // "nyumba"'s first picture has two captions (English + Portuguese), i.e. more than one line.
    await projectPage.selectEntryByFilter('!nyumba');
    const picturesField = page.locator('[data-field-id="pictures"]').first();
    await loadFirstPicture(picturesField);
    await picturesField.getByRole('button', {name: 'View picture'}).first().click();
    const viewer = page.getByRole('dialog');
    await expect(viewer).toBeVisible({timeout: 5000});

    // Expanded by default: both captions are shown.
    await expect(viewer.getByText('A traditional house')).toBeVisible();
    await expect(viewer.getByText('Uma casa tradicional')).toBeVisible();

    const toggle = viewer.getByRole('button', {name: 'Show or hide captions'});
    // A disclosure chevron signals the toggle; it points up (rotated) while expanded.
    const chevron = toggle.locator('.i-mdi-chevron-down');
    await expect(chevron).toBeVisible();
    await expect(chevron).toHaveClass(/rotate-180/);

    // Collapse: only the first non-empty caption remains, and the chevron points down.
    await toggle.click();
    await expect(viewer.getByText('Uma casa tradicional')).toHaveCount(0);
    await expect(viewer.getByText('A traditional house')).toBeVisible();
    await expect(chevron).not.toHaveClass(/rotate-180/);

    // Expand again: both captions return and the chevron points up.
    await toggle.click();
    await expect(viewer.getByText('Uma casa tradicional')).toBeVisible();
    await expect(chevron).toHaveClass(/rotate-180/);
  });

  test('a downloaded image reloads automatically (no re-click) after navigating away and back', async ({page, browserName}) => {
    // Flaky under WebKit: after navigating away and back the reloaded image's blob: src doesn't
    // always appear within the timeout (image-load timing). Tracked in #2678.
    test.skip(browserName === 'webkit', 'WebKit image-reload timing flakiness — see #2678');
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();

    // "nyumba"'s first picture is remote-only, so it starts as a "Load picture" placeholder. Click
    // it to download the file, which then lives locally (server-side cache).
    await projectPage.selectEntryByFilter('!nyumba');
    let picturesField = page.locator('[data-field-id="pictures"]').first();
    await loadFirstPicture(picturesField);

    // Navigate to a different entry, then back to "nyumba". The entry-scoped cache is torn down, but
    // ensureLocal (downloadIfMissing=false) finds the now-local file...
    await projectPage.selectEntryByFilter('ambuka');
    await projectPage.selectEntryByFilter('!nyumba');

    // ...so that picture displays again on its own — no "Load picture" placeholder, no re-click and
    // no extra remote download. (The object URL differs: a fresh cache minted a new one.) Scope to
    // the first picture: "nyumba"'s other pictures were never downloaded, so they stay placeholders.
    picturesField = page.locator('[data-field-id="pictures"]').first();
    const firstPicture = picturesField.locator('figure').first();
    await expect(firstPicture.locator('img')).toHaveAttribute('src', /^blob:/, {timeout: 5000});
    await expect(firstPicture.getByRole('button', {name: 'Load picture'})).toHaveCount(0);
  });
});
