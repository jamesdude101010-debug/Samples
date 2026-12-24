import type {Imported} from './files';
/** Parses in a throwaway worker: the bundled XLSX parser has known flaws, so it must not run on the page. */
export function importXlsx(data:ArrayBuffer,make=()=>new Worker(new URL('./xlsx.worker.ts',import.meta.url),{type:'module'}),ms=60000):Promise<Imported[]>{
  return new Promise((resolve,reject)=>{
    const w=make();
    const done=()=>{clearTimeout(timer);w.terminate()};
    const timer=setTimeout(()=>{done();reject(new Error('This file took too long to read, so the import was stopped.'))},ms);
    w.onmessage=e=>{done();if(e.data.error)reject(new Error(e.data.error));else resolve(e.data.data)};
    w.onerror=()=>{done();reject(new Error('This file could not be read.'))};
    w.postMessage(data,[data]);
  });
}
