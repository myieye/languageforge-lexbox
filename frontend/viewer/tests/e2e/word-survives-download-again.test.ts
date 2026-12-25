import {expect, test} from './helpers/fixtures';
import {ensureProjectCrdtReady, getPendingCrdtChanges} from './helpers/project-operations';
import {lexboxServer, projectCode, testPassword, testUser} from './config';
import {HomePage} from '../pages/home.page';
import {ProjectPage} from '../pages/project.page';

test('Download again: a word added before the local copy was deleted is still there', async ({page, fwLite}) => {
  const homePage = new HomePage(page);
  const projectPage = new ProjectPage(page);
  await homePage.waitFor();
  await homePage.ensureLoggedIn(lexboxServer, testUser, testPassword);
  await ensureProjectCrdtReady(page, lexboxServer, projectCode);
  await homePage.downloadProject(lexboxServer, projectCode);
  await homePage.openLocalProject(projectCode);
  await projectPage.waitFor();

  const word = `kept-${Date.now()}`;
  const gloss = `gloss-of-${word}`;
  const pendingBefore = await getPendingCrdtChanges(page, lexboxServer, projectCode);
  await projectPage.addEntry(word, gloss);
  await expect.poll(() => getPendingCrdtChanges(page, lexboxServer, projectCode)).toBeGreaterThan(pendingBefore);

  await page.goto(fwLite.getBaseUrl());
  await homePage.waitFor();
  await homePage.deleteLocalProject(projectCode);
  await homePage.downloadProject(lexboxServer, projectCode);
  await homePage.openLocalProject(projectCode);
  await projectPage.waitFor();

  await projectPage.entriesList.filterByText(word);
  // With the gloss, because an empty result offers the searched word itself as a new entry
  await expect(projectPage.entriesList.entryWithText(word).filter({hasText: gloss})).toBeVisible();
});
