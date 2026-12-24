import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply,Op} from './ops';
import {evaluator} from '../shared/formula';
test('operations: permissions, idempotency, conflicts',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,a,b,v,s]=[id(),id(),id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[s,doc]);
  for(const[u,r]of[[a,'owner'],[b,'editor'],[v,'viewer']]){await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,$2,'x','n')",[u,u+'@x.io']);await p.query('INSERT INTO document_members VALUES($1,$2,$3)',[doc,u,r])}
  const meta=(baseRevision=0)=>({opId:id(),clientId:id(),baseRevision});
  const op=(input:string,r=0,c=0,base=0):Op=>({...meta(base),type:'cells',sheet:s,cells:[{r,c,input}]});
  const read=async(r:number,c:number)=>(await p.query<any>('SELECT input FROM cells WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3',[s,String(r),String(c)])).rows[0]?.input;
  const first=op('one');
  expect(await apply(db,doc,a,first)).toMatchObject({type:'op',revision:1});
  expect(await apply(db,doc,a,first)).toMatchObject({type:'ack'});
  expect(await apply(db,doc,b,op('two'))).toMatchObject({revision:2,replaced:'one'});
  expect(await apply(db,doc,v,op('no'))).toMatchObject({type:'reject'});
  const mine=op('draft',5,0,2),undo=(who:string,target:string)=>apply(db,doc,who,{...meta(),type:'undo',target});
  await apply(db,doc,a,mine);
  expect(await undo(b,mine.opId)).toMatchObject({type:'reject'});
  const u=await undo(a,mine.opId);expect(u.cells[0].input).toBe('');
  expect((await undo(a,u.opId)).cells[0].input).toBe('draft');
  const old=op('a',6,0);await apply(db,doc,a,old);await apply(db,doc,b,op('b',6,0,99));
  expect(await undo(a,old.opId)).toMatchObject({type:'reject'});
  await apply(db,doc,a,op('=SUM(A1:A2)+$A$2',0,1,99));
  await apply(db,doc,a,{...meta(99),type:'axis.insert',sheet:s,dim:'r',before:1,count:1});
  expect(await read(0,1)).toBe('=SUM(A1:A3)+$A$3');
  await apply(db,doc,b,op('=A2',0,2,7)); // typed before the insert
  expect(await read(0,2)).toBe('=A3');
  await apply(db,doc,a,{...meta(5),type:'axis.delete',sheet:s,dim:'r',ids:[1]});
  expect(await read(0,2)).toBe('=#REF!');
  expect(await apply(db,doc,a,{...meta(6),type:'sheet.add',name:'Sheet1'})).toMatchObject({type:'structure'});
  expect((await p.query<any>('SELECT name FROM sheets ORDER BY position')).rows.map(x=>x.name)).toEqual(['Sheet1','Sheet1 2']);
});
test('formulas',()=>{
  const c=['2','=A1*3','=SUM(A1:B1)','=D1','=1/0','=IF(A1>1,"big",1/0)','=NOPE()'];
  const v=evaluator((r,i)=>r===0?c[i]??'':'');
  expect(c.map((_,i)=>v(0,i))).toEqual(['2','6','8','#CIRC!','#DIV/0!','big','#NAME?']);
});
