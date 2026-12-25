import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';

test('adding rows persists, adds exactly 1,000 and grows past the stored row ids',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,user,sheet]=[id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,'a@x.io','x','n')",[user]);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const send=async(body:any)=>{const opId=id();const out=await apply(db,doc,user,{opId,clientId:id(),baseRevision:999,sheet,...body});return{opId,out}};
  const get=async()=>(await p.query<any>('SELECT meta,layout FROM sheets')).rows[0];
  await send({type:'rows.add'});expect((await get()).meta.rowCount).toBe(2000);
  await send({type:'cells',cells:[{r:4099,c:0,input:'x'}]});
  await send({type:'rows.add'});expect((await get()).meta.rowCount).toBe(6000);
  await p.query(`UPDATE sheets SET meta='{"rowCount":100000}'`);
  await send({type:'rows.add'});const s=await get();
  expect(s.meta.rowCount).toBe(101000);expect(s.layout.rows.runs.reduce((n:number,r:number[])=>n+r[1],0)).toBe(101000);
});
