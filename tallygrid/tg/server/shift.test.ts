import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';

test('insert and delete cells with shift, with references and undo',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,user,sheet]=[id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,'a@x.io','x','n')",[user]);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const send=async(body:any)=>{const opId=id();const out=await apply(db,doc,user,{opId,clientId:id(),baseRevision:999,sheet,...body});return{opId,out}};
  const read=async(r:number,c:number)=>(await p.query<any>('SELECT input FROM cells WHERE row_id=$1 AND col_id=$2',[String(r),String(c)])).rows[0]?.input??'';
  const col=async()=>[await read(0,0),await read(1,0),await read(2,0),await read(3,0)];
  await send({type:'cells',cells:[{r:0,c:0,input:'1'},{r:1,c:0,input:'2'},{r:2,c:0,input:'3'},{r:0,c:2,input:'=SUM(A1:A3)'},{r:1,c:2,input:'=A2'}]});
  const ins=await send({type:'cells.shift',dim:'r',del:false,range:[1,0,1,0]});
  expect(await col()).toEqual(['1','','2','3']);
  expect([await read(0,2),await read(1,2)]).toEqual(['=SUM(A1:A4)','=A3']);
  const un=await send({type:'undo',target:ins.opId});
  expect(await col()).toEqual(['1','2','3','']);
  expect(await read(1,2)).toBe('=A2');
  await send({type:'undo',target:un.opId,redo:true});
  expect(await col()).toEqual(['1','','2','3']);
  await send({type:'cells.shift',dim:'r',del:true,range:[1,0,2,0]}); // remove the blank and the 2
  expect(await col()).toEqual(['1','3','','']);
  expect([await read(0,2),await read(1,2)]).toEqual(['=SUM(A1:A2)','=#REF!']);
  await send({type:'cells.shift',dim:'c',del:false,range:[0,0,0,0]});
  expect([await read(0,0),await read(0,1)]).toEqual(['','1']);
});
