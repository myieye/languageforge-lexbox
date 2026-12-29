import config from './playwright.config';
export default {...config, projects: config.projects!.filter(p => p.name === 'chromium').map(p => ({...p, use: {...p.use, launchOptions: {executablePath: '/opt/pw-browsers/chromium'}}}))};
