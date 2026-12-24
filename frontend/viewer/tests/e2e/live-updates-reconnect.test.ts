import {expect, test, type APIRequestContext, type WebSocket} from '@playwright/test';
import {fwLiteBinaryPath, lexboxServer, serverUrl} from './config';
import {CuttableProxy} from './helpers/cuttable-proxy';
import {FwLiteLauncher} from './helpers/fw-lite-launcher';
import {deleteProject} from './helpers/project-operations';
import {ProjectPage} from '../pages/project.page';

// Unique, so that a developer's own project is never deleted.
const code = `reconnect-test-${Date.now()}`;

// Needs no Lexbox: the project is local, and the edits are made through FwLiteWeb's own API.
test('Live updates: words added while the connection is down show up after each reconnect', async ({page, request}, testInfo) => {
  const launcher = new FwLiteLauncher();
  let proxy: CuttableProxy | undefined;
  try {
    await launcher.launch({
      binaryPath: fwLiteBinaryPath,
      serverUrl: serverUrl(lexboxServer),
      logFile: testInfo.outputPath('fw-lite-server.log'),
    });
    const backendUrl = launcher.getBaseUrl();
    const created = await request.post(`${backendUrl}/api/project/create-demo?name=${code}`);
    expect(created.ok()).toBe(true);

    let connection: WebSocket | undefined;
    page.on('websocket', socket => connection = socket);
    proxy = new CuttableProxy(backendUrl);
    await page.goto(`${await proxy.start()}/project/${code}/browse`);
    const projectPage = new ProjectPage(page);
    await projectPage.waitFor();
    await addWord(request, backendUrl, 'aa-connected');
    await expect(projectPage.entriesList.entryWithText('aa-connected')).toBeVisible();

    for (const drop of [1, 2]) {
      proxy.cut();
      await expect.poll(() => connection?.isClosed()).toBe(true);
      await addWord(request, backendUrl, `aa-while-down-${drop}`);
      proxy.restore();

      await expect(projectPage.entriesList.entryWithText(`aa-while-down-${drop}`)).toBeVisible();
      await addWord(request, backendUrl, `aa-after-${drop}`);
      await expect(projectPage.entriesList.entryWithText(`aa-after-${drop}`)).toBeVisible();
    }
  } finally {
    if (launcher.isRunning()) await deleteProject(page, launcher.getBaseUrl(), code);
    await proxy?.stop();
    await launcher.shutdown();
  }
});

async function addWord(request: APIRequestContext, backendUrl: string, word: string) {
  const api = `${backendUrl}/api/mini-lcm/Harmony/${code}`;
  const {vernacular} = await (await request.get(`${api}/writing-systems`)).json() as {vernacular: {wsId: string}[]};
  const response = await request.post(`${api}/entry`, {data: {lexemeForm: {[vernacular[0].wsId]: word}}});
  expect(response.ok()).toBe(true);
}
