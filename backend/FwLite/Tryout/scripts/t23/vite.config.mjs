import {mergeConfig} from 'vite'; import base from '/home/user/wt/tryout23/frontend/viewer/vite.config.ts';
export default async env=>mergeConfig(typeof base==='function'?await base(env):base,{server:{origin:'http://localhost:5770'}});
