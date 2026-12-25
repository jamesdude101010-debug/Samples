/** Live document state: socket, offline queue, optimistic overlay, presence and undo history. */
import {uuid} from './uuid';
import {useEffect,useRef,useState} from 'react';
import {Store,isSpecial} from './store';
import {loadQueue,putOp,dropOp,clearQueue} from './queue';
import {patchMeta} from '../../shared/meta';
import type {Axis} from '../../shared/axis';
export type Cell={input:string,style:any};
export type Sheet={id:string,name:string,layout:{rows:Axis,cols:Axis},meta:any};
export type Peer={key:string,name:string,sel?:{sheet:string,r:number,c:number,r2?:number,c2?:number}};
export const EMPTY:Cell={input:'',style:{}};
const CHUNK=5000;

export function useDoc(id:string){
  const stores=useRef(new Map<string,Store>()),base=useRef<{sheets:Sheet[],meta:any}>({sheets:[],meta:{}}),pending=useRef<any[]>([]),ws=useRef<WebSocket>(undefined),rev=useRef(0),client=useRef(uuid()),epoch=useRef(''),key=useRef('');
  const undos=useRef<string[][]>([]),redos=useRef<string[][]>([]);
  const[tick,setTick]=useState(0),[role,setRole]=useState(''),[note,setNote]=useState('Connecting…'),[peers,setPeers]=useState<Peer[]>([]),[title,setTitle]=useState(''),[commentTick,setComments]=useState(0),[me,setMe]=useState<any>();
  const draw=()=>setTick(x=>x+1);
  /** Unacknowledged cell values by sheet; n counts the queued operations touching each cell. */
  const unsaved=useRef(new Map<string,Map<string,{n:number,e:[number,number,Cell]}>>());
  const lay=(p:any)=>{
    if(p.type!=='cells')return;
    let m=unsaved.current.get(p.sheet);if(!m)unsaved.current.set(p.sheet,m=new Map());
    for(const x of p.cells){const k=x.r+','+x.c,o=m.get(k),v=o?.e[2]??stores.current.get(p.sheet)?.cells.get(k)?.[2]??EMPTY;
      m.set(k,{n:(o?.n??0)+1,e:[x.r,x.c,{input:x.input??v.input,style:x.clear?{...x.style}:{...v.style,...x.style}}]})}
  };
  const unlay=(p:any)=>{
    const m=p.type==='cells'?unsaved.current.get(p.sheet):undefined;if(!m)return;
    for(const x of p.cells){const k=x.r+','+x.c,o=m.get(k);if(o&&--o.n<=0)m.delete(k)}
  };
  const relay=()=>{unsaved.current.clear();pending.current.forEach(lay)};
  const saveHistory=()=>{try{localStorage.setItem('tg-undo:'+key.current,JSON.stringify([undos.current.slice(-100),redos.current.slice(-100)]))}catch{/* private window */}};
  const flush=()=>{if(ws.current?.readyState===1&&pending.current[0])ws.current.send(JSON.stringify(pending.current[0]))};
  const shift=()=>{const p=pending.current.shift();if(p){unlay(p);dropOp(key.current,p)}return p};
  /** Remember an acknowledged change on the right undo stack. Operations of one user action share a group. */
  const record=(p:any)=>{
    if(!['cells','sort','meta','doc.meta','axis.insert','axis.delete','axis.move','cells.shift','sheet.add','sheet.duplicate','sheet.delete','sheet.rename','sheet.move','range.move','rows.add','format','undo'].includes(p.type))return;
    const stack=p.type!=='undo'?undos.current:p.redo?undos.current:redos.current;
    if(p.type!=='undo')redos.current=[];
    const top=stack[stack.length-1];
    if(p.group&&(stack as any).group===p.group&&top)top.push(p.opId);else stack.push([p.opId]);
    (stack as any).group=p.group;saveHistory();
  };
  useEffect(()=>{
    let stop=false,timer:number;
    const connect=()=>{
      const s=new WebSocket(`${location.protocol==='https:'?'wss':'ws'}://${location.host}/api/documents/${id}/live`);ws.current=s;
      let first=true;
      const put=(c:any)=>{let st=stores.current.get(c.sheet_id);if(!st)stores.current.set(c.sheet_id,st=new Store());st.set(+c.row_id,+c.col_id,{input:c.input,style:c.style})};
      s.onmessage=e=>{
        const m=JSON.parse(e.data);
        if(m.type==='presence'){setPeers(m.peers);return}
        if(m.type==='comments'){setComments(x=>x+1);return}
        if(m.type==='title'){setTitle(m.title);return}
        if(m.type==='role'){setRole(m.role);return}
        if(m.type==='snapshot'){stores.current=new Map();m.cells.forEach(put);rev.current=m.revision;epoch.current=m.epoch??'';setRole(m.role);base.current={sheets:m.sheets,meta:m.meta??{}};relay();if(first){setNote('');setComments(x=>x+1)}}
        if(m.type==='op'){m.cells.forEach(put);rev.current=m.revision;
          if(m.replaced!==null)setNote(`Two people edited the same cell. The later value was kept; the replaced value was “${m.replaced}”.`);}
        if(m.type==='meta'){rev.current=m.revision;const b=base.current;
          base.current=m.sheet?{...b,sheets:b.sheets.map(x=>x.id===m.sheet?{...x,meta:m.meta}:x)}:{...b,meta:m.meta}}
        if(m.type==='reject')setNote(m.reason);
        const mine=m.opId&&pending.current[0]?.opId===m.opId;
        if(mine){const p=shift();if(m.type!=='reject')record(p)}
        else if(m.type==='op'&&pending.current.length)relay();
        if(mine||(first&&m.type==='snapshot'))flush();
        first=false;draw();
      };
      s.onclose=e=>{
        if(stop)return;
        if(e.code===4403){stores.current.clear();base.current={sheets:[],meta:{}};pending.current=[];unsaved.current.clear();clearQueue(key.current);setPeers([]);setRole('');setNote('Your access was removed.');draw();return}
        // An operation the server cannot parse would otherwise be resent for ever.
        if(e.code===4400&&pending.current[0]){shift();setNote('A change was refused as invalid and was not saved.')}
        else setNote(e.code===1012?'The server is restarting or restoring. Reconnecting…':'Disconnected. Reconnecting…');
        timer=window.setTimeout(connect,1000);
      };
    };
    fetch('/api/documents/'+id).then(r=>r.json()).then(d=>{setTitle(d.title??'');if(!d.title)setNote('This spreadsheet is not available to you.')});
    fetch('/api/me').then(r=>r.json()).then(async u=>{
      setMe(u);key.current=u.id+':'+id;
      try{const h=JSON.parse(localStorage.getItem('tg-undo:'+key.current)??'null');if(h){undos.current=h[0];redos.current=h[1]}}catch{/* ignore */}
      pending.current=await loadQueue(key.current);relay();if(!stop)connect();
    });
    return()=>{stop=true;clearTimeout(timer);ws.current?.close()};
  },[id]);

  // Server state with this client's unacknowledged changes laid on top.
  let sheets=base.current.sheets,docMeta=base.current.meta;
  for(const p of pending.current){
    if(p.type==='meta')sheets=sheets.map(s=>s.id===p.sheet?{...s,meta:patchMeta(s.meta,p.patch).next}:s);
    if(p.type==='doc.meta')docMeta=patchMeta(docMeta,p.patch).next;
  }
  const raw=(sheet:string,r:number,c:number):Cell=>{const k=r+','+c;return unsaved.current.get(sheet)?.get(k)?.e[2]??stores.current.get(sheet)?.cells.get(k)?.[2]??EMPTY};
  /** What a sheet holds, by stable id, including changes not yet acknowledged. */
  const index=(sheet:string)=>{
    const store=stores.current.get(sheet)??new Store(),mine=new Map<string,[number,number,Cell]>();
    for(const[k,v]of unsaved.current.get(sheet)??[])mine.set(k,v.e);
    const rows=new Set(store.rows.keys()),cols=new Set(store.cols.keys()),special=new Map<string,[number,number,Cell]>();
    for(const k of store.special)special.set(k,store.cells.get(k)!);
    for(const[k,e]of mine){const v=e[2];if(v.input!==''){rows.add(e[0]);cols.add(e[1])}if(isSpecial(v))special.set(k,e);else special.delete(k)}
    const all=()=>{const out=[...mine.values()].filter(e=>e[2].input!==''||Object.keys(e[2].style).length);
      for(const[k,e]of store.cells)if(!mine.has(k))out.push(e);return out};
    return{rows,cols,special:[...special.values()].filter(Boolean),all};
  };

  const send=(body:any,baseRevision=rev.current,group?:string)=>{
    const op={opId:uuid(),clientId:client.current,baseRevision,epoch:epoch.current,group,...body};
    pending.current.push(op);lay(op);putOp(key.current,op);draw();if(pending.current.length===1)flush();
  };
  /** Write cells by stable id, split into server-sized operations that undo together. */
  const writeIds=(sheet:string,list:object[],baseRevision?:number,group=uuid())=>{
    for(let i=0;i<list.length;i+=CHUNK)send({type:'cells',sheet,cells:list.slice(i,i+CHUNK)},baseRevision,group);
  };
  const history=(redo=false)=>{
    const group=(redo?redos:undos).current.pop();if(!group)return;saveHistory();
    const g=uuid();for(const target of[...group].reverse())send({type:'undo',target,redo},rev.current,g);
  };
  const presence=(sel:object)=>{if(ws.current?.readyState===1)ws.current.send(JSON.stringify({type:'presence',...sel}))};
  return{tick,role,note,setNote,peers,title,setTitle,commentTick,me,sheets,docMeta,raw,index,send,writeIds,history,presence,rev,saving:pending.current.length>0};
}
