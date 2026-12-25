/** Data validation and conditional formatting, to and from XLSX. Ranges are positions [r1,c1,r2,c2]. */
import {colName,colIndex} from '../../shared/refs';
export type ValidRule={at:number[],kind:string,values?:string[],min?:number,max?:number,strict?:boolean};
export type CondRule={at:number[],kind:string,v?:string,v2?:string,style?:any,scale?:string[]};
const argb=(c:string)=>({argb:'FF'+c.slice(1).toUpperCase()}),hex=(c:any)=>typeof c?.argb==='string'?'#'+c.argb.slice(-6).toLowerCase():undefined;
const quote=(s:string)=>'"'+s.replace(/"/g,'""')+'"';

/** A condition as an Excel formula written for the top-left cell. null when Excel has no safe equivalent. */
function formula(x:CondRule,cell:string):string|null{
  const v=x.v??'',v2=x.v2??'',n=(s:string)=>s.trim()!==''&&Number.isFinite(Number(s));
  switch(x.kind){
    case'formula':return v.replace(/^=/,'')||null;
    case'empty':return`LEN(${cell})=0`;
    case'notEmpty':return`LEN(${cell})>0`;
    case'contains':return`ISNUMBER(SEARCH(${quote(v.replace(/[~*?]/g,'~$&'))},${cell}))`;
    case'notContains':return`ISERROR(SEARCH(${quote(v.replace(/[~*?]/g,'~$&'))},${cell}))`;
    case'starts':return`LEFT(${cell},${v.length})=${quote(v)}`;
    case'ends':return`RIGHT(${cell},${v.length})=${quote(v)}`;
    case'exactly':return`${cell}=${quote(v)}`;
    case'eq':return`${cell}=${n(v)?v:quote(v)}`;
    case'neq':return`${cell}<>${n(v)?v:quote(v)}`;
    case'gt':case'gte':case'lt':case'lte':return n(v)?`AND(ISNUMBER(${cell}),${cell}${{gt:'>',gte:'>=',lt:'<',lte:'<='}[x.kind]}${v})`:null;
    case'between':return n(v)&&n(v2)?`AND(ISNUMBER(${cell}),${cell}>=${v},${cell}<=${v2})`:null;
    case'notBetween':return n(v)&&n(v2)?`AND(ISNUMBER(${cell}),OR(${cell}<${v},${cell}>${v2}))`:null;
    default:return null;
  }
}
export function writeRules(ws:any,valid:ValidRule[],cond:CondRule[]){
  let budget=50000;
  const done=new Set<string>();
  for(const x of valid){
    let dv:any=null;
    const list=x.kind==='checkbox'?['TRUE','FALSE']:x.kind==='list'?x.values??[]:null;
    // Excel limits a typed list to 255 characters and cannot hold commas inside an entry.
    if(list?.length&&list.every(s=>!s.includes(','))&&list.join(',').length<=253)dv={type:'list',formulae:[quote(list.join(','))]};
    else if(x.kind==='number'&&(x.min!==undefined||x.max!==undefined))dv={type:'decimal',operator:x.min===undefined?'lessThanOrEqual':x.max===undefined?'greaterThanOrEqual':'between',formulae:[x.min,x.max].filter(v=>v!==undefined)};
    if(!dv)continue;
    for(let r=x.at[0];r<=x.at[2]&&budget>0;r++)for(let c=x.at[1];c<=x.at[3]&&budget>0;c++){
      // The first rule covering a cell is the one in force.
      if(done.has(r+','+c))continue;done.add(r+','+c);budget--;
      ws.getCell(r+1,c+1).dataValidation={...dv,allowBlank:true,showErrorMessage:!!x.strict};
    }
  }
  cond.forEach((x,i)=>{
    const top=colName(x.at[1])+(x.at[0]+1),ref=top+':'+colName(x.at[3])+(x.at[2]+1);
    let rule:any;
    if(x.kind==='scale'){if(!x.scale)return;rule={type:'colorScale',cfvo:[{type:'min'},{type:'max'}],color:x.scale.map(argb)}}
    else{
      const f=formula(x,top);if(f===null)return;
      const s=x.style??{};
      rule={type:'expression',formulae:[f],style:{...(s.bg&&{fill:{type:'pattern',pattern:'solid',bgColor:argb(s.bg)}}),font:{bold:s.bold,italic:s.italic,underline:s.underline,strike:s.strike,...(s.color&&{color:argb(s.color)})}}};
    }
    ws.addConditionalFormatting({ref,rules:[{...rule,priority:i+1}]});
  });
}
const range=(ref:string):number[]|null=>{
  const m=/^\$?([A-Z]{1,2})\$?(\d+)(?::\$?([A-Z]{1,2})\$?(\d+))?$/.exec(ref);
  return m?[+m[2]-1,colIndex(m[1]),+(m[4]??m[2])-1,colIndex(m[3]??m[1])]:null;
};
export function readRules(ws:any):{valid:ValidRule[],cond:CondRule[]}{
  // Excel stores validation cell by cell: join runs down each column back into ranges.
  const cells=Object.entries<any>(ws.dataValidations?.model??{}).flatMap(([ref,dv])=>{const at=range(ref);return at?[{at,dv,key:JSON.stringify(dv)}]:[]})
    .sort((a,b)=>a.at[1]-b.at[1]||a.at[0]-b.at[0]);
  const runs:typeof cells=[];
  for(const x of cells){const p=runs[runs.length-1];if(p&&p.key===x.key&&p.at[1]===x.at[1]&&p.at[3]===x.at[3]&&p.at[2]+1===x.at[0])p.at[2]=x.at[2];else runs.push(x)}
  const valid=runs.flatMap(({at,dv}):ValidRule[]=>{
    const strict=!!dv.showErrorMessage,[a,b]=(dv.formulae??[]) as any[];
    if(dv.type==='list'&&typeof a==='string'&&/^".*"$/.test(a)){const values=a.slice(1,-1).split(',');return[{at,strict,...(values.join()==='TRUE,FALSE'?{kind:'checkbox'}:{kind:'list',values:values.slice(0,500)})}]}
    if((dv.type==='decimal'||dv.type==='whole')&&Number.isFinite(Number(a))){
      const op=dv.operator??'between',low=op==='between'||op.startsWith('greaterThan'),high=op==='between'||op.startsWith('lessThan');
      if(low||high)return[{at,strict,kind:'number',...(low&&{min:Number(a)}),...(high&&{max:Number(op==='between'?b:a)})}];
    }
    return[];
  }).slice(0,200);
  const cond:CondRule[]=[];
  for(const block of(ws.conditionalFormattings??[]) as any[])for(const part of String(block.ref).split(' ')){
    const at=range(part);if(!at)continue;
    for(const x of block.rules??[]){
      if(x.type==='colorScale'){const c=(x.color??[]).map(hex).filter(Boolean);if(c.length>1)cond.push({at,kind:'scale',scale:[c[0],c[c.length-1]]});continue}
      if(x.type!=='expression'||!x.formulae?.[0])continue;
      const style:any={},fill=x.style?.fill,font=x.style?.font??{},bg=hex(fill?.bgColor)??hex(fill?.fgColor);
      if(bg)style.bg=bg;if(hex(font.color))style.color=hex(font.color);
      for(const k of['bold','italic','underline','strike'])if(font[k])style[k]=true;
      cond.push({at,kind:'formula',v:('='+x.formulae[0]).slice(0,500),style});
    }
  }
  return{valid,cond:cond.slice(0,100)};
}
