import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';

test('moving rows and columns keeps data, references, ranges and undo',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,user,sheet]=[id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,'a@x.io','x','n')",[user]);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const send=async(body:any)=>{const opId=id();const out=await apply(db,doc,user,{opId,clientId:id(),baseRevision:999,sheet,...body});return{opId,out}};
  const read=async(r:number,c:number)=>(await p.query<any>('SELECT input FROM cells WHERE row_id=$1 AND col_id=$2',[String(r),String(c)])).rows[0]?.input;
  const layout=async()=>(await p.query<any>('SELECT layout FROM sheets')).rows[0].layout;
  await send({type:'cells',cells:[{r:0,c:1,input:'=SUM(A1:A5)'},{r:6,c:1,input:'=A1'},{r:6,c:2,input:'=SUM(A1:A2)'}]});
  const start=await layout();
  const down=await send({type:'axis.move',dim:'r',ids:[0],before:4,after:true}); // row 1 to row 5
  expect(down.out.type).toBe('structure');
  expect(await read(0,1)).toBe('=SUM(A1:A5)'); // reordered inside the range
  expect(await read(6,1)).toBe('=A5');
  expect(await read(6,2)).toBe('=SUM(A1:A1)'); // left the range
  await send({type:'undo',target:down.opId});
  expect([await read(6,1),await read(6,2)]).toEqual(['=A1','=SUM(A1:A2)']);
  expect((await layout()).rows.runs).toEqual(start.rows.runs);
  await send({type:'axis.move',dim:'c',ids:[0],before:2,after:true}); // column A after C
  expect(await read(6,1)).toBe('=C1');
});
