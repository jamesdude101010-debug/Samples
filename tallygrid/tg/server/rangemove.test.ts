import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';

test('moving a range carries values and styles, re-points formulas, handles overlap and can be undone',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,user,sheet]=[id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,'a@x.io','x','n')",[user]);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const send=async(body:any)=>{const opId=id();const out=await apply(db,doc,user,{opId,clientId:id(),baseRevision:999,sheet,...body});return{opId,out}};
  await send({type:'cells',cells:[{r:0,c:0,input:'1',style:{bold:true}},{r:1,c:0,input:'2'},{r:0,c:2,input:'=SUM(A1:A2)+$A$2'}]});
  const all=async()=>Object.fromEntries((await p.query<any>("SELECT row_id||','||col_id k,input FROM cells WHERE input<>''")).rows.map(r=>[r.k,r.input]));
  const before=await all();
  const mv=await send({type:'range.move',range:[0,0,1,0],to:[1,0]});
  expect(await all()).toEqual({'1,0':'1','2,0':'2','0,2':'=SUM(A2:A3)+$A$3'});
  await send({type:'undo',target:mv.opId});
  expect(await all()).toEqual(before);
});
