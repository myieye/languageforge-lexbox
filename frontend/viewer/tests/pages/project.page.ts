import {expect, type Page} from '@playwright/test';
import {EntriesListComponent} from './entries-list.component';
import {EntryViewComponent} from './entry-view.component';

/**
 * The project's browse view: entries list on the left, entry detail/edit on the right.
 * Used by both the in-memory-demo UI tests and the real-backend e2e tests.
 */
export class ProjectPage {
  readonly entriesList: EntriesListComponent;
  readonly entryView: EntryViewComponent;

  constructor(readonly page: Page) {
    this.entriesList = new EntriesListComponent(page);
    this.entryView = new EntryViewComponent(page);
  }

  async waitFor() {
    await this.page.waitForLoadState('load');
    // Right after a download, the project and its sync status can both show one
    await expect(this.page.locator('.i-mdi-loading')).toHaveCount(0, {timeout: 30_000});
    await this.page.waitForFunction(() => document.fonts.ready);
    await expect(this.page.locator('.animate-pulse')).toHaveCount(0);
    await expect(this.page.getByRole('textbox', {name: 'Filter'})).toBeVisible();
    await expect(this.page.getByRole('button', {name: 'Headword'})).toBeVisible();
    // Entries hydrate after the table shell renders, so poll instead of one-shotting.
    await expect.poll(() => this.entriesList.entryRows.count()).toBeGreaterThan(5);
    // Rows mount as skeletons first (and count as rows above), so this has to follow the poll.
    await expect(this.entriesList.skeletons).toHaveCount(0);
    // The list adds rows over several frames as it measures them, and hides each one until it's measured.
    await expect(this.entriesList.entryRows.filter({visible: false})).toHaveCount(0);
  }

  async selectEntryByFilter(filter: string) {
    await this.entriesList.filterByText(filter);
    await this.entriesList.entryWithText(filter).click();
    await this.entryView.waitForEntryLoaded();
  }

  async addEntry(lexeme: string, gloss: string) {
    await this.page.getByRole('button', {name: /new (entry|word)/i}).first().click();
    const dialog = this.page.getByRole('dialog');
    await dialog.locator('[data-field-id="lexemeForm"] input').first().fill(lexeme);
    await dialog.locator('[data-field-id="gloss"] input').first().fill(gloss);
    await dialog.getByRole('button', {name: /create entry|add word/i}).click();
    await expect(dialog).toBeHidden();
  }

  /** Syncs with the FieldWorks project in Lexbox and checks how many changes each side got. */
  async syncWithFieldWorksClassic({fwdataChanges, crdtChanges}: {fwdataChanges: number; crdtChanges: number}) {
    function changes(count: number) {
      return count === 1 ? '1 change' : `${count} changes`;
    }
    await this.page.getByRole('button', {name: 'Sync Changes'}).click();
    const dialog = this.page.getByRole('dialog');
    await dialog.getByRole('button', {name: 'FieldWorks Classic (in Lexbox)'}).click();
    await dialog.getByRole('button', {name: 'Sync', exact: true}).click();
    await expect(
      this.page.getByText(
        `Sync complete. ${changes(fwdataChanges)} were applied to FieldWorks Classic. ${changes(crdtChanges)} were applied to FieldWorks Lite.`,
      ),
    ).toBeVisible({timeout: 120_000});
    // It closes itself, except when a change from the server arrives while it checks for more changes
    await expect(async () => {
      if (await dialog.isVisible()) await this.page.keyboard.press('Escape');
      await expect(dialog).toBeHidden({timeout: 1000});
    }).toPass({timeout: 30_000});
  }
}
