import {colName,quoteSheet} from './refs';
/** Pivot tables are ordinary formulas over the source range, so their figures follow later edits. */
export type Agg='Sum'|'Count'|'Average'|'Min'|'Max';
export type Pivot={sheet:string,range:number[],row:number,col?:number,val:number,agg:Agg,filter?:{col:number,value:string}};
type Out={r:number,c:number,input:string,style:any};
const str=(s:string)=>`"${s.replace(/"/g,'""')}"`;
const exactly=(s:string)=>str('='+s.replace(/[~*?]/g,'~$&'));
export function pivotCells(p:Pivot,get:(r:number,c:number)=>unknown,format?:string):Out[]{
  const[r1,c1,r2,c2]=p.range,text=(r:number,c:number)=>String(get(r,c)??'');
  const ref=(c:number)=>`${quoteSheet(p.sheet)}!$${colName(c)}$${r1+2}:$${colName(c)}$${r2+1}`;
  const rows=Array.from({length:r2-r1},(_,i)=>r1+1+i).filter(r=>!p.filter||text(r,p.filter.col).toLowerCase()===p.filter.value.toLowerCase());
  const keys=(c:number)=>[...new Map(rows.map(r=>text(r,c)).filter(Boolean).reverse().map(k=>[k.toLowerCase(),k])).values()].sort((a,b)=>a.localeCompare(b,undefined,{numeric:true}));
  const down=keys(p.row),across=p.col===undefined?[]:keys(p.col);
  if(!down.length)throw new Error('There is no data to summarise.');
  if(down.length>200||across.length>50)throw new Error('Too many groups: up to 200 rows and 50 columns.');
  const formula=(rowKey?:string,colKey?:string)=>{
    const pairs=[ref(p.row),rowKey===undefined?'"<>"':exactly(rowKey)];
    if(p.col!==undefined)pairs.push(ref(p.col),colKey===undefined?'"<>"':exactly(colKey));
    if(p.filter)pairs.push(ref(p.filter.col),exactly(p.filter.value));
    const where=pairs.join(','),val=ref(p.val),count=`COUNTIFS(${where},${val},"<>")`;
    if(p.agg==='Count')return'='+count;
    if(p.agg==='Sum')return`=SUMIFS(${val},${where})`;
    if(p.agg==='Average')return`=IFERROR(AVERAGEIFS(${val},${where}),"")`;
    return`=IF(${count}=0,"",${p.agg.toUpperCase()}IFS(${val},${where}))`;
  };
  const head={bold:true,bg:'#e6f2f1'},num=p.agg!=='Count'&&format?{format}:{},out:Out[]=[];
  // Labels that look like formulas are written as quoted text so source data can never run.
  const put=(r:number,c:number,v:string,style:any={})=>out.push({r,c,input:v,style});
  const label=(v:string)=>/^[=+]/.test(v)?'='+str(v):v;
  const name=(c:number)=>text(r1,c)||colName(c);
  put(0,0,label(name(p.row)),head);
  const columns:(string|undefined)[]=p.col===undefined?[undefined]:[...across,undefined];
  columns.forEach((k,j)=>put(0,j+1,k===undefined?(p.col===undefined?label(`${p.agg} of ${name(p.val)}`):'Total'):label(k),head));
  [...down,undefined].forEach((rk,i)=>{
    put(i+1,0,rk===undefined?'Total':label(rk),rk===undefined?head:{});
    columns.forEach((ck,j)=>put(i+1,j+1,formula(rk,ck),num));
  });
  return out;
}
