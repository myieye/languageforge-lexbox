import base from '/home/user/wt/sharingapp/frontend/viewer/tests/ui/playwright.config';
export default {...base, workers: 1, timeout: 60000, testDir: '/home/user/wt/sharingapp/frontend/viewer/tests/ui', reporter: [['list']], outputDir: '/tmp/run/sharingapp-pw',
 projects: [{...base.projects![0], use: {...base.projects![0].use, launchOptions: {executablePath: '/opt/pw-browsers/chromium'}}}]};
