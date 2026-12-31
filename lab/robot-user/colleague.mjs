// The second person in a FieldWorks project: a window of its own that uses the app's own calls, so that its edits wait in the same queue as
// everybody else's. With --crowd two of three calls go through the HTTP API, at the same moment as an edit from a window (needs #408).
import {wait} from './app.mjs';

export class Colleague {
  n = 0;
  constructor(robot) { this.robot = robot; }
  async start() {
    this.page = await this.robot.context.newPage();
    this.page.setDefaultTimeout(30000);
    await this.page.goto(this.robot.app.url + '/', {timeout: 40000});
  }
  async call(method, ...args) {
    let last;
    for (let i = 0; i < 40; i++) { // the page loads again when the backend was gone
      const r = await this.page.evaluate(async ({code, method, args}) => {
        const provider = window.lexbox?.ServiceProvider?.tryGetService?.('ProjectServicesProvider');
        if (!provider) return {again: 'no backend'};
        try { window.robotProject ??= await provider.openFwDataProject(code); } catch (e) { return {again: String(e)}; }
        if (!window.robotProject) return {again: 'no such project'};
        const lost = new Promise((done) => setTimeout(() => done({again: 'no answer', sent: true}), 25000));
        return Promise.race([lost, window.robotProject.miniLcm.invokeMethodAsync(method, ...args).then((value) => ({value}), (e) => ({error: String(e)}))]);
      }, {code: this.robot.code, method, args}).catch((e) => ({again: e.message, sent: /navigat|closed/.test(e.message)}));
      if ('value' in r || !r.again && !r.error) return r.value ?? undefined;
      last = r.error ?? r.again;
      if (r.error && !/disposed|closed/i.test(r.error)) throw new Error(`${method}: ${r.error.slice(0, 300)}`);
      if (/no answer/.test(last)) await this.page.reload().catch(() => {});
      await wait(300);
    }
    throw new Error(`${method}: ${last}`);
  }
  async api(method, where, body) {
    // two of three through the HTTP API, like another program, at the same moment as the windows
    if (this.robot.options.crowd && !where.startsWith('lab/') && this.n++ % 3) return this.robot.app.request(method, `/api/mini-lcm/FwData/${this.robot.code}/${where}`, body);
    const id = where.split('/')[1];
    if (where.startsWith('entries')) return this.call('GetEntries', {count: 100000, offset: 0});
    if (where === 'parts-of-speech') return this.call('GetPartsOfSpeech');
    if (where === 'semantic-domains') return this.call('GetSemanticDomains');
    if (where.startsWith('lab/merge')) {
      const q = new URLSearchParams(where.split('?')[1]), [source, target] = [await this.call('GetEntry', q.get('source')), await this.call('GetEntry', q.get('target'))];
      return this.call('MergeEntries', source, target, target, q.get('combine') === 'true' ? {[source.senses[0].id]: target.senses[0].id} : {});
    }
    if (method === 'GET') return this.call('GetEntry', id);
    if (method === 'PUT') return this.call('UpdateEntry', body.before, body.after);
    if (method === 'DELETE') return this.call('DeleteEntry', id);
    if (method === 'POST') return this.call('CreateEntry', {citationForm: {}, literalMeaning: {}, note: {}, morphType: 'Stem', components: [], complexForms: [], complexFormTypes: [], publishIn: [], ...body}, {includeComplexFormsAndComponents: true, autoAddMainPublication: true});
    throw new Error('no such call: ' + method + ' ' + where);
  }
}
