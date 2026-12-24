import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';

test('sorting by colour puts matching rows first and keeps the others in order',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,user,sheet]=[id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,'a@x.io','x','n')",[user]);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const send=async(body:any)=>{const opId=id();const out=await apply(db,doc,user,{opId,clientId:id(),baseRevision:999,sheet,...body});return{opId,out}};
  await send({type:'cells',cells:[{r:0,c:0,input:'a'},{r:1,c:0,input:'b',style:{bg:'#ff0000'}},{r:2,c:0,input:'c'},{r:3,c:0,input:'d',style:{bg:'#ff0000'}}]});
  await send({type:'sort',range:[0,0,3,0],keys:[{c:0,asc:true,bg:'#ff0000'}]});
  const rows=(await p.query<any>("SELECT input,style FROM cells ORDER BY row_id::int")).rows;
  expect(rows.map(r=>r.input)).toEqual(['b','d','a','c']);
  expect(rows[0].style.bg).toBe('#ff0000');
});
