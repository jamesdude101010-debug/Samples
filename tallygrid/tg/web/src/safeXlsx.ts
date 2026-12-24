import type {Imported} from './files';
export function workbookError(error:unknown):Error{
  const text=error instanceof Error?error.message:String(error??'');
  return new Error(text?'This file is not a readable XLSX workbook.':'This file could not be read.');
}
/** Parses in a throwaway worker so file-parser failures and timeouts cannot block the page. */
export function importXlsx(data:ArrayBuffer,make=()=>new Worker(new URL('./xlsx.worker.ts',import.meta.url),{type:'module'}),ms=60000):Promise<Imported[]>{
  return new Promise((resolve,reject)=>{
    let settled=false;
    const w=make();
    const finish=(error?:Error,value?:Imported[])=>{
      if(settled)return;
      settled=true;
      clearTimeout(timer);
      w.terminate();
      if(error)reject(error);else resolve(value??[]);
    };
    const timer=setTimeout(()=>finish(new Error('This file took too long to read, so the import was stopped.')),ms);
    w.onmessage=e=>finish(e.data.error?workbookError(e.data.error):undefined,e.data.error?undefined:e.data.data);
    w.onmessageerror=()=>finish(new Error('This file could not be read.'));
    w.onerror=()=>finish(new Error('This file could not be read.'));
    try{w.postMessage(data,[data])}
    catch(error){finish(new Error(error instanceof Error?error.message:'This file could not be read.'))}
  });
}
