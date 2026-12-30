import base from './playwright.config';
export default {...base, testDir: '.', testMatch: /.*\.(test|shot)\.ts/, reporter: [['list']], outputDir: '/tmp/run/t27-pw/out',
 projects: [{...base.projects![0], use: {...base.projects![0].use, launchOptions: {executablePath: '/opt/pw-browsers/chromium'}}}]};
