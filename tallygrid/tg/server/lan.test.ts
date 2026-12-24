import {test,expect,beforeAll,afterAll} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync,mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {build,DB} from './app';
import {ensureAdmin} from './admin';
import {okOrigin,lanAddresses} from './net';

let p:PGlite,db:DB,app:Awaited<ReturnType<typeof build>>,dir='';
const call=(method:any,url:string,sid='',payload?:object)=>app.inject({method,url,payload,cookies:{sid}});
let admin='',carl='',carlId='';
beforeAll(async()=>{
  p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  db={query:(s,v)=>p.query(s,v as any[]) as any,tx:f=>p.transaction(t=>f({query:(s,v)=>t.query(s,v as any[]) as any})) as any};
  dir=mkdtempSync(join(tmpdir(),'tg-backup-'));
  await ensureAdmin(db,'Root@x.io','admin-password-1');
  app=await build(db,'',undefined,{backupDir:dir});
  admin=(await call('POST','/api/login','',{email:'root@x.io',password:'admin-password-1'})).cookies[0].value;
  const r=await call('POST','/api/register','',{email:'carl@x.io',password:'long-password-1',name:'Carl'});
  carl=r.cookies[0].value;carlId=r.json().id;
});
afterAll(()=>rmSync(dir,{recursive:true,force:true}));

test('origin must match the address used and belong to this computer, or be configured',()=>{
  for(const h of ['localhost',...lanAddresses()])expect(okOrigin(`http://${h}:8000`,`${h}:8000`,[])).toBe(true);
  expect(okOrigin('http://evil.test:8000','evil.test:8000',[])).toBe(false);
  expect(okOrigin('http://evil.test','localhost:8000',[])).toBe(false);
  expect(okOrigin('http://pc.lan:8000','pc.lan:8000',[],['pc.lan'])).toBe(true);
  expect(okOrigin('https://proxy.example',undefined,['https://proxy.example'])).toBe(true);
});
test('a plain http login cookie is usable over the LAN and cross-site writes are refused',async()=>{
  const r=await call('POST','/api/login','',{email:'carl@x.io',password:'long-password-1'});
  expect(r.cookies[0]).toMatchObject({httpOnly:true,sameSite:'Strict'});
  expect(r.cookies[0].secure).toBeFalsy();
  const bad=await app.inject({method:'POST',url:'/api/documents',cookies:{sid:carl},headers:{origin:'http://evil.test',host:'localhost:8000'}});
  expect(bad.statusCode).toBe(403);
});
test('every administration route refuses ordinary users and visitors',async()=>{
  const routes:[string,string][]=[['GET','overview'],['GET','users'],['GET','sessions'],['GET','audit'],['GET','backups'],['POST','backups'],['POST','restore'],
    ['GET','backups/tallygrid-x.json.gz'],['PATCH',`users/${carlId}`],['DELETE',`users/${carlId}/sessions`],['POST',`users/${carlId}/reset-link`],['DELETE','sessions/abc']];
  for(const [m,u] of routes){
    expect((await call(m,'/api/admin/'+u,carl,{})).statusCode,m+' '+u).toBe(403);
    expect((await call(m,'/api/admin/'+u,'',{})).statusCode,m+' '+u).toBe(401);
  }
});
test('disabling an account ends its sessions and blocks sign-in until re-enabled',async()=>{
  await call('PATCH',`/api/admin/users/${carlId}`,admin,{disabled:true});
  expect((await call('GET','/api/me',carl)).statusCode).toBe(401);
  expect((await call('POST','/api/login','',{email:'carl@x.io',password:'long-password-1'})).statusCode).toBe(403);
  await call('PATCH',`/api/admin/users/${carlId}`,admin,{disabled:false});
  const r=await call('POST','/api/login','',{email:'carl@x.io',password:'long-password-1'});
  expect(r.statusCode).toBe(200);carl=r.cookies[0].value;
});
test('an administrator can issue a reset link without a mail server',async()=>{
  const {path}=(await call('POST',`/api/admin/users/${carlId}/reset-link`,admin)).json();
  expect((await call('POST','/api/reset','',{token:path.split('=')[1],password:'another-password-2'})).statusCode).toBe(200);
  const r=await call('POST','/api/login','',{email:'carl@x.io',password:'another-password-2'});
  expect(r.statusCode).toBe(200);carl=r.cookies[0].value;
});
test('backup then restore brings data back, signs everyone out and leaves a safety copy',async()=>{
  const doc=(await call('POST','/api/documents',carl)).json().id;
  await call('PATCH',`/api/documents/${doc}`,carl,{title:'Keep me'});
  const c=(await call('POST',`/api/documents/${doc}/comments`,carl,{sheet:(await p.query<any>('SELECT id FROM sheets WHERE document_id=$1',[doc])).rows[0].id,row:0,col:0,body:'first'})).json().id;
  await call('POST',`/api/documents/${doc}/comments`,carl,{sheet:(await p.query<any>('SELECT id FROM sheets WHERE document_id=$1',[doc])).rows[0].id,row:0,col:0,parent:c,body:'reply'});
  const made=await call('POST','/api/admin/backups',admin);
  expect(made.statusCode).toBe(200);
  const {name}=made.json();
  const file=await call('GET','/api/admin/backups/'+name,admin);
  expect(file.statusCode).toBe(200);expect(file.rawPayload.subarray(0,2)).toEqual(Buffer.from([0x1f,0x8b]));
  await call('PATCH',`/api/documents/${doc}`,carl,{trashed:true});
  await call('DELETE',`/api/documents/${doc}`,carl);
  expect((await call('POST','/api/admin/restore',admin,{name})).statusCode).toBe(400);
  const res=await call('POST','/api/admin/restore',admin,{name,confirm:'RESTORE'});
  expect(res.statusCode).toBe(200);expect(res.json().safety).toContain('before-restore');
  expect((await call('GET','/api/me',carl)).statusCode).toBe(401);
  carl=(await call('POST','/api/login','',{email:'carl@x.io',password:'another-password-2'})).cookies[0].value;
  expect((await call('GET',`/api/documents/${doc}`,carl)).json().title).toBe('Keep me');
  expect((await call('GET',`/api/documents/${doc}/comments`,carl)).json()).toHaveLength(2);
  // The audit sequence must continue after the restored rows.
  admin=(await call('POST','/api/login','',{email:'root@x.io',password:'admin-password-1'})).cookies[0].value;
  expect((await call('POST','/api/admin/backups',admin)).statusCode).toBe(200);
});
