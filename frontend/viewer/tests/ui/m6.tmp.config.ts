import base from './playwright.config';
export default {...base, projects: [{...base.projects![0], use: {...base.projects![0].use, launchOptions: {executablePath: '/opt/pw-browsers/chromium'}}}], reporter: [['list']]};
