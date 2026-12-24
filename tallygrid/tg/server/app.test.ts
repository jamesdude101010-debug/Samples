import {test,expect,beforeAll} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {build,DB} from './app';
let mail='';
let app:Awaited<ReturnType<typeof build>>,a='',b='',doc='';
const call=(method:any,url:string,sid='',payload?:object,headers={})=>app.inject({method,url,payload,headers,cookies:{sid}});
const reg=async(n:string)=>(await call('POST','/api/register','',{email:n+'@x.io',password:'long-password-1',name:n})).cookies[0].value;
beforeAll(async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:DB={query:(s,v)=>p.query(s,v as any[]) as any,tx:f=>p.transaction(t=>f({query:(s,v)=>t.query(s,v as any[]) as any})) as any};
  app=await build(db,undefined,async(_,l)=>{mail=l});a=await reg('ann');b=await reg('bob');
  doc=(await call('POST','/api/documents',a)).json().id;
});
const share=(role:string|null,sid=a)=>call('PUT',`/api/documents/${doc}/members`,sid,{email:'bob@x.io',role});
const read=()=>call('GET','/api/documents/'+doc,b);
test('private documents are hidden',async()=>{
  expect((await read()).statusCode).toBe(404);
  expect((await call('GET','/api/documents/'+doc)).statusCode).toBe(401);
});
test('viewer cannot rename or share; editor can rename',async()=>{
  await share('viewer');
  expect((await call('PATCH','/api/documents/'+doc,b,{title:'x'})).statusCode).toBe(403);
  expect((await share('editor',b)).statusCode).toBe(403);
  await share('editor');
  expect((await call('PATCH','/api/documents/'+doc,b,{title:'Budget'})).statusCode).toBe(200);
});
test('revocation is immediate',async()=>{await share(null);expect((await read()).statusCode).toBe(404)});
test('foreign origin is rejected',async()=>expect((await call('POST','/api/documents',a,undefined,{origin:'https://evil.test'})).statusCode).toBe(403));
test('logout ends the session',async()=>{await call('POST','/api/logout',b);expect((await call('GET','/api/me',b)).statusCode).toBe(401)});
test('ownership transfer then permanent delete',async()=>{
  const c=await reg('cat');
  await call('PUT',`/api/documents/${doc}/members`,a,{email:'cat@x.io',role:'viewer'});
  expect((await call('POST',`/api/documents/${doc}/owner`,a,{email:'cat@x.io'})).statusCode).toBe(200);
  expect((await call('DELETE','/api/documents/'+doc,a)).statusCode).toBe(403);
  expect((await call('DELETE','/api/documents/'+doc,c)).statusCode).toBe(400);
  await call('PATCH','/api/documents/'+doc,c,{trashed:true});
  expect((await call('DELETE','/api/documents/'+doc,c)).statusCode).toBe(200);
});
test('reset works once and ends old sessions',async()=>{
  await call('POST','/api/forgot','',{email:'ann@x.io'});
  const body={token:mail.split('=')[1],password:'another-password-2'};
  expect((await call('POST','/api/reset','',body)).statusCode).toBe(200);
  expect((await call('GET','/api/me',a)).statusCode).toBe(401);
  expect((await call('POST','/api/reset','',body)).statusCode).toBe(400);
});
