/**
 * Runs only the demo project, with a few words to merge, as a page of its own (vite.config.merge-lab.ts).
 * Throwaway, like the design switch on the merge page.
 */
import '../append-head-hack';
import '../../app.css';
import '../components/ui/format/duration-format-polyfill';
import {mount} from 'svelte';
import {delay} from '$lib/utils/time';

const start = '/testing/project-view/browse';

function status(message: string) {
  const element = document.getElementById('lab-status');
  if (element) element.textContent = message;
}

async function run() {
  // Before the router is imported, since it reads the URL then
  try {
    history.replaceState({}, '', start);
  } catch {
    (window as {mergeLabUrl?: string}).mergeLabUrl = start;
    history.replaceState = () => {};
    history.pushState = () => {};
  }
  const {setupServiceProvider} = await import('$lib/services/service-provider');
  const {setupBrowserAppServices} = await import('$lib/services/browser-app-services');
  const {useEventBus} = await import('$lib/services/event-bus');
  const {setLanguage} = await import('$lib/i18n');
  const {mergeDemoIds, mergeDemoWords} = await import('./demo-words');
  const {navigate} = await import('svelte-routing');
  setupServiceProvider();
  setupBrowserAppServices();
  useEventBus();
  await setLanguage('en');
  document.getElementById('lab-status')?.remove();
  mount((await import('../../App.svelte')).default, {target: document.getElementById('svelte-app')!});

  while (!window.__PLAYWRIGHT_UTILS__?.demoApi) await delay(50);
  const api = window.__PLAYWRIGHT_UTILS__.demoApi;
  for (const word of mergeDemoWords(await api.getPartsOfSpeech())) {
    await api.createEntry(word, {includeComplexFormsAndComponents: false, autoAddMainPublication: false});
  }

  const open = (pair: readonly string[], design: string) => navigate(`/testing/project-view/merge?entryId=${pair[1]}&otherId=${pair[0]}&design=${design}`);
  mount((await import('./LabBar.svelte')).default, {target: document.getElementById('lab-bar')!, props: {
    items: [
      {label: 'Same word twice', open: () => open(mergeDemoIds.duplicate, 'result')},
      {label: 'Two different words', open: () => open(mergeDemoIds.homographs, 'result')},
      {label: 'Singular and plural', open: () => open(mergeDemoIds.plural, 'result')},
      // Which word is open is kept in the URL
      ...'mergeLabUrl' in window ? [] : [{label: 'Start from a word', open: () => navigate(`${start}?entryId=${mergeDemoIds.duplicate[1]}&entryOpen=true`)}],
    ],
  }});
  open(mergeDemoIds.duplicate, 'result');
}

run().catch((error: unknown) => status(`The demo could not start here: ${String(error)}`));
