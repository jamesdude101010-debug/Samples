import {Op} from './ops';
import {test,expect} from 'vitest';
import {PGlite} from '@electric-sql/pglite';
import {readFileSync,readdirSync} from 'node:fs';
import {randomUUID as id} from 'node:crypto';
import {apply} from './ops';

test('pictures are stored, undoable, and limited to safe image data',async()=>{
  const p=new PGlite();for(const f of readdirSync('migrations').sort())await p.exec(readFileSync('migrations/'+f,'utf8'));
  const db:any={tx:(f:any)=>p.transaction(t=>f({query:(s:string,v:any[])=>t.query(s,v)}))};
  const[doc,user,sheet]=[id(),id(),id()];
  await p.query("INSERT INTO documents(id,title) VALUES($1,'t')",[doc]);
  await p.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,doc]);
  await p.query("INSERT INTO users(id,email,password_hash,display_name) VALUES($1,'a@x.io','x','n')",[user]);
  await p.query("INSERT INTO document_members VALUES($1,$2,'owner')",[doc,user]);
  const send=async(body:any)=>{const opId=id();const out=await apply(db,doc,user,{opId,clientId:id(),baseRevision:999,sheet,...body});return{opId,out}};
  const images=async()=>(await p.query<any>('SELECT meta FROM sheets')).rows[0].meta.images??[];
  const pic=(src:string)=>({id:'1',src,x:0,y:0,w:100,h:100});
  // The WebSocket handler validates every message with Op before applying it.
  const msg=(src:string)=>({opId:id(),clientId:id(),baseRevision:0,sheet,type:'meta',patch:{images:[pic(src)]}});
  expect(Op.safeParse(msg('data:image/png;base64,AAAA')).success).toBe(true);
  for(const src of['data:image/svg+xml;base64,AAAA','https://example.com/a.png'])expect(Op.safeParse(msg(src)).success).toBe(false);
  expect(await images()).toEqual([]);
  const add=await send({type:'meta',patch:{images:[pic('data:image/png;base64,AAAA')]}});
  expect(await images()).toHaveLength(1);
  await send({type:'undo',target:add.opId});
  expect(await images()).toEqual([]);
});
