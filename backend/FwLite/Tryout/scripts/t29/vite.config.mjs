import {createRequire} from 'module';
const r=process.env.VR; const {mergeConfig}=await import(createRequire(r+'/package.json').resolve('vite').replace(/index\.cjs$/,'dist/node/index.js')); const base=(await import(r+'/vite.config.ts')).default;
export default async env=>mergeConfig(typeof base==='function'?await base(env):base,{server:{origin:'http://localhost:'+process.env.VP}});
