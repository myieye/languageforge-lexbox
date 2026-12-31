import {expect, test, type Locator} from '@playwright/test';
import {SortField} from '$lib/dotnet-types/generated-types/MiniLcm/SortField';

test.use({
  launchOptions: {args: ['--use-fake-ui-for-media-stream', '--use-fake-device-for-media-stream']},
});

function borderColors(fields: Locator) {
  return fields.evaluateAll((elements) => [
    ...new Set(elements.map((element) => getComputedStyle(element).borderTopColor)),
  ]);
}

const transparent = 'rgba(0, 0, 0, 0)';

// Texts and rich texts are different editors
for (const {name, fieldId, field} of [
  {name: 'word', fieldId: 'lexemeForm', field: 'input'},
  {name: 'rich text', fieldId: 'sentence', field: '.ProseMirror'},
]) {
  test(`the ${name} in the recording dialog doesn't look like a field to type in`, async ({page}) => {
    await page.goto('/testing/project-view/browse');
    await page.waitForFunction(() => window.__PLAYWRIGHT_UTILS__?.demoApi);
    const entryId = await page.evaluate(
      async (order) => {
        const entries = await window.__PLAYWRIGHT_UTILS__.demoApi.getEntries({offset: 0, count: 500, order});
        return entries.find((e) => e.senses.some((s) => s.exampleSentences.length))!.id;
      },
      {field: SortField.Headword, writingSystem: 'default', ascending: true} as const,
    );
    await page.goto(`/testing/project-view/browse?entryId=${entryId}&entryOpen=true`);

    const editor = page.locator(`[data-field-id="${fieldId}"]:visible`).first();
    await expect(editor.locator(`${field}:read-write`).first()).toBeVisible();
    expect(await borderColors(editor.locator(field))).not.toContain(transparent);

    await editor.getByRole('button', {name: 'Add audio'}).first().click();
    const shown = page.getByRole('dialog').locator(`[data-field-id="${fieldId}"]`);
    await expect(shown.locator(`${field}:read-only`).first()).toBeVisible();
    expect(await borderColors(shown.locator(`${field}, [aria-readonly="true"]`))).toEqual([transparent]);

    // The text can still be reached with the keyboard, e.g. to copy it
    await shown.locator(field).first().focus();
    await expect(shown.locator(field).first()).toBeFocused();
  });
}
