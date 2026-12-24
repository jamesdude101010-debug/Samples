// Unsent edits survive refresh. One record per operation, so two tabs never overwrite each other's queue.
// Keys include the user so accounts sharing a browser never mix.
const db=new Promise<IDBDatabase>((ok,no)=>{const q=indexedDB.open('tallygrid',1);q.onupgradeneeded=()=>q.result.createObjectStore('q');q.onsuccess=()=>ok(q.result);q.onerror=()=>no(q.error)});
const run=async(mode:IDBTransactionMode,f:(s:IDBObjectStore)=>IDBRequest)=>{const d=await db;return new Promise<any>((ok,no)=>{const q=f(d.transaction('q',mode).objectStore('q'));q.onsuccess=()=>ok(q.result);q.onerror=()=>no(q.error)})};
let seq=0;
const slot=(k:string,op:any)=>`${k}|${op.at}|${op.opId}`;
export const putOp=(k:string,op:any)=>{op.at??=String(Date.now()).padStart(14,'0')+String(seq++).padStart(6,'0');return run('readwrite',s=>s.put(op,slot(k,op)))};
export const dropOp=(k:string,op:any)=>run('readwrite',s=>s.delete(slot(k,op)));
export async function loadQueue(k:string):Promise<any[]>{
  // Phase 3 stored the whole queue as one array under the key; move it across.
  const old=await run('readonly',s=>s.get(k));
  if(old){for(const op of old)await putOp(k,op);await run('readwrite',s=>s.delete(k))}
  return run('readonly',s=>s.getAll(IDBKeyRange.bound(k+'|',k+'|\uffff')));
}
export async function clearQueue(k:string){await run('readwrite',s=>s.delete(IDBKeyRange.bound(k+'|',k+'|\uffff')))}
