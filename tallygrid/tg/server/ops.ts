import {capacity,ROW_BLOCK,ROW_LIMIT} from '../shared/capacity';
import {TIME_ZONES,setClock} from '../shared/format';
import {isValid} from '../shared/valid';
import {z} from 'zod';
import {randomUUID} from 'node:crypto';
import type {DB,Q} from './app';
import {indexOf,idAt,insert,remove,size,move,type Axis} from '../shared/axis';
import {shift,Shift,renameSheet,offset,colName,moved,movedSpan,moveBlock,shiftCells,colIndex,type Block} from '../shared/refs';
import {evaluator,compare,Err,Area} from '../shared/formula';
import {FORMATS,CUSTOM,isPattern} from '../shared/format';
import {patchMeta,covers,overlaps,Range} from '../shared/meta';
import {styler,settle,compose,combine,addsSides} from '../shared/fmt';

const int=z.number().int().min(0).max(1e9),sheet=z.string().uuid(),name=z.string().trim().min(1).max(50);
const base={opId:z.string().uuid(),clientId:z.string().uuid(),baseRevision:int,epoch:z.string().max(64).optional()};
const color=z.string().regex(/^#[0-9a-f]{6}$/i);
const side=z.boolean();
const style=z.object({
  bold:z.boolean(),italic:z.boolean(),underline:z.boolean(),strike:z.boolean(),color,bg:color,
  align:z.enum(['left','center','right']),valign:z.enum(['top','middle','bottom']),wrap:z.enum(['overflow','wrap','clip']),
  rotate:z.union([z.number().int().min(-90).max(90),z.literal('stack')]),
  font:z.enum(['IBM Plex Sans','Arial','Georgia','Courier New','Times New Roman','Verdana']),size:z.number().int().min(6).max(96),
  format:z.union([z.enum(FORMATS),z.string().max(70).refine(s=>s.startsWith(CUSTOM)&&isPattern(s.slice(CUSTOM.length)))]),decimals:z.number().int().min(0).max(10),
  border:z.object({t:side,r:side,b:side,l:side}).partial().strict(),
  own:z.boolean(),note:z.string().max(2000),link:z.string().max(2000).regex(/^(https?:\/\/|mailto:)/i).or(z.literal('')),
}).partial().strict();
const range=z.tuple([int,int,int,int]);
const nullable=<T extends z.ZodType>(t:T)=>t.nullable();
const map=<T extends z.ZodType>(t:T)=>z.record(z.string().max(60),nullable(t));
const rule=z.object({range,kind:z.string().max(30),v:z.string().max(500),v2:z.string().max(500),style:style});
export const filterShape=z.object({range,cols:z.record(z.string(),z.object({hide:z.array(z.string().max(5000)).max(5000).optional(),op:z.string().max(30).optional(),v:z.string().max(500).optional(),v2:z.string().max(500).optional(),join:z.enum(['and','or']).optional(),op2:z.string().max(30).optional(),w:z.string().max(500).optional(),w2:z.string().max(500).optional(),bg:z.string().max(7).optional(),color:z.string().max(7).optional()}))});
const sheetPatch=z.object({
  colW:map(z.number().int().min(20).max(1000)),rowH:map(z.number().int().min(16).max(600)),
  hiddenR:map(z.boolean()),hiddenC:map(z.boolean()),merges:map(range),
  freeze:nullable(z.tuple([z.number().int().min(0).max(20),z.number().int().min(0).max(10)])),
  groups:nullable(z.array(z.object({id:z.string().max(40),dim:z.enum(['r','c']),range,closed:z.boolean().optional()})).max(100)),
  pivot:nullable(z.object({source:z.string().uuid(),range,row:int,row2:int.optional(),col:int.optional(),val:int,agg:z.enum(['Sum','Count','Average','Min','Max']),size:z.tuple([int,int]),filter:z.object({col:int,value:z.string().max(500)}).optional()})),
  views:nullable(z.array(z.object({id:z.string().max(40),name:z.string().min(1).max(60),filter:filterShape})).max(20)),
  filter:nullable(filterShape),
  cond:nullable(z.array(rule.partial({v:true,v2:true,style:true}).extend({scale:z.tuple([color,color]).optional()})).max(100)),
  valid:nullable(z.array(z.object({range,kind:z.enum(['list','checkbox','number','date','text']),values:z.array(z.string().max(500)).max(500).optional(),min:z.number().optional(),max:z.number().optional(),strict:z.boolean().optional()})).max(200)),
  bands:nullable(z.object({range,header:color,a:color,b:color})),
  images:nullable(z.array(z.object({id:z.string().max(40),src:z.string().max(200000).regex(/^data:image\/(png|jpeg|webp);base64,[A-Za-z0-9+/]+=*$/),x:z.number().min(0).max(1e7),y:z.number().min(0).max(1e7),w:z.number().min(20).max(2000),h:z.number().min(20).max(2000)})).max(8)),
  charts:nullable(z.array(z.object({id:z.string().max(40),type:z.enum(['column','stacked','bar','line','area','pie','donut']),range,title:z.string().max(100),xTitle:z.string().max(60).optional(),yTitle:z.string().max(60).optional(),x:z.number().min(0).max(1e7),y:z.number().min(0).max(1e7),w:z.number().min(150).max(2000),h:z.number().min(100).max(2000),legend:z.boolean()})).max(30)),
  protect:nullable(z.array(z.object({range,label:z.string().max(100)})).max(100)),
  color:nullable(color),hidden:nullable(z.boolean()),
  // Range formatting is written by the 'format' operation; a settings patch can only remove it.
  fmt:z.null(),
}).partial().strict();
const docPatch=z.object({
  names:map(z.object({sheet,range})),
  locale:nullable(z.enum(['en-US','en-GB','de-DE','fr-FR','en-IN','en-PK'])),
  timeZone:nullable(z.enum(TIME_ZONES)),
  currency:nullable(z.enum(['USD','GBP','EUR','INR','PKR','JPY'])),
}).partial().strict();
export const Op=z.discriminatedUnion('type',[
  z.object({...base,type:z.literal('cells'),sheet,cells:z.array(z.object({r:int,c:int,input:z.string().max(5000).regex(/^[^\u0000]*$/).optional(),style:style.optional(),clear:z.boolean().optional()})).min(1).max(5000)}),
  z.object({...base,type:z.literal('undo'),target:z.string().uuid(),redo:z.boolean().optional()}),
  z.object({...base,type:z.literal('axis.insert'),sheet,dim:z.enum(['r','c']),before:int,count:z.number().int().min(1).max(1000),after:z.boolean().optional()}),
  z.object({...base,type:z.literal('axis.move'),sheet,dim:z.enum(['r','c']),ids:z.array(int).min(1).max(1000),before:int,after:z.boolean().optional()}),
  z.object({...base,type:z.literal('cells.shift'),sheet,dim:z.enum(['r','c']),del:z.boolean(),range}),
  z.object({...base,type:z.literal('axis.delete'),sheet,dim:z.enum(['r','c']),ids:z.array(int).min(1).max(5000)}),
  z.object({...base,type:z.literal('format'),sheet,range,set:style.omit({own:true,note:true,link:true}).optional(),clear:z.boolean().optional()}),
  z.object({...base,type:z.literal('meta'),sheet,patch:sheetPatch}),
  z.object({...base,type:z.literal('doc.meta'),patch:docPatch}),
  z.object({...base,type:z.literal('rows.add'),sheet}),
  z.object({...base,type:z.literal('range.move'),sheet,range,to:z.tuple([int,int])}),
  z.object({...base,type:z.literal('sort'),sheet,range,keys:z.array(z.object({c:int,asc:z.boolean(),bg:z.string().max(7).optional(),color:z.string().max(7).optional()})).min(1).max(10)}),
  z.object({...base,type:z.literal('sheet.add'),name}),
  z.object({...base,type:z.literal('sheet.duplicate'),sheet}),
  z.object({...base,type:z.literal('sheet.move'),sheet,to:int}),
  z.object({...base,type:z.literal('sheet.rename'),sheet,name}),
  z.object({...base,type:z.literal('sheet.delete'),sheet}),
  z.object({...base,type:z.literal('restore'),version:z.string().uuid()}),
]);
export type Op=z.infer<typeof Op>;
class Reject extends Error{}
/** Quote what could not be saved, so the person can type it again. */
const typed=(cells:{input?:string}[])=>{const text=cells.map(c=>c.input).filter(Boolean).join(' | ');return text?` You typed: “${text.slice(0,300)}”`:''};
export async function apply(db:DB,doc:string,actor:string,op:Op):Promise<any>{
  try{return await db.tx(t=>run(t,doc,actor,op))}
  catch(e){if(e instanceof Reject)return{type:'reject',opId:op.opId,reason:e.message};throw e}
}

/** Everything needed to rebuild a document's contents. Also the shape of a stored version. */
export async function contents(t:Q,doc:string){
  return{
    meta:(await t.query('SELECT meta FROM documents WHERE id=$1',[doc])).rows[0].meta,
    sheets:(await t.query('SELECT id,name,position,layout,meta FROM sheets WHERE document_id=$1 AND NOT deleted ORDER BY position',[doc])).rows,
    cells:(await t.query('SELECT c.sheet_id,c.row_id,c.col_id,c.input,c.style FROM cells c JOIN sheets s ON s.id=c.sheet_id WHERE s.document_id=$1 AND NOT s.deleted',[doc])).rows,
  };
}
export async function saveVersion(t:Q,doc:string,revision:number,author:string,label:string|null){
  const id=randomUUID();
  await t.query('INSERT INTO versions(id,document_id,revision,name,author_id,data) VALUES($1,$2,$3,$4,$5,$6)',[id,doc,revision,label,author,JSON.stringify(await contents(t,doc))]);
  return id;
}
const canon=(v:any):string=>v&&typeof v==='object'?Array.isArray(v)?'['+v.map(canon)+']':'{'+Object.keys(v).sort().map(k=>JSON.stringify(k)+':'+canon(v[k])):JSON.stringify(v??null);

type Write={r:string,c:string,input:string,style:any};
/** Operations that carry values to other cells must not leave a strictly validated cell with a value its rule forbids. */
function keepsRules(sheet:{layout:any,meta:any},writes:{r:number,c:number,input:string,was:string}[]){
  for(const w of writes){
    if(w.input===w.was)continue;
    const v=(sheet.meta.valid??[]).find((x:any)=>covers(sheet.layout,x.range,w.r,w.c));
    if(v?.strict&&!isValid(v,w.input))throw new Reject(`Not saved: this would put “${w.input.slice(0,60)}” in a cell whose data validation rule does not allow it.`);
  }
}
async function readCells(t:Q,sheetId:string,keys:{r:string,c:string}[]){
  const rows=(await t.query(// LATERAL keeps this an index lookup per key; a plain join scans the whole sheet on large documents.
    'SELECT c.* FROM jsonb_to_recordset($2::jsonb) AS x(r text,c text) CROSS JOIN LATERAL (SELECT row_id,col_id,input,style,revision,actor_id FROM cells WHERE sheet_id=$1 AND row_id=x.r AND col_id=x.c OFFSET 0) c',[sheetId,JSON.stringify(keys)])).rows;
  return new Map(rows.map(x=>[x.row_id+','+x.col_id,x]));
}
export const writeCells=(t:Q,sheetId:string,list:Write[],revision:number,actor:string)=>t.query(
  `INSERT INTO cells(sheet_id,row_id,col_id,input,style,revision,actor_id) SELECT $1::uuid,x.r,x.c,x.input,x.style,$3::bigint,$4::uuid FROM jsonb_to_recordset($2::jsonb) AS x(r text,c text,input text,style jsonb)
   ON CONFLICT(sheet_id,row_id,col_id) DO UPDATE SET input=excluded.input,style=excluded.style,revision=excluded.revision,actor_id=excluded.actor_id`,
  [sheetId,JSON.stringify(list),revision,actor]);

/** Restyle existing cells. Values, authors and revisions are left as they are. */
const writeStyles=(t:Q,sheetId:string,list:{r:string,c:string,style:any}[])=>list.length?t.query(
  'UPDATE cells SET style=x.style FROM jsonb_to_recordset($2::jsonb) AS x(r text,c text,style jsonb) WHERE cells.sheet_id=$1 AND cells.row_id=x.r AND cells.col_id=x.c',[sheetId,JSON.stringify(list)]):null;
type Swap={key:string,was:{input:string,style:any},now:{input:string,style:any}};
async function writeSwap(t:Q,list:Swap[],revision:number,actor:string){
  const by=new Map<string,Write[]>();
  for(const e of list){const[s,r,c]=e.key.split(',');let l=by.get(s);if(!l)by.set(s,l=[]);l.push({r,c,...e.now})}
  for(const[s,l]of by)await writeCells(t,s,l,revision,actor);
}
/** A cell shift as it was applied: positions, plus the row and column order at that moment. */
type Shifted=Block&{sheet:string,rows:Axis,cols:Axis};
/** Where the cell with these ids ends up. null when the shift removed it or pushed it off the sheet. */
function follow(k:Shifted,r:number,c:number):[number,number]|null{
  const i=indexOf(k.rows,r),j=indexOf(k.cols,c),down=k.dim==='r';
  if(i<0||j<0||!(down?j>=k.c1&&j<=k.c2&&i>=k.r1:i>=k.r1&&i<=k.r2&&j>=k.c1))return[r,c];
  const at=down?i:j,start=down?k.r1:k.c1,n=(down?k.r2-k.r1:k.c2-k.c1)+1,axis=down?k.rows:k.cols;
  if(k.sign<0&&at<start+n)return null;
  const to=at+k.sign*n;
  return to>=size(axis)?null:down?[idAt(axis,to),c]:[r,idAt(axis,to)];
}
/** Structure changes made after a revision: how to re-point formulas and target cells written before them. */
async function catchUp(t:Q,doc:string,since:number,sheets:any[],sheetId:string){
  const all=(await t.query("SELECT op_id,type,inverse,payload FROM operations WHERE document_id=$1 AND revision>$2 AND (type LIKE 'axis.%' OR inverse ? 'struct' OR inverse ? 'block') ORDER BY revision",[doc,since])).rows;
  // A change and its undo cancel out; replaying both would leave references stuck at #REF!.
  const ops:any[]=[];
  for(const o of all){const i=o.type==='undo'?ops.findIndex(x=>x.op_id===o.payload.target):-1;if(i<0)ops.push(o);else ops.splice(i,1)}
  const label=(id:string)=>sheets.find(s=>s.id===id)?.name.toLowerCase();
  return{
    fix:(input:string)=>ops.reduce((text,o)=>{
      const block=o.inverse.block as Shifted|undefined,target=block?.sheet??o.inverse.struct?.sheet??o.payload.sheet;
      const affects=(q?:string)=>q===undefined?target===sheetId:q.toLowerCase()===label(target);
      return block?shiftCells(text,block,affects):(o.inverse.shifts as Shift[]).reduce((s,sh)=>shift(s,sh,affects),text);
    },input),
    cell:(r:number,c:number)=>ops.reduce<[number,number]|null>((at,o)=>at&&o.inverse.block?.sheet===sheetId?follow(o.inverse.block,...at):at,[r,c]),
  };
}
/** Move rules, charts, protected and named ranges with a cell shift. Only ranges wholly inside the shifted band move. */
function shiftRanges(k:Shifted,meta:any,names:Record<string,any>){
  const reref=(x:number[]):number[]|null=>{
    const p=[indexOf(k.rows,x[0]),indexOf(k.cols,x[1]),indexOf(k.rows,x[2]),indexOf(k.cols,x[3])];
    if(p.some(v=>v<0))return x;
    const out=shiftCells(`=${colName(p[1])}${p[0]+1}:${colName(p[3])}${p[2]+1}`,k,()=>true);
    if(out==='=#REF!')return null;
    const[a,b]=[...out.matchAll(/([A-Z]+)(\d+)/g)].map(m=>[+m[2]-1,colIndex(m[1])]);
    if(a[0]>=size(k.rows)||a[1]>=size(k.cols))throw new Reject('That would push a rule or named range off the sheet.');
    return[idAt(k.rows,a[0]),idAt(k.cols,a[1]),idAt(k.rows,Math.min(b[0],size(k.rows)-1)),idAt(k.cols,Math.min(b[1],size(k.cols)-1))];
  };
  const one=(x:any)=>{const r=reref(x.range);return r?{...x,range:r}:null};
  const next={...meta},nextNames={...names};
  for(const key of['cond','valid','charts','protect'])if(next[key])next[key]=next[key].map(one).filter(Boolean);
  // Formatting that reaches the last row or column keeps reaching it.
  if(next.fmt)next.fmt=next.fmt.flatMap((x:any)=>{const y:any=one(x);if(!y)return[];
    if(indexOf(k.rows,x.range[2])===size(k.rows)-1)y.range[2]=x.range[2];if(indexOf(k.cols,x.range[3])===size(k.cols)-1)y.range[3]=x.range[3];return[y]});
  for(const key of['filter','bands'])if(next[key]){const x=one(next[key]);if(x)next[key]=x;else delete next[key]}
  for(const[n,v]of Object.entries<any>(names))if(v.sheet===k.sheet){const x=one(v);if(x)nextNames[n]=x;else delete nextNames[n]}
  return{meta:next,names:nextNames};
}
/** Rewrite every stored formula in the document. */
async function rewrite(t:Q,doc:string,f:(input:string,sheetId:string)=>string){
  const rows=(await t.query("SELECT c.sheet_id,c.row_id,c.col_id,c.input FROM cells c JOIN sheets s ON s.id=c.sheet_id WHERE s.document_id=$1 AND NOT s.deleted AND c.input LIKE '=%'",[doc])).rows;
  const changed:Ref[]=[];
  for(const c of rows){const next=f(c.input,c.sheet_id);if(next!==c.input)changed.push({s:c.sheet_id,r:c.row_id,c:c.col_id,old:c.input,now:next});if(next!==c.input)await t.query('UPDATE cells SET input=$4 WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3',[c.sheet_id,c.row_id,c.col_id,next])}
  return changed;
}
type Ref={s:string,r:string,c:string,old:string,now:string};
/** Rows the sheet shows now. */
async function shownRows(t:Q,s:{id:string,layout:{rows:Axis},meta:any}){
  const used=(await t.query("SELECT DISTINCT row_id FROM cells WHERE sheet_id=$1 AND input<>''",[s.id])).rows;
  let highest=used.reduce((n:number,x:any)=>Math.max(n,indexOf(s.layout.rows,+x.row_id)),0);
  for(const m of Object.values<number[]>(s.meta.merges??{}))highest=Math.max(highest,indexOf(s.layout.rows,m[2]));
  return capacity(s.meta.rowCount,highest,size(s.layout.rows),s.meta.trimmed);
}
/** A layer covering a whole row or column of the sheet grows when the sheet does. */
function stretch(meta:any,j:0|1,was:[number,number],now:[number,number]){
  if(meta.fmt)meta.fmt=meta.fmt.map((l:any)=>{if(l.range[j]!==was[0]||l.range[j+2]!==was[1])return l;const range=[...l.range];range[j]=now[0];range[j+2]=now[1];return{...l,range}});
}
/** The settings without the row count, which is compared and restored on its own. */
const content=({rowCount:_,trimmed:__,...meta}:any)=>meta;
const rowState=(m:any)=>({rowCount:m.rowCount,trimmed:m.trimmed});
const ids=(runs:[number,number][])=>new Set(runs.flatMap(([a,n])=>Array.from({length:n},(_,i)=>a+i)));

async function run(t:Q,doc:string,actor:string,op:Op){
  const d=(await t.query('SELECT revision,trashed_at,meta FROM documents WHERE id=$1 FOR UPDATE',[doc])).rows[0];
  const m=(await t.query('SELECT role FROM document_members WHERE document_id=$1 AND user_id=$2',[doc,actor])).rows[0];
  if(!d||d.trashed_at||!['owner','editor'].includes(m?.role))throw new Reject('You cannot edit this spreadsheet');
  const owner=m.role==='owner';
  const seen=(await t.query('SELECT document_id,actor_id FROM operations WHERE op_id=$1',[op.opId])).rows[0];
  if(seen){if(seen.document_id!==doc||seen.actor_id!==actor)throw new Reject('Duplicate operation ID');return{type:'ack',opId:op.opId}}
  if((op.epoch??'')!==(await t.query('SELECT epoch FROM server_state',[])).rows[0].epoch)throw new Reject('The server was restored from a backup, so an unsent change was not applied.');
  if(op.type!=='restore'&&(await t.query("SELECT 1 FROM operations WHERE document_id=$1 AND revision>$2 AND type='restore' AND client_id<>$3 LIMIT 1",[doc,op.baseRevision,op.clientId])).rows[0])
    throw new Reject('An earlier version was restored, so your unsent change was not applied.'+(op.type==='cells'?typed(op.cells):''));
  const revision=Number(d.revision)+1;
  const sheets=(await t.query('SELECT id,name,layout,meta,position FROM sheets WHERE document_id=$1 AND NOT deleted ORDER BY position',[doc])).rows;
  const find=(id:string)=>{const s=sheets.find(x=>x.id===id);if(!s)throw new Reject('That sheet no longer exists');return s};
  const free=(n:string,self?:string)=>{let out=n,i=2;while(sheets.some(s=>s.id!==self&&s.name.toLowerCase()===out.toLowerCase()))out=`${n} ${i++}`;return out};
  /** Protected ranges are enforced here, not only in the interface. */
  const guard=(s:any,cells:[number,number][])=>{
    if(owner)return;
    for(const p of s.meta.protect??[])for(const[r,c]of cells)if(covers(s.layout,p.range,r,c))throw new Reject('That range is protected. Only the owner can edit it.');
  };
  // Keep an automatic version of the state before this change, at most one per ten minutes.
  if(revision>1&&op.type!=='restore'&&!(await t.query("SELECT 1 FROM versions WHERE document_id=$1 AND created_at>now()-interval '10 minutes' LIMIT 1",[doc])).rows[0]){
    const last=(await t.query('SELECT actor_id FROM operations WHERE document_id=$1 ORDER BY revision DESC LIMIT 1',[doc])).rows[0];
    await saveVersion(t,doc,revision-1,last?.actor_id??actor,null);
  }
  let inverse:any={},result:any={type:'structure',opId:op.opId,revision};
  const cellsResult=(out:any[],extra:object={})=>({type:'op',opId:op.opId,revision,cells:out,replaced:null,deleted:false,...extra});

  if(op.type==='cells'){
    const s=find(op.sheet),merged=new Map<string,typeof op.cells[number]>();
    for(const c of op.cells){
      if(c.r>=s.layout.rows.next||c.c>=s.layout.cols.next)throw new Reject('That cell does not exist');
      const k=c.r+','+c.c,p=merged.get(k);merged.set(k,p?{...p,...c,style:{...p.style,...c.style}}:c);
    }
    // Edits made before a structure change follow their cell, and their formulas are re-pointed.
    const since=await catchUp(t,doc,op.baseRevision,sheets,s.id),fix=since.fix;
    const list=[...merged.values()].map(c=>{
      const at=since.cell(c.r,c.c);
      if(!at||indexOf(s.layout.rows,at[0])<0||indexOf(s.layout.cols,at[1])<0)throw new Reject('Not saved: that cell has been deleted.'+typed([...merged.values()]));
      return{...c,r:at[0],c:at[1]};
    });
    guard(s,list.map(c=>[c.r,c.c]));
    const old=await readCells(t,s.id,list.map(c=>({r:String(c.r),c:String(c.c)})));
    let replaced:string|null=null;
    const writes:Write[]=[],before:any[]=[];
    for(const c of list){
      const prev=old.get(c.r+','+c.c);
      const input=c.input===undefined?prev?.input??'':fix(c.input);
      const st=c.clear?{...c.style,...(s.meta.fmt?.length&&{own:true})}:{...prev?.style,...c.style};
      if(c.input!==undefined&&prev&&Number(prev.revision)>op.baseRevision&&prev.actor_id!==actor&&prev.input!==input)replaced??=prev.input;
      // Strict rules hold for paste, fill and direct messages too. Cells left as they were are not re-checked.
      if(input!==(prev?.input??'')){const v=(s.meta.valid??[]).find((x:any)=>covers(s.layout,x.range,c.r,c.c));
        if(v?.strict&&!isValid(v,input))throw new Reject(`Not saved: “${input.slice(0,60)}” does not meet the data validation rule.`+typed([...merged.values()]));}
      writes.push({r:String(c.r),c:String(c.c),input,style:st});
      before.push({input:prev?.input??'',style:prev?.style??{}});
    }
    await writeCells(t,s.id,writes,revision,actor);
    const out=writes.map(w=>({sheet_id:s.id,row_id:w.r,col_id:w.c,input:w.input,style:w.style}));
    inverse={cells:before,after:out};
    result=cellsResult(out,{replaced});

  }else if(op.type==='rows.add'){
    const s=find(op.sheet),axis=s.layout.rows;
    const used=(await t.query("SELECT DISTINCT row_id FROM cells WHERE sheet_id=$1 AND (input<>'' OR style::text<>'{}')",[s.id])).rows;
    const highest=used.reduce((n:number,x:any)=>Math.max(n,indexOf(axis,+x.row_id)),-1);
    const next=(s.meta.trimmed?await shownRows(t,s):capacity(s.meta.rowCount,highest,size(axis)))+ROW_BLOCK;
    if(next>ROW_LIMIT)throw new Reject(`A sheet can have at most ${ROW_LIMIT.toLocaleString('en-US')} rows`);
    if(next>size(axis)){const was:[number,number]=[idAt(axis,0),idAt(axis,size(axis)-1)];insert(axis,size(axis),next-size(axis));stretch(s.meta,0,was,[was[0],idAt(axis,size(axis)-1)])}
    await t.query('UPDATE sheets SET layout=$2,meta=$3 WHERE id=$1',[s.id,JSON.stringify(s.layout),JSON.stringify({...s.meta,rowCount:next})]);
    inverse={rows:{sheet:s.id,was:s.meta.rowCount??null,now:next}};
  }else if(op.type==='range.move'){
    const s=find(op.sheet),{rows,cols}=s.layout;
    const at=(axis:any,id:number)=>{const i=indexOf(axis,id);if(i<0)throw new Reject('The range being moved was changed');return i};
    const r1=at(rows,op.range[0]),c1=at(cols,op.range[1]),r2=at(rows,op.range[2]),c2=at(cols,op.range[3]);
    const dr=at(rows,op.to[0])-r1,dc=at(cols,op.to[1])-c1,h=r2-r1+1,w=c2-c1+1;
    if(h<1||w<1||h*w>10000)throw new Reject('Move 10,000 cells or fewer');
    if(r2+dr>=size(rows)||c2+dc>=size(cols))throw new Reject('There is not enough room there');
    if(!dr&&!dc)throw new Reject('The range is already there');
    const areas=[[r1,c1,r2,c2],[r1+dr,c1+dc,r2+dr,c2+dc]] as [number,number,number,number][];
    const pos=(x:any)=>[indexOf(rows,x[0]),indexOf(cols,x[1]),indexOf(rows,x[2]),indexOf(cols,x[3])] as Range;
    const touches=(x:any)=>{const p=pos(x);return areas.some(a=>overlaps(a,p))};
    const inside=(p:number[])=>p[0]>=r1&&p[1]>=c1&&p[2]<=r2&&p[3]<=c2;
    const shifted=(p:number[])=>[idAt(rows,p[0]+dr),idAt(cols,p[1]+dc),idAt(rows,p[2]+dr),idAt(cols,p[3]+dc)];
    /** Whatever lies wholly inside the moved block travels with it. A partial overlap would be split, so it is refused. */
    const carry=(x:any,strict=true)=>{const p=pos(x);if(inside(p))return shifted(p);if(strict&&touches(x))throw new Reject('Select the whole merged, rule or named range, and keep the destination clear of others.');return x};
    if(!owner&&(s.meta.protect??[]).some((p:any)=>touches(p.range)))throw new Reject('That range is protected. Only the owner can move it.');
    const meta=structuredClone(s.meta),names=structuredClone(d.meta.names??{});
    for(const k of Object.keys(meta.merges??{}))meta.merges[k]=carry(meta.merges[k]);
    for(const key of['cond','valid','protect','charts'])for(const x of meta[key]??[])x.range=carry(x.range,key!=='charts');
    for(const v of Object.values<any>(names))if(v.sheet===s.id)v.range=carry(v.range);
    const comments:{id:string,was:string[],now:string[]}[]=[];
    for(const n of(await t.query('SELECT id,row_id,col_id FROM comments WHERE sheet_id=$1',[s.id])).rows){
      const p=[indexOf(rows,+n.row_id),indexOf(cols,+n.col_id)],q=[...p,...p];
      if(p[0]<0||p[1]<0)continue;
      if(inside(q))comments.push({id:n.id,was:[n.row_id,n.col_id],now:shifted(q).slice(0,2).map(String)});
      else if(overlaps(areas[1],q as Range))throw new Reject('The destination has comments.');
    }
    const ranges:{name:boolean,key:string,was:any,now:any}[]=[];
    for(const[name,a,b]of[[false,s.meta,meta],[true,d.meta.names??{},names]]as const)
      for(const key of Object.keys(b))if(canon(a[key])!==canon(b[key]))ranges.push({name,key,was:a[key]??null,now:b[key]??null});
    const old=new Map<string,any>((await contents(t,doc)).cells.map((x:any)=>[x.sheet_id+','+x.row_id+','+x.col_id,{input:x.input,style:x.style}]));
    const next=new Map(old),blank={input:'',style:{}};
    const key=(r:number,c:number)=>s.id+','+idAt(rows,r)+','+idAt(cols,c);
    const look=styler(s.layout,s.meta.fmt);
    for(let r=r1;r<=r2;r++)for(let c=c1;c<=c2;c++)next.set(key(r,c),Object.keys(look.under(r,c)).length?{input:'',style:{own:true}}:blank);
    for(let r=r1;r<=r2;r++)for(let c=c1;c<=c2;c++){const v=old.get(key(r,c))??blank;next.set(key(r+dr,c+dc),look.layered?{input:v.input,style:settle(look.style(r,c,v.style),look.under(r+dr,c+dc))}:v)}
    const label=s.name.toLowerCase();
    for(const[k,v]of next){const sid=k.split(',')[0],input=moveBlock(v.input,[r1,c1,r2,c2],dr,dc,n=>n===undefined?sid===s.id:n.toLowerCase()===label);if(input!==v.input)next.set(k,{...v,input})}
    const swap:Swap[]=[];
    for(const[k,v]of next){const was=old.get(k)??blank;if(canon(was)!==canon(v))swap.push({key:k,was,now:v})}
    await writeSwap(t,swap,revision,actor);
    if(ranges.length){
      await t.query('UPDATE sheets SET meta=$2 WHERE id=$1',[s.id,JSON.stringify(meta)]);
      await t.query('UPDATE documents SET meta=$2 WHERE id=$1',[doc,JSON.stringify({...d.meta,names})]);
    }
    for(const n of comments)await t.query('UPDATE comments SET row_id=$2,col_id=$3 WHERE id=$1',[n.id,...n.now]);
    inverse={swap,sheet:s.id,ranges,comments};

  }else if(op.type==='sort'){
    const s=find(op.sheet),[a,b,c,e]=op.range;
    const at=(axis:any,id:number)=>{const i=indexOf(axis,id);if(i<0)throw new Reject('The range being sorted was changed');return i};
    const r1=at(s.layout.rows,a),c1=at(s.layout.cols,b),r2=at(s.layout.rows,c),c2=at(s.layout.cols,e);
    if(r2<r1||c2<c1||(r2-r1+1)*(c2-c1+1)>100000)throw new Reject('Sort 100,000 cells or fewer');
    for(const x of Object.values<any>(s.meta.merges??{})){const i=indexOf(s.layout.rows,x[0]),j=indexOf(s.layout.cols,x[1]),k=indexOf(s.layout.rows,x[2]),l=indexOf(s.layout.cols,x[3]);if(overlaps([r1,c1,r2,c2],[i,j,k,l]))throw new Reject('Unmerge cells before sorting')}
    const all=await contents(t,doc),data=new Map<string,any>();
    for(const x of all.cells)data.set(x.sheet_id+','+x.row_id+','+x.col_id,x);
    const byName=(n?:string)=>n===undefined?s:sheets.find(x=>x.name.toLowerCase()===n.toLowerCase());
    const input=(r:number,c:number,n?:string)=>{const x=byName(n);return x?data.get(x.id+','+idAt(x.layout.rows,r)+','+idAt(x.layout.cols,c))?.input??'':''};
    const names:Record<string,Area>={};
    for(const[k,v]of Object.entries<any>(d.meta.names??{})){const x=sheets.find(q=>q.id===v.sheet);if(x){const[p,q,u,w]=v.range;names[k]={sheet:x.id===s.id?undefined:x.name,r1:indexOf(x.layout.rows,p),c1:indexOf(x.layout.cols,q),r2:indexOf(x.layout.rows,u),c2:indexOf(x.layout.cols,w)}}}
    // User-written regular expressions are not run on the server.
    const value=evaluator({input,names,current:s.name,regex:false,used:n=>byName(n)?[size(byName(n)!.layout.rows)-1,size(byName(n)!.layout.cols)-1]:null});
    const keys=op.keys.map(k=>({c:at(s.layout.cols,k.c),asc:k.asc,bg:k.bg,color:k.color}));
    // A colour key puts matching rows first and keeps the other rows in their order.
    const look=styler(s.layout,s.meta.fmt);
    const miss=(r:number,c:number,prop:'bg'|'color',want:string)=>look.style(r,c,data.get(s.id+','+idAt(s.layout.rows,r)+','+idAt(s.layout.cols,c))?.style??{})[prop]===want?0:1;
    for(const k of keys)for(let r=r1;r<=r2;r++)if(/REGEX/i.test(input(r,k.c)))throw new Reject('A sort column using REGEX formulas cannot be sorted');
    // TODAY and NOW follow the spreadsheet's time zone. Nothing below awaits until the order is known.
    setClock(d.meta.timeZone);
    const vals=new Map<number,any[]>();
    for(let r=r1;r<=r2;r++)vals.set(r,keys.map(k=>value.value(r,k.c)));
    const order=[...vals.keys()].sort((x,y)=>{
      for(const[i,k]of keys.entries()){const p=vals.get(x)![i],q=vals.get(y)![i];
        const prop=k.bg?'bg':k.color?'color':null;
        if(prop){const want=k[prop]!,n=miss(x,k.c,prop,want)-miss(y,k.c,prop,want);if(n)return k.asc?n:-n;continue}
        if(p===''||q===''){if(p!==q)return p===''?1:-1;continue}
        const n=p instanceof Err||q instanceof Err?Number(p instanceof Err)-Number(q instanceof Err):compare(p,q);if(n)return k.asc?n:-n}
      return x-y;
    });
    const writes:Write[]=[],before:any[]=[];
    order.forEach((from,i)=>{
      const to=r1+i;if(from===to)return;
      for(let col=c1;col<=c2;col++){
        const ci=idAt(s.layout.cols,col),src=data.get(s.id+','+idAt(s.layout.rows,from)+','+ci),dst=data.get(s.id+','+idAt(s.layout.rows,to)+','+ci);
        // A blank cell still moves if range formatting makes it look different from its new place.
        if(!src&&!dst&&canon(look.under(from,col))===canon(look.under(to,col)))continue;
        writes.push({r:String(idAt(s.layout.rows,to)),c:String(ci),input:offset(src?.input??'',to-from,0),style:look.layered?settle(look.style(from,col,src?.style??{}),look.under(to,col)):src?.style??{}});
        before.push({input:dst?.input??'',style:dst?.style??{}});
      }
    });
    guard(s,writes.map(w=>[+w.r,+w.c]));
    keepsRules(s,writes.map((w,i)=>({r:+w.r,c:+w.c,input:w.input,was:before[i].input})));
    if(writes.length)await writeCells(t,s.id,writes,revision,actor);
    const out=writes.map(w=>({sheet_id:s.id,row_id:w.r,col_id:w.c,input:w.input,style:w.style}));
    inverse={cells:before,after:out};
    result=cellsResult(out);

  }else if(op.type==='meta'||op.type==='doc.meta'){
    const s=op.type==='meta'?find(op.sheet):null,meta=s?s.meta:d.meta,patch=op.patch as Record<string,any>;
    if(s){
      if('protect' in patch&&!owner)throw new Reject('Only the owner can change protected ranges');
      for(const[k,v]of Object.entries<any>(patch.merges??{})){
        if(!v)continue;
        const ix=(x:number[])=>[indexOf(s.layout.rows,x[0]),indexOf(s.layout.cols,x[1]),indexOf(s.layout.rows,x[2]),indexOf(s.layout.cols,x[3])] as Range;
        for(const[k2,o]of Object.entries<any>(meta.merges??{}))if(k2!==k&&patch.merges[k2]!==null&&overlaps(ix(v),ix(o)))throw new Reject('Merged cells cannot overlap');
      }
    }
    const{next,before,after}=patchMeta(meta,patch);
    await t.query(s?'UPDATE sheets SET meta=$2 WHERE id=$1':'UPDATE documents SET meta=$2 WHERE id=$1',[s?s.id:doc,JSON.stringify(next)]);
    inverse={scope:s?.id??null,before,after};
    result={type:'meta',opId:op.opId,revision,sheet:s?.id??null,meta:next};

  }else if(op.type==='undo'){
    const x=(await t.query('SELECT inverse,revision,type FROM operations WHERE op_id=$1 AND document_id=$2 AND actor_id=$3',[op.target,doc,actor])).rows[0];
    if(x?.inverse.sheetOp){
      const o=x.inverse.sheetOp,stale=()=>new Reject('Cannot undo: the sheets have changed since');
      if(o.kind==='created'){
        const s=find(o.id);
        if(sheets.length===1)throw new Reject('A spreadsheet needs at least one sheet');
        if(!owner&&s.meta.protect?.length)throw new Reject('This sheet has protected ranges. Only the owner can remove it.');
        if((await t.query('SELECT 1 FROM cells WHERE sheet_id=$1 AND revision>$2 AND actor_id IS DISTINCT FROM $3 LIMIT 1',[s.id,x.revision,actor])).rows[0])throw new Reject('Cannot undo: someone else has typed in that sheet');
        await t.query('UPDATE sheets SET deleted=true,name=id::text WHERE id=$1',[s.id]);
        inverse={sheetOp:{kind:'deleted',id:s.id,name:s.name}};
      }else if(o.kind==='deleted'){
        if(sheets.length>=50)throw new Reject('Sheet limit reached');
        if(sheets.some(s=>s.id===o.id))throw stale();
        await t.query('UPDATE sheets SET deleted=false,name=$2 WHERE id=$1 AND document_id=$3',[o.id,free(o.name),doc]);
        inverse={sheetOp:{kind:'created',id:o.id}};
      }else if(o.kind==='renamed'){
        const s=find(o.id);if(s.name!==o.to)throw stale();
        const next=free(o.from,o.id);
        await t.query('UPDATE sheets SET name=$2 WHERE id=$1',[o.id,next]);
        await rewrite(t,doc,input=>renameSheet(input,s.name,next));
        inverse={sheetOp:{kind:'renamed',id:o.id,from:s.name,to:next}};
      }else{
        const rank=(id:string)=>{const i=o.order.indexOf(id);return i<0?o.order.length:i};
        for(const[i,s]of[...sheets].sort((a,b)=>rank(a.id)-rank(b.id)).entries())await t.query('UPDATE sheets SET position=$2 WHERE id=$1',[s.id,'a'+String(i).padStart(4,'0')]);
        inverse={sheetOp:{kind:'moved',order:sheets.map(s=>s.id)}};
      }
    }else if(x?.inverse.format){
      const{sheet:sid,was,now,cells}=x.inverse.format,s=find(sid);
      if(canon(s.meta.fmt??null)!==canon(now))throw new Reject('Cannot undo: the formatting has changed since');
      if(!owner&&s.meta.protect?.length)throw new Reject('This sheet has protected ranges. Only the owner can undo that.');
      const cur=await readCells(t,s.id,cells);
      // Cells restyled since are left alone; typed values are never touched.
      const back=cells.filter((e:any)=>canon(cur.get(e.r+','+e.c)?.style)===canon(e.now));
      await writeStyles(t,s.id,back.map((e:any)=>({r:e.r,c:e.c,style:e.was})));
      const meta={...s.meta};if(was===null)delete meta.fmt;else meta.fmt=was;
      await t.query('UPDATE sheets SET meta=$2 WHERE id=$1',[s.id,JSON.stringify(meta)]);
      inverse={format:{sheet:sid,was:now,now:was,cells:back.map((e:any)=>({r:e.r,c:e.c,was:e.now,now:e.was}))}};
    }else if(x?.inverse.rows){
      const{sheet:sid,was,now}=x.inverse.rows,s=find(sid);
      if((s.meta.rowCount??null)!==now)throw new Reject('Cannot undo: the row count has changed since');
      // Only the shown row count changes, so typed data can never be lost.
      const meta={...s.meta};if(was===null)delete meta.rowCount;else meta.rowCount=was;
      await t.query('UPDATE sheets SET meta=$2 WHERE id=$1',[s.id,JSON.stringify(meta)]);
      inverse={rows:{sheet:sid,was:now,now:was}};
    }else if(x?.inverse.swap){
      const list=x.inverse.swap as Swap[],protect=sheets.flatMap(s=>s.meta.protect??[]);
      if(!owner&&protect.length)throw new Reject('This spreadsheet has protected ranges. Only the owner can undo that.');
      for(const e of list){
        const[sid,r,c]=e.key.split(',');find(sid);
        const cur=(await t.query('SELECT input,style FROM cells WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3',[sid,r,c])).rows[0]??{input:'',style:{}};
        if(canon({input:cur.input,style:cur.style})!==canon(e.now))throw new Reject('Cannot undo: those cells have changed since');
      }
      const swap=list.map(e=>({key:e.key,was:e.now,now:e.was}));
      await writeSwap(t,swap,revision,actor);
      inverse={swap};
      const{block,ranges,comments}=x.inverse;
      const home:string|undefined=block?.sheet??x.inverse.sheet;
      if(home){
        const s=find(home),meta={...s.meta},names={...d.meta.names};
        const put=(to:any,key:string,was:any,now:any)=>{if(canon(to[key])!==canon(now))throw new Reject('Cannot undo: the sheet has changed since');if(was===null)delete to[key];else to[key]=was};
        for(const e of ranges)put(e.name?names:meta,e.key,e.was,e.now);
        if(ranges.length){
          await t.query('UPDATE sheets SET meta=$2 WHERE id=$1',[s.id,JSON.stringify(meta)]);
          await t.query('UPDATE documents SET meta=$2 WHERE id=$1',[doc,JSON.stringify({...d.meta,names})]);
        }
        for(const m of comments)await t.query('UPDATE comments SET row_id=$2,col_id=$3 WHERE id=$1 AND row_id=$4 AND col_id=$5',[m.id,...m.was,...m.now]);
        Object.assign(inverse,{...(block?{block:{...block,sign:-block.sign}}:{sheet:home}),ranges:ranges.map((e:any)=>({...e,was:e.now,now:e.was})),comments:comments.map((m:any)=>({id:m.id,was:m.now,now:m.was}))});
      }
    }else if(x?.inverse.struct){
      const{struct:{sheet:sid,dim,before,after},shifts:done,refs}=x.inverse,s=find(sid),axis=dim==='r'?s.layout.rows:s.layout.cols;
      const names=d.meta.names??{},metaMoved=canon(content(before.meta))!==canon(content(after.meta)),namesMoved=canon(before.names)!==canon(after.names);
      if(canon(axis.runs)!==canon(after.runs)||(metaMoved&&canon(content(s.meta))!==canon(content(after.meta)))||(namesMoved&&canon(names)!==canon(after.names)))throw new Reject('Cannot undo: the sheet has changed since');
      const kept=ids(before.runs),gone=[...ids(after.runs)].filter(i=>!kept.has(i)).map(String);
      if(gone.length&&(await t.query(`SELECT 1 FROM cells WHERE sheet_id=$1 AND ${dim==='r'?'row_id':'col_id'} IN (SELECT jsonb_array_elements_text($2::jsonb)) AND input<>'' AND revision>$3 AND actor_id IS DISTINCT FROM $4 LIMIT 1`,[s.id,JSON.stringify(gone),x.revision,x.type==='undo'?actor:null])).rows[0])throw new Reject('Cannot undo: something has been typed there since');
      axis.runs=before.runs;
      // The row count goes back only if nobody has changed it since.
      const count=canon(rowState(s.meta))===canon(rowState(after.meta))?rowState(before.meta):rowState(s.meta);
      await t.query('UPDATE sheets SET layout=$2,meta=$3 WHERE id=$1',[s.id,JSON.stringify(s.layout),JSON.stringify({...content(metaMoved?before.meta:s.meta),...count})]);
      if(namesMoved)await t.query('UPDATE documents SET meta=$2 WHERE id=$1',[doc,JSON.stringify({...d.meta,names:before.names})]);
      const shifts:Shift[]=[...done as Shift[]].reverse().map((h):Shift=>'len' in h?{dim:h.dim,at:h.to,len:h.len,to:h.at}:{...h,n:h.n===1?-1:1}),label=s.name.toLowerCase();
      const exact=new Map((refs as Ref[]).map(f=>[f.s+','+f.r+','+f.c,f]));
      // A formula nobody has touched since gets its exact old text back; others are shifted.
      const changed=await rewrite(t,doc,(input,from)=>shifts.reduce((v,h)=>shift(v,h,q=>q===undefined?from===s.id:q.toLowerCase()===label),input));
      for(const c of changed){const e=exact.get(c.s+','+c.r+','+c.c);if(e&&e.now===c.old){exact.delete(c.s+','+c.r+','+c.c);c.now=e.old;await t.query('UPDATE cells SET input=$4 WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3',[c.s,c.r,c.c,e.old])}else exact.delete(c.s+','+c.r+','+c.c)}
      for(const e of exact.values()){const r=await t.query('UPDATE cells SET input=$4 WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3 AND input=$5 RETURNING 1',[e.s,e.r,e.c,e.old,e.now]);if(r.rows[0])changed.push({s:e.s,r:e.r,c:e.c,old:e.now,now:e.old})}
      inverse={shifts,struct:{sheet:sid,dim,before:after,after:before},refs:changed};
    }else if(x?.inverse.before){
      const{scope,before,after}=x.inverse,s=scope?find(scope):null,meta=s?s.meta:d.meta;
      if('protect' in after&&!owner)throw new Reject('Only the owner can change protected ranges');
      const now=patchMeta(meta,after).before;
      if(canon(now)!==canon(after))throw new Reject('Cannot undo: someone has changed this setting since');
      const{next}=patchMeta(meta,before);
      await t.query(s?'UPDATE sheets SET meta=$2 WHERE id=$1':'UPDATE documents SET meta=$2 WHERE id=$1',[s?s.id:doc,JSON.stringify(next)]);
      inverse={scope,before:after,after:before};
      result={type:'meta',opId:op.opId,revision,sheet:s?.id??null,meta:next};
    }else{
      if(!x?.inverse.after)throw new Reject('That change cannot be undone');
      const{after,cells:was}=x.inverse;
      if(!after.length){result=cellsResult([])}
      else{
        const s=find(after[0].sheet_id);
        guard(s,after.map((a:any)=>[+a.row_id,+a.col_id]));
        const now=await readCells(t,s.id,after.map((a:any)=>({r:a.row_id,c:a.col_id})));
        // Restored formulas may predate rows inserted or deleted since.
        const{fix}=await catchUp(t,doc,Number(x.revision),sheets,s.id);
        const writes:Write[]=[],before:any[]=[];
        for(const[i,a]of after.entries()){
          const cur=now.get(a.row_id+','+a.col_id);
          // Only reverse cells that still hold exactly what this user wrote.
          if(!cur||cur.actor_id!==actor||cur.input!==a.input||canon(cur.style)!==canon(a.style))throw new Reject('Cannot undo: the cell has changed since your edit');
          writes.push({r:a.row_id,c:a.col_id,input:fix(was[i].input),style:was[i].style});
          before.push({input:a.input,style:a.style});
        }
        await writeCells(t,s.id,writes,revision,actor);
        const out=writes.map(w=>({sheet_id:s.id,row_id:w.r,col_id:w.c,input:w.input,style:w.style}));
        inverse={cells:before,after:out};
        result=cellsResult(out);
      }
    }

  }else if(op.type==='cells.shift'){
    // range holds stable ids: first row, first column, last row, last column.
    const s=find(op.sheet),{rows,cols}=s.layout;
    const[r1,c1,r2,c2]=[indexOf(rows,op.range[0]),indexOf(cols,op.range[1]),indexOf(rows,op.range[2]),indexOf(cols,op.range[3])];
    if(r1<0||c1<0||r2<r1||c2<c1)throw new Reject('Those cells have changed. Try again.');
    const k:Block={dim:op.dim,r1,c1,r2,c2,sign:op.del?-1:1},down=op.dim==='r',start=down?r1:c1,n=(down?r2-r1:c2-c1)+1,limit=size(down?rows:cols);
    const touched=(r:number,c:number)=>down?c>=c1&&c<=c2&&r>=r1:r>=r1&&r<=r2&&c>=c1;
    const hits=(x:number[])=>{const a=[indexOf(rows,x[0]),indexOf(cols,x[1]),indexOf(rows,x[2]),indexOf(cols,x[3])];return down?a[1]<=c2&&a[3]>=c1&&a[2]>=r1:a[0]<=r2&&a[2]>=r1&&a[3]>=c1};
    if(Object.values<number[]>(s.meta.merges??{}).some(hits))throw new Reject('Unmerge the cells in the way first.');
    if(!owner&&(s.meta.protect??[]).some((p:any)=>hits(p.range)))throw new Reject('That would move a protected range. Only the owner can do it.');
    const all=(await t.query("SELECT c.sheet_id,c.row_id,c.col_id,c.input,c.style FROM cells c JOIN sheets s ON s.id=c.sheet_id WHERE s.document_id=$1 AND NOT s.deleted AND (c.sheet_id=$2 OR c.input LIKE '=%')",[doc,s.id])).rows;
    type V={input:string,style:any};
    const old=new Map<string,V>(),next=new Map<string,V>(),moving:[number,number,V][]=[],label=s.name.toLowerCase();
    const fix=(input:string,sid:string)=>shiftCells(input,k,q=>q===undefined?sid===s.id:q.toLowerCase()===label);
    for(const x of all){
      const key=x.sheet_id+','+x.row_id+','+x.col_id,v={input:x.input,style:x.style},r=indexOf(rows,+x.row_id),c=indexOf(cols,+x.col_id);
      old.set(key,v);
      if(x.sheet_id===s.id&&r>=0&&c>=0&&touched(r,c)){moving.push([r,c,v]);next.set(key,{input:'',style:{}})}
      else next.set(key,{input:fix(x.input,x.sheet_id),style:x.style});
    }
    if(moving.length>100000)throw new Reject('Too many cells would move at once');
    const block:Shifted={...k,sheet:s.id,rows:structuredClone(rows),cols:structuredClone(cols)};
    const names=d.meta.names??{},after=shiftRanges(block,s.meta,names);
    const from=styler(s.layout,s.meta.fmt),onto=styler(s.layout,after.meta.fmt);
    if(from.layered){
      // Blank cells near the edge of a formatted range have to carry its look too.
      const axis=down?rows:cols,j=down?0:1;
      const edges=(s.meta.fmt as any[]).flatMap(l=>{const a=indexOf(axis,l.range[j]),b=indexOf(axis,l.range[j+2]);return[a,b<limit-1?b+1:0]});
      const end=Math.min(limit,edges.reduce((a,b)=>Math.max(a,b),0)+n+1),first=down?c1:r1,last=down?c2:r2;
      if((end-start)*(last-first+1)>100000)throw new Reject('Too many formatted cells would move at once');
      const stored=new Set(moving.map(([r,c])=>r+','+c));
      for(let i=start;i<end;i++)for(let lane=first;lane<=last;lane++){
        const r=down?i:lane,c=down?lane:i;
        if(!stored.has(r+','+c))moving.push([r,c,{input:'',style:{}}]);
      }
    }
    for(const[r,c,v]of moving){
      const i=down?r:c;if(op.del&&i<start+n)continue;
      const j=i+k.sign*n;
      if(j>=limit){if(v.input!==''||v.style?.note||v.style?.link)throw new Reject('That would push data off the sheet. Add rows or columns first.');continue}
      const y=down?j:r,z=down?c:j;
      next.set(s.id+','+idAt(rows,y)+','+idAt(cols,z),{input:fix(v.input,s.id),style:from.layered||onto.layered?settle(from.style(r,c,v.style),onto.under(y,z)):v.style});
    }
    const blank={input:'',style:{}},swap:Swap[]=[];
    for(const[key,v]of next){const was=old.get(key)??blank;if(canon(was)!==canon(v))swap.push({key,was,now:v})}
    await writeSwap(t,swap,revision,actor);
    keepsRules({layout:s.layout,meta:after.meta},swap.filter(e=>e.key.startsWith(s.id+',')).map(e=>{const[,r,c]=e.key.split(',');return{r:+r,c:+c,input:e.now.input,was:e.was.input}}));
    const ranges:{name:boolean,key:string,was:any,now:any}[]=[];
    for(const[name,a,b]of[[false,s.meta,after.meta],[true,names,after.names]]as const)
      for(const key of new Set([...Object.keys(a),...Object.keys(b)]))if(canon(a[key])!==canon(b[key]))ranges.push({name,key,was:a[key]??null,now:b[key]??null});
    if(ranges.length){
      await t.query('UPDATE sheets SET meta=$2 WHERE id=$1',[s.id,JSON.stringify(after.meta)]);
      await t.query('UPDATE documents SET meta=$2 WHERE id=$1',[doc,JSON.stringify({...d.meta,names:after.names})]);
    }
    // Comments follow their cell. One whose cell is deleted is parked out of sight so that undo can bring it back.
    const comments:{id:string,was:string[],now:string[]}[]=[];
    for(const m of(await t.query('SELECT id,row_id,col_id FROM comments WHERE sheet_id=$1',[s.id])).rows){
      if(+m.row_id<0)continue;
      const to=follow(block,+m.row_id,+m.col_id),now=to?to.map(String):['-1',m.col_id];
      if(now[0]===m.row_id&&now[1]===m.col_id)continue;
      comments.push({id:m.id,was:[m.row_id,m.col_id],now});
      await t.query('UPDATE comments SET row_id=$2,col_id=$3 WHERE id=$1',[m.id,...now]);
    }
    inverse={swap,block,ranges,comments};
  }else if(op.type==='axis.move'){
    const s=find(op.sheet),axis=op.dim==='r'?s.layout.rows:s.layout.cols,j=op.dim==='r'?0:1;
    const at=indexOf(axis,op.ids[0]),len=op.ids.length,target=indexOf(axis,op.before);
    if(at<0||target<0||op.ids.some((id,i)=>indexOf(axis,id)!==at+i))throw new Reject('Those rows or columns have changed. Try again.');
    const gap=target+(op.after?1:0);
    if(gap>=at&&gap<=at+len)throw new Reject('They are already there');
    const m={at,len,to:gap>at?gap-len:gap},state=()=>structuredClone({runs:axis.runs,meta:s.meta,names:d.meta.names??{}}),before=state();
    // Ranges are held by id, so read every end as a position before the order changes.
    const spans:{r:number[],s:number,e:number}[]=[];
    const note=(r:number[])=>{const a=indexOf(axis,r[j]),b=indexOf(axis,r[j+2]);if(a>=0&&b>=0)spans.push({r,s:a,e:b});return[a,b]};
    for(const r of Object.values<number[]>(s.meta.merges??{})){
      const[a,b]=note(r);
      if(a===b)continue;
      const whole=a>=at&&b<at+len,apart=b<at||a>=at+len;
      if(!whole&&!(apart&&moved(b,m)-moved(a,m)===b-a))throw new Reject('Moving these would split merged cells. Unmerge them first.');
    }
    for(const p of s.meta.protect??[]){const[a,b]=note(p.range),[x,y]=movedSpan(a,b,m);if(!owner&&((a<at+len&&b>=at)||x!==a||y!==b))throw new Reject('That range is protected. Only the owner can move it.')}
    for(const key of['cond','valid','charts','fmt'])for(const x of s.meta[key]??[])note(x.range);
    for(const key of['filter','bands'])if(s.meta[key])note(s.meta[key].range);
    for(const v of Object.values<any>(d.meta.names??{}))if(v.sheet===s.id)note(v.range);
    for(const g of s.meta.groups??[])if(g.dim===op.dim)note(g.range);
    move(axis,at,len,m.to);
    for(const x of spans){const[a,b]=movedSpan(x.s,x.e,m);x.r[j]=idAt(axis,a);x.r[j+2]=idAt(axis,b)}
    await t.query('UPDATE documents SET meta=$2 WHERE id=$1',[doc,JSON.stringify(d.meta)]);
    await t.query('UPDATE sheets SET layout=$2,meta=$3 WHERE id=$1',[s.id,JSON.stringify(s.layout),JSON.stringify(s.meta)]);
    const shifts:Shift[]=[{dim:op.dim,...m}],label=s.name.toLowerCase();
    const refs=await rewrite(t,doc,(input,sid)=>shift(input,shifts[0],q=>q===undefined?sid===s.id:q.toLowerCase()===label));
    inverse={shifts,struct:{sheet:s.id,dim:op.dim,before,after:state()},refs};
  }else if(op.type==='axis.insert'||op.type==='axis.delete'){
    const s=find(op.sheet),axis=op.dim==='r'?s.layout.rows:s.layout.cols,shifts:Shift[]=[];
    const state=()=>structuredClone({runs:axis.runs,meta:s.meta,names:d.meta.names??{}}),before=state();
    if(op.type==='axis.insert'){
      let at=indexOf(axis,op.before);
      if(at<0)throw new Reject('The insertion point was deleted');
      if(op.after)at++;
      if(size(axis)+op.count>(op.dim==='r'?200000:702))throw new Reject('Sheet size limit reached');
      const j=op.dim==='r'?0:1,was:[number,number]=[idAt(axis,0),idAt(axis,size(axis)-1)];
      if(op.dim==='r'&&s.meta.trimmed)s.meta.rowCount=await shownRows(t,s)+op.count;
      insert(axis,at,op.count);stretch(s.meta,j,was,[idAt(axis,0),idAt(axis,size(axis)-1)]);for(let i=0;i<op.count;i++)shifts.push({dim:op.dim,at,n:1});
    }else{
      const j=op.dim==='r'?0:1,doomed=new Set(op.ids);
      if(!owner)for(const p of s.meta.protect??[]){
        const lo=indexOf(axis,p.range[j]),hi=indexOf(axis,p.range[j+2]);
        if(op.ids.some(id=>{const i=indexOf(axis,id);return i>=lo&&i<=hi}))throw new Reject('That range is protected. Only the owner can delete it.');
      }
      // Ranges whose end row or column is removed shrink to the nearest survivor.
      const trim=(r:number[])=>{
        let lo=indexOf(axis,r[j]),hi=indexOf(axis,r[j+2]);
        if(lo<0||hi<0)return r;
        while(lo<=hi&&doomed.has(idAt(axis,lo)))lo++;while(hi>=lo&&doomed.has(idAt(axis,hi)))hi--;
        if(lo>hi)return null;
        const out=[...r];out[j]=idAt(axis,lo);out[j+2]=idAt(axis,hi);return out;
      };
      const meta=s.meta;
      if(op.dim==='r'){
        // The sheet gets shorter by the rows removed from view.
        const shown=await shownRows(t,s),cut=[...doomed].filter(id=>{const i=indexOf(axis,id);return i>=0&&i<shown}).length;
        meta.rowCount=Math.max(1,shown-cut);meta.trimmed=true;
      }
      for(const[k,v]of Object.entries<any>(meta.merges??{})){const x=trim(v);if(!x||(x[0]===x[2]&&x[1]===x[3]))delete meta.merges[k];else meta.merges[k]=x}
      for(const key of['cond','valid','charts','protect','fmt'])if(meta[key])meta[key]=meta[key].flatMap((x:any)=>{const r=trim(x.range);return r?[{...x,range:r}]:[]});
      if(meta.groups)meta.groups=meta.groups.flatMap((g:any)=>{if(g.dim!==op.dim)return[g];const r=trim(g.range);return r?[{...g,range:r}]:[]});
      for(const key of['filter','bands'])if(meta[key]){const r=trim(meta[key].range);if(r)meta[key].range=r;else delete meta[key]}
      for(const[k,v]of Object.entries<any>(d.meta.names??{}))if(v.sheet===s.id){const x=trim(v.range);if(x)v.range=x;else delete d.meta.names[k]}
      await t.query('UPDATE documents SET meta=$2 WHERE id=$1',[doc,JSON.stringify(d.meta)]);
      for(const id of op.ids){
        const at=indexOf(axis,id);if(at<0||size(axis)===1)continue;
        remove(axis,at);shifts.push({dim:op.dim,at,n:-1});
      }
    }
    await t.query('UPDATE sheets SET layout=$2,meta=$3 WHERE id=$1',[s.id,JSON.stringify(s.layout),JSON.stringify(s.meta)]);
    const label=s.name.toLowerCase();
    const refs=await rewrite(t,doc,(input,sid)=>shifts.reduce((x,sh)=>shift(x,sh,q=>q===undefined?sid===s.id:q.toLowerCase()===label),input));
    inverse={shifts,struct:{sheet:s.id,dim:op.dim,before,after:state()},refs};

  }else if(op.type==='format'){
    const s=find(op.sheet),{rows,cols}=s.layout;
    const area:Range=[indexOf(rows,op.range[0]),indexOf(cols,op.range[1]),indexOf(rows,op.range[2]),indexOf(cols,op.range[3])];
    if(area.some(v=>v<0)||area[2]<area[0]||area[3]<area[1])throw new Reject('Those cells have changed. Try again.');
    const set=op.set??{};
    if(!op.clear&&!Object.keys(set).length)throw new Reject('There is no formatting to apply');
    if(!owner&&(s.meta.protect??[]).some((p:any)=>overlaps(area,[indexOf(rows,p.range[0]),indexOf(cols,p.range[1]),indexOf(rows,p.range[2]),indexOf(cols,p.range[3])])))throw new Reject('That range is protected. Only the owner can edit it.');
    // Only cells that already exist are touched; the layer covers the blank ones.
    const stored=(await t.query("SELECT row_id,col_id,style FROM cells WHERE sheet_id=$1 AND style::text<>'{}'",[s.id])).rows;
    const changed:{r:string,c:string,was:any,now:any}[]=[];
    for(const x of stored){
      const r=indexOf(rows,+x.row_id),c=indexOf(cols,+x.col_id);
      if(r<area[0]||r>area[2]||c<area[1]||c>area[3])continue;
      const now=op.clear?Object.fromEntries(Object.entries(x.style).filter(([k])=>k==='note'||k==='link'))
        :x.style.own?combine(x.style,set):Object.fromEntries(Object.entries(x.style).filter(([k])=>!(k in set)));
      // A cell with its own border keeps those sides when more are added.
      if(!op.clear&&!x.style.own&&addsSides(set)&&x.style.border)(now as any).border={...x.style.border,...set.border};
      if(canon(x.style)!==canon(now))changed.push({r:x.row_id,c:x.col_id,was:x.style,now});
    }
    if(changed.length>300000)throw new Reject('Too many formatted cells to change at once. Format a smaller range.');
    await writeStyles(t,s.id,changed.map(e=>({r:e.r,c:e.c,style:e.now})));
    const fmt=compose(s.layout,s.meta.fmt??[],op.range,op.clear?{clear:true}:{set});
    if(fmt.length>500)throw new Reject('This sheet has too many separate formatting ranges. Format the whole sheet or clear some formatting.');
    const meta={...s.meta};if(fmt.length)meta.fmt=fmt;else delete meta.fmt;
    await t.query('UPDATE sheets SET meta=$2 WHERE id=$1',[s.id,JSON.stringify(meta)]);
    inverse={format:{sheet:s.id,was:s.meta.fmt??null,now:meta.fmt??null,cells:changed}};
  }else if(op.type==='sheet.add'){
    if(sheets.length>=50)throw new Reject('Sheet limit reached');
    const id=randomUUID();inverse={sheetOp:{kind:'created',id}};
    await t.query('INSERT INTO sheets(id,document_id,name,position) VALUES($1,$2,$3,$4)',[id,doc,free(op.name),'b'+String(revision).padStart(12,'0')]);
  }else if(op.type==='sheet.duplicate'){
    if(sheets.length>=50)throw new Reject('Sheet limit reached');
    const s=find(op.sheet),id=randomUUID(),copyName=free('Copy of '+s.name);inverse={sheetOp:{kind:'created',id}};
    await t.query('INSERT INTO sheets(id,document_id,name,position,layout,meta) VALUES($1,$2,$3,$4,$5,$6)',[id,doc,copyName,s.position+'~'+String(revision).padStart(12,'0'),JSON.stringify(s.layout),JSON.stringify(s.meta)]);
    await t.query('INSERT INTO cells SELECT $2::uuid,row_id,col_id,input,style,$3::bigint,$4::uuid FROM cells WHERE sheet_id=$1',[s.id,id,revision,actor]);
    // A formula that names its own sheet (Data!A1 inside Data) should read the copy, not the original.
    for(const c of(await t.query("SELECT row_id,col_id,input FROM cells WHERE sheet_id=$1 AND input LIKE '=%!%'",[id])).rows){
      const next=renameSheet(c.input,s.name,copyName);
      if(next!==c.input)await t.query('UPDATE cells SET input=$4 WHERE sheet_id=$1 AND row_id=$2 AND col_id=$3',[id,c.row_id,c.col_id,next]);
    }
    await t.query('INSERT INTO filter_views(id,sheet_id,user_id,name,filter) SELECT gen_random_uuid(),$2::uuid,user_id,name,filter FROM filter_views WHERE sheet_id=$1',[s.id,id]);
  }else if(op.type==='sheet.move'){
    const s=find(op.sheet),order=sheets.filter(x=>x!==s);inverse={sheetOp:{kind:'moved',order:sheets.map(x=>x.id)}};order.splice(Math.min(op.to,order.length),0,s);
    for(const[i,x]of order.entries())await t.query('UPDATE sheets SET position=$2 WHERE id=$1',[x.id,'a'+String(i).padStart(4,'0')]);
  }else if(op.type==='sheet.rename'){
    const s=find(op.sheet),next=free(op.name,op.sheet);
    inverse={sheetOp:{kind:'renamed',id:s.id,from:s.name,to:next}};
    await t.query('UPDATE sheets SET name=$2 WHERE id=$1',[op.sheet,next]);
    await rewrite(t,doc,input=>renameSheet(input,s.name,next));
  }else if(op.type==='sheet.delete'){
    const s=find(op.sheet);if(sheets.length===1)throw new Reject('A spreadsheet needs at least one sheet');
    if(!owner&&s.meta.protect?.length)throw new Reject('This sheet has protected ranges. Only the owner can delete it.');
    // Rename on delete so the old name can be reused.
    await t.query('UPDATE sheets SET deleted=true,name=id::text WHERE id=$1',[op.sheet]);
    inverse={sheetOp:{kind:'deleted',id:s.id,name:s.name}};
  }else{
    const v=(await t.query('SELECT data FROM versions WHERE id=$1 AND document_id=$2',[op.version,doc])).rows[0];
    if(!v)throw new Reject('That version no longer exists');
    if(!owner&&sheets.some(s=>s.meta.protect?.length))throw new Reject('Only the owner can restore a spreadsheet with protected ranges');
    await saveVersion(t,doc,revision-1,actor,'Before restore');
    await t.query('UPDATE sheets SET deleted=true,name=id::text WHERE document_id=$1',[doc]);
    for(const s of v.data.sheets){
      await t.query('UPDATE sheets SET deleted=false,name=$2,position=$3,layout=$4,meta=$5 WHERE id=$1 AND document_id=$6',[s.id,s.name,s.position,JSON.stringify(s.layout),JSON.stringify(s.meta),doc]);
      await t.query('DELETE FROM cells WHERE sheet_id=$1',[s.id]);
      const list=v.data.cells.filter((c:any)=>c.sheet_id===s.id).map((c:any)=>({r:c.row_id,c:c.col_id,input:c.input,style:c.style}));
      if(list.length)await writeCells(t,s.id,list,revision,actor);
    }
    await t.query('UPDATE documents SET meta=$2 WHERE id=$1',[doc,JSON.stringify(v.data.meta)]);
  }
  await t.query('INSERT INTO operations(document_id,revision,op_id,actor_id,client_id,base_revision,type,payload,inverse) VALUES($1,$2,$3,$4,$5,$6,$7,$8,$9)',
    [doc,revision,op.opId,actor,op.clientId,op.baseRevision,op.type,JSON.stringify(op),JSON.stringify(inverse)]);
  await t.query('UPDATE documents SET revision=$2,updated_at=now() WHERE id=$1',[doc,revision]);
  return result;
}
