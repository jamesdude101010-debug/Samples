import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';

test('strict validation is enforced on the server for every cell write',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,user,sheet]=[id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,'a@x.io','x','n')",[user]);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const send=async(body:any)=>{const opId=id();const out=await apply(db,doc,user,{opId,clientId:id(),baseRevision:999,sheet,...body});return{opId,out}};
  const all=async()=>(await p.query<any>("SELECT input FROM cells WHERE input<>'' ORDER BY row_id::int")).rows.map(r=>r.input);
  await send({type:'cells',cells:[{r:2,c:0,input:'old'}]});
  await send({type:'meta',patch:{valid:[{range:[0,0,4,0],kind:'number',min:1,max:10,strict:true}]}});
  // A batch with one bad value saves nothing.
  await send({type:'cells',cells:[{r:0,c:0,input:'5'},{r:1,c:0,input:'99'}]}).catch(()=>{});
  expect(await all()).toEqual(['old']);
  // Allowed values, formulas, clearing, and restyling an old invalid value all still work.
  await send({type:'cells',cells:[{r:0,c:0,input:'5'},{r:1,c:0,input:'=2+2'},{r:2,c:0,style:{bold:true}},{r:3,c:0,input:''}]});
  expect(await all()).toEqual(['5','=2+2','old']);
  await send({type:'meta',patch:{valid:[{range:[0,0,4,0],kind:'number',max:10}]}});
  await send({type:'cells',cells:[{r:0,c:0,input:'99'}]});
  expect(await all()).toEqual(['99','=2+2','old']);
});
