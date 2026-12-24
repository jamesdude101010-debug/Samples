import {it,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
it('the folder migration keeps existing memberships',async()=>{
  const p=new PGlite(),files=readdirSync('migrations').sort(),run=(f:string)=>p.exec(readFileSync('migrations/'+f,'utf8'));
  for(const f of files.filter(f=>f<'009'))await run(f);
  await p.exec("INSERT INTO users(id,email,password_hash,display_name) VALUES('00000000-0000-0000-0000-000000000001','a@x.io','x','n'); INSERT INTO documents(id,title) VALUES('00000000-0000-0000-0000-000000000002','old'); INSERT INTO document_members VALUES('00000000-0000-0000-0000-000000000002','00000000-0000-0000-0000-000000000001','owner')");
  await run('009_folders.sql');
  expect((await p.query('SELECT role,folder_id FROM document_members')).rows).toEqual([{role:'owner',folder_id:null}]);
});
