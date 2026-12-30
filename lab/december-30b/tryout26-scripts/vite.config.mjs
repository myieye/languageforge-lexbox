import {mergeConfig} from 'vite'; import base from '/home/user/wt/tryout26/frontend/viewer/vite.config.ts';
export default async env=>mergeConfig(typeof base==='function'?await base(env):base,{server:{port:5921,strictPort:true,origin:'http://localhost:5921'}});
