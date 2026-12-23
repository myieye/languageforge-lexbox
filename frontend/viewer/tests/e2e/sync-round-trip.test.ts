import {mkdtemp} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {expect, test} from './helpers/fixtures';
import {ensureProjectCrdtReady, getPendingCrdtChanges} from './helpers/project-operations';
import {FieldWorksRepo} from './helpers/fieldworks-repo';
import {lexboxServer, projectCode, testPassword, testUser} from './config';
import {HomePage} from '../pages/home.page';
import {ProjectPage} from '../pages/project.page';
import type {IEntry} from '../../src/lib/dotnet-types';

test('Round trip: an edit reaches the FieldWorks file and a FieldWorks edit comes back', async ({page, fwLite}) => {
  const homePage = new HomePage(page);
  await homePage.waitFor();
  await homePage.ensureLoggedIn(lexboxServer, testUser, testPassword);
  await ensureProjectCrdtReady(page, lexboxServer, projectCode);
  await homePage.downloadProject(lexboxServer, projectCode);

  const response = await page.request.get(`${fwLite.getBaseUrl()}/api/mini-lcm/Harmony/${projectCode}/entries?count=100`);
  expect(response.ok()).toBe(true);
  const entries = await response.json() as IEntry[];
  const entry = entries.find(e => e.senses.length === 1 && e.senses[0].gloss['en']);
  if (!entry) throw new Error('No entry with a single sense and an English gloss');

  await page.goto(`${fwLite.getBaseUrl()}/project/${projectCode}/browse?entryId=${entry.id}&entryOpen=true`);
  const projectPage = new ProjectPage(page);
  await projectPage.waitFor();
  await projectPage.entryView.waitForEntryLoaded();
  const glossInput = await projectPage.entryView.getGlossInput(0, 'Eng');
  await expect(glossInput).toHaveValue(entry.senses[0].gloss['en']);

  const fwLiteGloss = `from-fw-lite-${Date.now()}`;
  expect(await getPendingCrdtChanges(page, lexboxServer, projectCode)).toBe(0);
  await projectPage.entryView.editGloss(fwLiteGloss, 0, 'Eng');
  await expect.poll(() => getPendingCrdtChanges(page, lexboxServer, projectCode)).toBeGreaterThan(0);
  await projectPage.syncWithFieldWorksClassic({fwdataChanges: 1, crdtChanges: 0});

  // Not in the test results: CI uploads those, and a FieldWorks project can name people
  const cloneDir = join(await mkdtemp(join(tmpdir(), 'fw-lite-e2e-')), projectCode);
  const fieldWorks = await FieldWorksRepo.clone(lexboxServer, projectCode, testUser, testPassword, cloneDir);
  expect(await fieldWorks.getGloss(entry.id, 'en')).toBe(fwLiteGloss);

  const fieldWorksGloss = `from-fieldworks-${Date.now()}`;
  await fieldWorks.changeGloss(entry.id, 'en', fieldWorksGloss);
  await projectPage.syncWithFieldWorksClassic({fwdataChanges: 0, crdtChanges: 1});
  // The server tells FW Lite about the change, so it arrives without another sync
  await expect(glossInput).toHaveValue(fieldWorksGloss);

  // The second sync must not have put the older gloss back
  await fieldWorks.pull();
  expect(await fieldWorks.getGloss(entry.id, 'en')).toBe(fieldWorksGloss);
});
