import {test,expect,beforeAll} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {build,DB} from './app';
import {apply,Op} from './ops';

let db:DB,p:PGlite,app:Awaited<ReturnType<typeof build>>,sid='',bsid='',ann='',bob='',doc='',sheet='';
const call=(method:any,url:string,s=sid,payload?:object)=>app.inject({method,url,payload,cookies:{sid:s}});
beforeAll(async()=>{
  p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  db={query:(s,v)=>p.query(s,v as any[]) as any,tx:f=>p.transaction(t=>f({query:(s,v)=>t.query(s,v as any[]) as any})) as any};
  app=await build(db);
  const reg=async(n:string)=>{const r=await call('POST','/api/register','',{email:n+'@x.io',password:'long-password-1',name:n});return[r.cookies[0].value,r.json().id]};
  [sid,ann]=await reg('ann');[bsid,bob]=await reg('bob');
  doc=(await call('POST','/api/documents')).json().id;
  await call('PUT',`/api/documents/${doc}/members`,sid,{email:'bob@x.io',role:'editor'});
  sheet=(await p.query<any>('SELECT id FROM sheets WHERE document_id=$1',[doc])).rows[0].id;
});
const send=(body:any,who=ann)=>apply(db,doc,who,Op.parse({opId:id(),clientId:id(),baseRevision:1e6,...body}));
const cells=(list:[number,number,string][],who=ann,s=sheet)=>send({type:'cells',sheet:s,cells:list.map(([r,c,input])=>({r,c,input}))},who);
const read=async(r:number,c:number,s=sheet)=>(await p.query<any>('SELECT input,style FROM cells WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3',[s,String(r),String(c)])).rows[0]?.input;
const meta=async()=>(await p.query<any>('SELECT meta FROM sheets WHERE id=$1',[sheet])).rows[0].meta;
const undo=(target:string,who=ann)=>send({type:'undo',target},who);

test('sort reorders rows, moves relative formulas and can be undone',async()=>{
  await cells([[0,0,'3'],[0,1,'=A1*10'],[1,0,'1'],[1,1,'=A2*10'],[2,0,'2'],[2,1,'=A3*10']]);
  const out=await send({type:'sort',sheet,range:[0,0,2,1],keys:[{c:0,asc:true}]});
  expect(out.type).toBe('op');
  expect([await read(0,0),await read(1,0),await read(2,0),await read(0,1),await read(2,1)]).toEqual(['1','2','3','=A1*10','=A3*10']);
  await undo(out.opId);
  expect([await read(0,0),await read(1,0),await read(0,1)]).toEqual(['3','1','=A1*10']);
});
test('settings merge per entry, undo only your own unchanged value, reject overlapping merges',async()=>{
  const a=await send({type:'meta',sheet,patch:{colW:{'0':200}}});
  await send({type:'meta',sheet,patch:{colW:{'1':150}}},bob);
  expect((await meta()).colW).toEqual({'0':200,'1':150});
  await undo(a.opId);expect((await meta()).colW).toEqual({'1':150});
  const b=await send({type:'meta',sheet,patch:{freeze:[1,0]}});
  await send({type:'meta',sheet,patch:{freeze:[2,0]}},bob);
  expect(await undo(b.opId)).toMatchObject({type:'reject'});
  await send({type:'meta',sheet,patch:{merges:{x:[5,0,6,1]}}});
  expect(await send({type:'meta',sheet,patch:{merges:{y:[6,1,7,2]}}})).toMatchObject({type:'reject',reason:'Merged cells cannot overlap'});
});
test('protected ranges are enforced by the server',async()=>{
  await send({type:'meta',sheet,patch:{protect:[{range:[10,0,12,3],label:'totals'}]}});
  expect(await cells([[11,1,'x']],bob)).toMatchObject({type:'reject'});
  expect(await send({type:'axis.delete',sheet,dim:'r',ids:[11]},bob)).toMatchObject({type:'reject'});
  expect(await send({type:'meta',sheet,patch:{protect:null}},bob)).toMatchObject({type:'reject'});
  expect(await cells([[11,1,'x']])).toMatchObject({type:'op'});
  expect(await cells([[20,1,'free']],bob)).toMatchObject({type:'op'});
});
test('cross-sheet formulas follow row inserts and sheet renames; undo restores re-pointed formulas',async()=>{
  await send({type:'sheet.add',name:'Data'});
  const other=(await p.query<any>("SELECT id FROM sheets WHERE document_id=$1 AND name='Data'",[doc])).rows[0].id;
  await cells([[0,0,'7']],ann,other);
  await cells([[30,0,'=Data!A1']]);
  await send({type:'axis.insert',sheet:other,dim:'r',before:0,count:1});
  expect(await read(30,0)).toBe('=Data!A2');
  await send({type:'sheet.rename',sheet:other,name:'My data'});
  expect(await read(30,0)).toBe("='My data'!A2");
  await cells([[31,0,'=A1']]);
  const over=await cells([[31,0,'plain']]);
  await send({type:'axis.insert',sheet,dim:'r',before:0,count:1});
  await undo(over.opId);
  expect(await read(31,0)).toBe('=A2');
  const dup=await send({type:'sheet.duplicate',sheet:other});
  expect(dup.type).toBe('structure');
  await send({type:'sheet.move',sheet:other,to:0});
  expect((await p.query<any>('SELECT name FROM sheets WHERE document_id=$1 AND NOT deleted ORDER BY position',[doc])).rows.map(x=>x.name)).toEqual(['My data','Sheet1','Copy of My data']);
});
test('named versions restore contents and keep a way back',async()=>{
  await cells([[40,0,'before']]);
  const v=(await call('POST',`/api/documents/${doc}/versions`,sid,{name:'Checkpoint'})).json().id;
  await cells([[40,0,'after']]);
  expect(await send({type:'restore',version:v},bob)).toMatchObject({type:'reject'}); // protected ranges exist
  expect(await send({type:'restore',version:v})).toMatchObject({type:'structure'});
  expect(await read(40,0)).toBe('before');
  const list=(await call('GET',`/api/documents/${doc}/versions`)).json();
  expect(list.map((x:any)=>x.name)).toContain('Before restore');
});
test('comments: roles, replies, resolution, mentions and authorship',async()=>{
  const url=`/api/documents/${doc}/comments`;
  const first=(await call('POST',url,sid,{sheet,row:0,col:0,body:'Please check @bob@x.io'})).json().id;
  expect((await call('GET','/api/notifications',bsid)).json()).toHaveLength(1);
  expect((await call('POST',url,bsid,{sheet,row:0,col:0,parent:first,body:'Done'})).statusCode).toBe(200);
  expect((await call('PATCH',url+'/'+first,bsid,{body:'hijack'})).statusCode).toBe(403);
  expect((await call('PATCH',url+'/'+first,bsid,{resolved:true})).statusCode).toBe(200);
  expect((await call('DELETE',url+'/'+first,bsid)).statusCode).toBe(403);
  await call('PUT',`/api/documents/${doc}/members`,sid,{email:'bob@x.io',role:'viewer'});
  expect((await call('POST',url,bsid,{sheet,row:0,col:0,body:'no'})).statusCode).toBe(403);
  expect((await call('GET',url,bsid)).json()).toHaveLength(2);
  expect((await call('GET',`/api/documents/${doc}/versions`,bsid)).statusCode).toBe(403);
  expect((await call('DELETE',url+'/'+first)).statusCode).toBe(200);
  expect((await call('GET',url)).json()).toHaveLength(0);
});
test('copy makes an independent private document',async()=>{
  const copy=(await call('POST',`/api/documents/${doc}/copy`,bsid)).json().id;
  expect((await call('GET','/api/documents/'+copy,bsid)).json().role).toBe('owner');
  expect((await call('GET','/api/documents/'+copy)).statusCode).toBe(404);
});
test('large writes are batched',async()=>{
  const list=Array.from({length:5000},(_,i)=>[100+Math.floor(i/10),i%10,String(i)] as [number,number,string]);
  const t=Date.now();expect(await cells(list)).toMatchObject({type:'op'});
  console.log('5,000-cell write',Date.now()-t,'ms (PGlite)');
});
