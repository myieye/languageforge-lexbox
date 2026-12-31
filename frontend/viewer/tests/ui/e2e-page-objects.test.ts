import {test} from '@playwright/test';
import {HomePage} from '../pages/home.page';
import type {Server} from '../e2e/config';
import {fakeProject, loggedIn, openHome} from './home-fakes';

const server = {hostname: 'lexbox.example', port: 80} as unknown as Server;
const fake = {id: 'lexbox.example:80', displayName: 'Lexbox', authority: 'https://lexbox.example'};
/** The tests in e2e run only with a real server. This notices sooner when the home screen no longer has what they look for. */
test('the home page of the e2e tests finds its way: download, delete, log out', async ({page}) => {
  const remote = fakeProject('Sena 3', {server: fake});
  await openHome(page, {remote: {[fake.id]: [remote]}, servers: [{...loggedIn, server: fake}]});
  const home = new HomePage(page);
  await home.waitFor();
  await home.ensureLoggedIn(server, 'x', 'y');
  await home.downloadProject(server, remote.code);
  await home.deleteLocalProject(remote.code);
  await home.ensureLoggedOut(server);
});
