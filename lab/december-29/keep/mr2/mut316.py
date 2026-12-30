import subprocess,os
r='/home/user/wt/mr2-addwords/frontend/viewer/'
f=r+'src/project/add-words/added-words.svelte.ts'
o=open(f).read()
M={
'none':('',''),
'gone stays dropped':("!(await this.#startOver(data))","true"),
'merge not asked':("if (!(await unlessConnectionLost(() => this.#options.api().getMergedInto(data.id)))) return false;","return false;"),
'deleted comes back for text':("if (!(await unlessConnectionLost(() => this.#options.api().getMergedInto(data.id)))) return false;",""),
'moved sense kept':("if (existing) this.#replaceMovedSense(data, existing);",""),
'saved kept':("pictureId: randomId(), saved: undefined});","pictureId: randomId()});"),
'old id kept in store':("await this.#forget({id: goneId});",""),
'gloss not again':("data.saved = {...data.saved, gloss: undefined};",""),
'same sense id':("Object.assign(data, {id: randomId(), senseId: randomId(), pictureId","Object.assign(data, {id: randomId(), pictureId"),
'same picture id':("senseId: randomId(), pictureId: randomId(), saved: undefined}","senseId: randomId(), saved: undefined}"),
'not stored before':("    await this.#store({...data});\n    await this.#forget({id","    await this.#forget({id"),
'only photo counts':("if (!this.#isNew(data, 'recording') && !this.#isNew(data, 'photo')) {","if (!this.#isNew(data, 'photo')) {"),
'new sense always':("if (!wasSaved || entry.senses.some(({id}) => id === data.senseId)) return;","if (!wasSaved) return;"),
'topic only not saved':("(data.topic || data.saved.gloss || data.saved.photo)","(data.saved.gloss || data.saved.photo)"),
'marked not shown':("this.word = marked ?? word;","this.word = word;"),
}
env=dict(os.environ,PATH='/root/.dotnet:'+os.environ['PATH'])
try:
  for k,(a,b) in M.items():
    if k not in ('none','same picture id','not stored before','topic only not saved','marked not shown'): continue
    assert a in o,k
    open(f,'w').write(o.replace(a,b,1) if a else o)
    p=subprocess.run(['pnpm','vitest','run','--project','unit','src/project/add-words/added-words.svelte.test.ts'],cwd=r,env=env,capture_output=True,text=True,timeout=100)
    t=[l.strip() for l in p.stdout.split('\n') if '×' in l or 'Tests ' in l]
    print(k,'=>',' | '.join(t)[:330] or p.stderr[-300:],flush=True)
finally: open(f,'w').write(o)
