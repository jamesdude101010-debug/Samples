import {test,expect,beforeAll} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';
import {shift} from '../shared/refs';

let p:PGlite,db:any;
beforeAll(async()=>{p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  db={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))}},60000);

async function setup(){
  const[doc,user,sheet,client]=[id(),id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,$2,'x','n')",[user,user+'@x.io']);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const rev=async()=>Number((await p.query<any>('SELECT revision FROM documents WHERE id=$1',[doc])).rows[0].revision);
  const send=async(body:any,base?:number,from:string=client)=>{const opId=id();return{opId,out:await apply(db,doc,user,{opId,clientId:from,baseRevision:base??await rev(),sheet,...body})}};
  const set=(r:number,c:number,input:string,base?:number,from?:string)=>send({type:'cells',cells:[{r,c,input}]},base,from);
  const read=async(r:number,c:number)=>(await p.query<any>('SELECT input FROM cells WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3',[sheet,String(r),String(c)])).rows[0]?.input??'';
  const meta=async()=>(await p.query<any>('SELECT meta FROM sheets WHERE id=$1',[sheet])).rows[0].meta;
  const state=async()=>JSON.stringify([
    (await p.query<any>("SELECT row_id,col_id,input,style FROM cells WHERE sheet_id=$1 AND (input<>'' OR style<>'{}') ORDER BY row_id,col_id",[sheet])).rows,
    await meta(),(await p.query<any>('SELECT layout FROM sheets WHERE id=$1',[sheet])).rows[0].layout],(k,v)=>k==='next'?undefined:v);
  const undo=(target:string,redo=false)=>send({type:'undo',target,redo});
  return{doc,user,sheet,send,set,read,meta,state,undo,rev};
}
const insertAt=(r:number,c=0)=>({type:'cells.shift',dim:'r',del:false,range:[r,c,r,c]});
const removeAt=(r:number,c=0)=>({type:'cells.shift',dim:'r',del:true,range:[r,c,r,c]});

test('a queued edit and formula follow their cell through a cell shift',async()=>{
  const t=await setup();await t.set(1,0,'target');const before=await t.rev();
  await t.send(insertAt(0));
  await t.set(1,0,'edited offline',before);await t.set(0,3,'=A2',before);
  expect([await t.read(1,0),await t.read(2,0),await t.read(0,3)]).toEqual(['','edited offline','=A3']);
});
test('a queued edit for a deleted cell is refused and the text is returned',async()=>{
  const t=await setup();await t.set(0,0,'a');await t.set(1,0,'b');const before=await t.rev();
  await t.send(removeAt(0));
  const{out}=await t.set(0,0,'my words',before);
  expect(out.type).toBe('reject');expect(out.reason).toContain('my words');expect(await t.read(0,0)).toBe('b');
  const later=await t.rev();await t.send({type:'axis.delete',dim:'r',ids:[5]});
  expect((await t.set(5,0,'gone',later)).out.type).toBe('reject');
});
test('a version restore is not overwritten by an earlier queued edit',async()=>{
  const t=await setup();await t.set(0,0,'v1');
  const version=id();
  await p.query("INSERT INTO versions(id,document_id,revision,name,author_id,data) VALUES($1,$2,1,'v',$3,$4)",[version,t.doc,t.user,JSON.stringify({meta:{},sheets:(await p.query('SELECT id,name,position,layout,meta FROM sheets WHERE id=$1',[t.sheet])).rows,cells:(await p.query('SELECT sheet_id,row_id,col_id,input,style FROM cells WHERE sheet_id=$1',[t.sheet])).rows})]);
  await t.set(0,0,'v2');const before=await t.rev();
  await t.send({type:'restore',version});
  expect((await t.set(0,0,'stale',before,id())).out.type).toBe('reject');
  expect(await t.read(0,0)).toBe('v1');
});
test('reversed ranges survive structure changes',()=>{
  expect(shift('=SUM(C3:C1)',{dim:'r',at:0,n:-1})).toBe('=SUM(C2:C1)');
  expect(shift('=SUM(C$3:C1)',{dim:'r',at:1,n:1})).toBe('=SUM(C$4:C1)');
});
test('undoing an older edit after delete + undo restores the real formula',async()=>{
  const t=await setup();await t.set(0,0,'5');const first=await t.set(0,2,'=A1');await t.set(0,2,'x');
  const second=await t.send({type:'cells',cells:[{r:0,c:2,input:'y'}]});
  const del=await t.send({type:'axis.delete',dim:'r',ids:[3]});await t.undo(del.opId);
  const d2=await t.send(removeAt(0));await t.undo(d2.opId);
  await t.undo(second.opId);
  const e=await t.send({type:'cells',cells:[{r:0,c:2,input:'z'}]});
  const d3=await t.send(removeAt(0));await t.undo(d3.opId);
  await t.undo(e.opId);expect(await t.read(0,2)).toBe('x');expect(first.out.type).toBe('op');
  const g=await t.set(1,2,'=A1');const h=await t.set(1,2,'w');
  const d4=await t.send(removeAt(0));await t.undo(d4.opId);
  await t.undo(h.opId);expect(await t.read(1,2)).toBe('=A1');expect(g.out.type).toBe('op');
});
test('rules, names, protection and comments follow shifted cells; undo and redo are exact',async()=>{
  const t=await setup();await t.set(1,0,'x');
  await t.send({type:'meta',patch:{valid:[{range:[1,0,2,0],kind:'text'}],protect:[{range:[1,0,1,0],label:'p'}],cond:[{range:[0,0,0,0],kind:'gt',v:'1'}]}});
  const cid=id();await p.query("INSERT INTO comments(id,document_id,sheet_id,row_id,col_id,author_id,body) VALUES($1,$2,$3,'1','0',$4,'hi')",[cid,t.doc,t.sheet,t.user]);
  const at=async()=>String((await p.query<any>('SELECT row_id FROM comments WHERE id=$1',[cid])).rows[0].row_id);
  const before=await t.state(),op=await t.send(insertAt(0)),after=await t.state();
  const m=await t.meta();
  expect([m.valid[0].range,m.protect[0].range,m.cond[0].range,await at()]).toEqual([[2,0,3,0],[2,0,2,0],[1,0,1,0],'2']);
  const u=await t.undo(op.opId);expect(await t.state()).toBe(before);expect(await at()).toBe('1');
  await t.undo(u.opId,true);expect(await t.state()).toBe(after);expect(await at()).toBe('2');
});
test('a note or link is never pushed off the sheet',async()=>{
  const t=await setup();await t.send({type:'cells',cells:[{r:99999,c:0,style:{note:'keep me'}}]});
  const{out}=await t.send(insertAt(0));expect(out.type).toBe('reject');
});
for(const seed of[1,7,42,99,1234])test(`random structure changes undo and redo exactly (seed ${seed})`,async()=>{
  const t=await setup();let x=seed;const rnd=(n:number)=>(x=(x*48271)%2147483647)%n;
  for(let i=0;i<12;i++)await t.set(rnd(8),rnd(5),['3','=A1+$B$2','=SUM(C3:C1)','=SUM(A1:C6)','text'][rnd(5)]);
  const states=[await t.state()],ops:string[]=[];
  for(let i=0;i<15;i++){
    const dim=(['r','c']as const)[rnd(2)],r=rnd(5),c=rnd(3),kind=rnd(4);
    const layout=JSON.parse(await t.state())[2],ids=(a:any)=>a.runs.flatMap(([s,n]:number[])=>Array.from({length:n},(_,k)=>s+k));
    const R=ids(layout.rows),C=ids(layout.cols);
    const body=kind<2?{type:'cells.shift',dim,del:!!kind,range:[R[r],C[c],R[r+rnd(2)],C[c+rnd(2)]]}:kind===2?{type:'axis.insert',dim,before:(dim==='r'?R:C)[r],count:1}:{type:'axis.delete',dim,ids:[(dim==='r'?R:C)[r]]};
    const{opId,out}=await t.send(body);if(out.type==='reject')continue;
    ops.push(opId);states.push(await t.state());
  }
  const redo:string[]=[];
  for(let i=ops.length-1;i>=0;i--){const u=await t.undo(ops[i]);expect(u.out.reason).toBeUndefined();expect(await t.state()).toBe(states[i]);redo.push(u.opId)}
  for(let i=0;i<ops.length;i++){const u=await t.undo(redo.pop()!,true);expect(u.out.reason).toBeUndefined();expect(await t.state()).toBe(states[i+1])}
},60000);
