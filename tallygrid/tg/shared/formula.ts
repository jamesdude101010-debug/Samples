/** Formula parser and evaluator. Formulas are parsed to a tree and walked; nothing is ever passed to eval. */
import {colIndex,sheetName,colName as columnName,quoteSheet} from './refs';
import {parseDate,toSerial,fromSerial,formatValue,isoDate,wallClock} from './format';
export {colName} from './refs';
export class Err{constructor(public code:string){}}
export type Val=number|string|boolean;
type Item=Val|Err;
type Mat=Item[][];
type Res=Item|Mat;
export type Area={sheet?:string,r1:number,c1:number,r2:number,c2:number};
type Node=
  |{t:'lit',v:Val}|{t:'err',code:string}|{t:'empty'}
  |{t:'ref',a:Area,single:boolean}|{t:'name',n:string}
  |{t:'call',f:string,args:Node[]}|{t:'bin',o:string,a:Node,b:Node}|{t:'un',o:string,a:Node}
  |{t:'arr',rows:Node[][]};

const TOKEN=/\s+|"(?:[^"]|"")*"|#(?:REF!|DIV\/0!|VALUE!|NAME\?|N\/A|NUM!|ERROR!|CIRC!)|(?:(?:'(?:[^']|'')+'|[A-Za-z_][A-Za-z0-9_.]*)!)?(?:\$?[A-Za-z]{1,2}\$?\d+(?::\$?[A-Za-z]{1,2}(?:\$?\d+)?)?(?![A-Za-z0-9_(])|\$?[A-Za-z]{1,2}:\$?[A-Za-z]{1,2}(?![A-Za-z0-9_(])|\$?\d+:\$?\d+)|\d+(?:\.\d+)?(?:[eE][+-]?\d+)?|[A-Za-z_][A-Za-z0-9_.]*|<>|<=|>=|\S/g;
const REF=/^((?:'(?:[^']|'')+'|[A-Za-z_][A-Za-z0-9_.]*)!)?(?:\$?([A-Za-z]{1,2})\$?(\d+)(?::\$?([A-Za-z]{1,2})(?:\$?(\d+))?)?|\$?([A-Za-z]{1,2}):\$?([A-Za-z]{1,2})|\$?(\d+):\$?(\d+))$/;
function parseRef(tok:string):Node|null{
  const m=REF.exec(tok);if(!m)return null;
  const sheet=m[1]?sheetName(m[1]):undefined;
  let r1=0,c1=0,r2=Infinity,c2=Infinity,single=false;
  if(m[2]){r1=+m[3]-1;c1=colIndex(m[2]);
    if(m[4]){c2=colIndex(m[4]);r2=m[5]?+m[5]-1:Infinity}else{r2=r1;c2=c1;single=true}}
  else if(m[6]){c1=colIndex(m[6]);c2=colIndex(m[7])}
  else{r1=+m[8]-1;r2=+m[9]-1}
  if(r1<0||r2<0||(r1>=200000))return{t:'err',code:'#REF!'};
  return{t:'ref',single,a:{sheet,r1:Math.min(r1,r2),c1:Math.min(c1,c2),r2:Math.max(r1,r2),c2:Math.max(c1,c2)}};
}
const LEVELS=[['=','<>','<','>','<=','>='],['&'],['+','-'],['*','/'],['^']];
export function parse(src:string):Node{
  const t=(src.match(TOKEN)??[]).filter(x=>x.trim()!=='');let i=0,depth=0;
  const fail=()=>new Err('#ERROR!');
  const eat=(x:string)=>{if(t[i++]!==x)throw fail()};
  function expr(l=0):Node{
    if(l===LEVELS.length)return unary();
    let a=expr(l+1);
    while(i<t.length&&LEVELS[l].includes(t[i])){const o=t[i++];a={t:'bin',o,a,b:expr(l+1)}}
    return a;
  }
  function unary():Node{
    if(t[i]==='-'||t[i]==='+'){const o=t[i++];return{t:'un',o,a:unary()}}
    let a=atom();while(t[i]==='%'){i++;a={t:'un',o:'%',a}}return a;
  }
  function atom():Node{
    if(++depth>200)throw fail();
    try{
      const x=t[i++];if(x===undefined)throw fail();
      if(x==='('){const v=expr();eat(')');return v}
      if(x==='{'){const rows:Node[][]=[[]];for(;;){rows[rows.length-1].push(expr());const s=t[i++];if(s===',')continue;if(s===';'){rows.push([]);continue}if(s==='}')return{t:'arr',rows};throw fail()}}
      if(x[0]==='"'&&x.length>1)return{t:'lit',v:x.slice(1,-1).replace(/""/g,'"')};
      if(x[0]==='#'&&x.length>1)return{t:'err',code:x};
      const ref=parseRef(x);if(ref)return ref;
      if(/^\d/.test(x))return{t:'lit',v:Number(x)};
      if(!/^[A-Za-z_]/.test(x))throw fail();
      const up=x.toUpperCase();
      if(t[i]==='('){
        i++;const args:Node[]=[];
        if(t[i]!==')')for(;;){args.push(t[i]===','||t[i]===')'?{t:'empty'}:expr());if(t[i]!==',')break;i++}
        eat(')');return{t:'call',f:up,args};
      }
      if(up==='TRUE'||up==='FALSE')return{t:'lit',v:up==='TRUE'};
      return{t:'name',n:up};
    }finally{depth--}
  }
  const v=expr();if(i<t.length)throw fail();return v;
}
const cache=new Map<string,Node|Err>();
function parsed(src:string):Node{
  let n=cache.get(src);
  if(!n){try{n=parse(src)}catch(e){if(e instanceof RangeError)throw e;n=e instanceof Err?e:new Err('#ERROR!')}if(cache.size>50000)cache.clear();cache.set(src,n)}
  if(n instanceof Err)throw n;return n;
}

/* ---------- coercion ---------- */
const isMat=(v:Res):v is Mat=>Array.isArray(v);
const scalar=(v:Res):Val=>{if(isMat(v)){if(v.length!==1||v[0].length!==1)throw new Err('#VALUE!');v=v[0][0]}if(v instanceof Err)throw v;return v};
const num=(v:Res):number=>{const x=scalar(v);if(typeof x!=='string')return Number(x);if(x.trim()==='')return 0;
  const n=Number(x);if(!Number.isNaN(n))return n;const d=parseDate(x);if(d!==null)return d;throw new Err('#VALUE!')};
const str=(v:Res):string=>{const x=scalar(v);return typeof x==='boolean'?String(x).toUpperCase():typeof x==='number'?String(clean(x)):x};
const bool=(v:Res):boolean=>{const x=scalar(v);if(typeof x==='string'){const u=x.toUpperCase();if(u==='TRUE')return true;if(u==='FALSE')return false}return num(x)!==0};
const clean=(n:number)=>Number(n.toPrecision(15));
const mat=(v:Res):Mat=>isMat(v)?v:[[v]];
const flat=(v:Res):Item[]=>isMat(v)?v.flat():[v];
/** Numbers for aggregates: text and blanks inside ranges are skipped, typed-in text must convert. */
const nums=(args:Res[])=>{const out:number[]=[];for(const a of args)if(isMat(a)){for(const r of a)for(const x of r){if(x instanceof Err)throw x;if(typeof x==='number')out.push(x)}}else if(a!=='')out.push(num(a));return out};
const bools=(args:Res[])=>{const out:boolean[]=[];for(const a of args)if(isMat(a)){for(const x of a.flat()){if(x instanceof Err)throw x;if(x!=='')out.push(bool(x))}}else out.push(bool(a));if(!out.length)throw new Err('#VALUE!');return out};
const cmp=(a:Val,b:Val):number=>{
  if(typeof a===typeof b)return typeof a==='string'?a.toLowerCase().localeCompare((b as string).toLowerCase()):Number(a)-Number(b);
  if(a==='')return cmp(typeof b==='string'?'':typeof b==='boolean'?false:0,b);
  if(b==='')return -cmp(b,a);
  const rank=(x:Val)=>typeof x==='number'?0:typeof x==='string'?1:2;return rank(a)-rank(b);
};
export const compare=cmp;
const same=(a:Item,b:Val)=>!(a instanceof Err)&&typeof a===typeof b&&cmp(a,b)===0;
const wildcard=(p:string)=>{let re='';for(let i=0;i<p.length;i++){const ch=p[i];if(ch==='~'&&i+1<p.length)re+=p[++i].replace(/[.*+?^${}()|[\]\\]/g,'\\$&');else re+=ch==='*'?'[\\s\\S]*':ch==='?'?'[\\s\\S]':ch.replace(/[.*+?^${}()|[\]\\]/g,'\\$&')}return new RegExp('^'+re+'$','i')};
/** COUNTIF-style criterion such as ">=5", "<>done" or "a*". */
function criterion(c:Val):(x:Item)=>boolean{
  if(typeof c!=='string')return x=>same(x,c);
  const m=/^(<>|<=|>=|=|<|>)?([\s\S]*)$/.exec(c)!,op=m[1]??'=',raw=m[2];
  const n=raw.trim()===''?null:Number.isNaN(Number(raw))?parseDate(raw):Number(raw);
  const re=wildcard(raw);
  return x=>{
    if(x instanceof Err)return false;
    if(op==='='||op==='<>'){const hit=raw===''?x==='':n!==null?typeof x==='number'&&x===n:re.test(String(x));return op==='='?hit:!hit}
    let d:number;
    if(n!==null){if(typeof x!=='number')return false;d=x-n}else{if(typeof x!=='string'||x==='')return false;d=cmp(x,raw)}
    return op==='<'?d<0:op==='>'?d>0:op==='<='?d<=0:d>=0;
  };
}
/** Rows matching every (range, criterion) pair. */
function matches(pairs:Res[]):boolean[]{
  if(!pairs.length||pairs.length%2)throw new Err('#N/A');
  let out:boolean[]|undefined;
  for(let i=0;i<pairs.length;i+=2){const cells=flat(pairs[i]),test=criterion(scalar(pairs[i+1]));
    if(out&&out.length!==cells.length)throw new Err('#VALUE!');
    out=cells.map((x,j)=>(out?out[j]:true)&&test(x));}
  return out!;
}
const picked=(range:Res,ok:boolean[])=>{const v=flat(range);if(v.length!==ok.length)throw new Err('#VALUE!');return v.filter((x,i):x is number=>ok[i]&&typeof x==='number')};
const sum=(n:number[])=>n.reduce((a,b)=>a+b,0);
const mean=(n:number[])=>{if(!n.length)throw new Err('#DIV/0!');return sum(n)/n.length};
const variance=(n:number[],sample:boolean)=>{if(n.length<(sample?2:1))throw new Err('#DIV/0!');const m=mean(n);return sum(n.map(x=>(x-m)**2))/(n.length-(sample?1:0))};
const fin=(n:number)=>{if(!Number.isFinite(n))throw new Err('#NUM!');return n};
const places=(n:number,d:number,f:(x:number)=>number)=>{const k=10**Math.trunc(d),x=Number((Math.abs(n)*k).toPrecision(15));return Math.sign(n)*f(x)/k};
const transpose=(m:Mat):Mat=>m[0]?m[0].map((_,c)=>m.map(r=>r[c])):[];
const ymd=(y:number,m:number,d:number)=>toSerial(Date.UTC(y<1900?y+1900:y,m-1,d));
const addMonths=(serial:number,n:number,end:boolean)=>{const d=fromSerial(serial),y=d.getUTCFullYear(),m=d.getUTCMonth()+Math.trunc(n),last=new Date(Date.UTC(y,m+1,0)).getUTCDate();return toSerial(Date.UTC(y,m,end?last:Math.min(d.getUTCDate(),last)))};
const tail=(a:Res[],i:number,d:number)=>a[i]===undefined||a[i]===EMPTY?d:num(a[i]);
const EMPTY='';
let regexAllowed=true;
function regex(pattern:string,flags=''){
  // Refuse the classic catastrophic-backtracking shapes: a quantified group that itself repeats or alternates.
  if(!regexAllowed||pattern.length>200||/\((?:[^()\\]|\\.)*[+*|{](?:[^()\\]|\\.)*\)\s*[+*{]|\)[+*{][^)]*\)[+*{]/.test(pattern))throw new Err('#VALUE!');
  try{return new RegExp(pattern,flags)}catch{throw new Err('#VALUE!')}
}
const short=(s:string)=>{if(s.length>5000)throw new Err('#VALUE!');return s};
/** Position of a lookup value. mode 0 exact (with wildcards), 1 largest <= value, -1 smallest >= value. */
function find(list:Item[],v:Val,mode:number,reverse=false):number{
  let best=-1;
  const test=mode===0&&typeof v==='string'&&/[*?~]/.test(v)?wildcard(v):null;
  for(let k=0;k<list.length;k++){const i=reverse?list.length-1-k:k,x=list[i];
    if(x instanceof Err)continue;
    if(test?typeof x==='string'&&test.test(x):same(x,v))return i;
    if(mode&&x!==''&&typeof x===typeof v&&(mode>0?cmp(x,v)<0&&(best<0||cmp(x,list[best] as Val)>=0):cmp(x,v)>0&&(best<0||cmp(x,list[best] as Val)<0)))best=i;
  }
  return best;
}
const na=()=>new Err('#N/A');

type Fn=(a:Res[])=>Res;
const F:Record<string,Fn>={
  SUM:a=>sum(nums(a)),PRODUCT:a=>nums(a).reduce((x,y)=>x*y,1),AVERAGE:a=>mean(nums(a)),
  MIN:a=>nums(a).reduce((x,y)=>Math.min(x,y),Infinity)===Infinity?0:nums(a).reduce((x,y)=>Math.min(x,y),Infinity),
  MAX:a=>nums(a).reduce((x,y)=>Math.max(x,y),-Infinity)===-Infinity?0:nums(a).reduce((x,y)=>Math.max(x,y),-Infinity),
  COUNT:a=>a.flatMap(flat).filter(x=>typeof x==='number').length,
  COUNTA:a=>a.flatMap(flat).filter(x=>x!=='').length,
  COUNTBLANK:a=>a.flatMap(flat).filter(x=>x==='').length,
  COUNTUNIQUE:a=>new Set(a.flatMap(flat).filter(x=>x!=='').map(x=>typeof x+':'+String(x))).size,
  MEDIAN:a=>{const n=nums(a).sort((x,y)=>x-y);if(!n.length)throw new Err('#NUM!');const h=n.length>>1;return n.length%2?n[h]:(n[h-1]+n[h])/2},
  MODE:a=>{const c=new Map<number,number>();let best=0,out:number|undefined;for(const x of nums(a)){const k=(c.get(x)??0)+1;c.set(x,k);if(k>best){best=k;out=x}}if(best<2)throw na();return out!},
  VAR:a=>variance(nums(a),true),VARP:a=>variance(nums(a),false),STDEV:a=>Math.sqrt(variance(nums(a),true)),STDEVP:a=>Math.sqrt(variance(nums(a),false)),
  LARGE:a=>{const n=nums([a[0]]).sort((x,y)=>y-x),k=num(a[1]);if(k<1||k>n.length)throw new Err('#NUM!');return n[Math.trunc(k)-1]},
  SMALL:a=>{const n=nums([a[0]]).sort((x,y)=>x-y),k=num(a[1]);if(k<1||k>n.length)throw new Err('#NUM!');return n[Math.trunc(k)-1]},
  RANK:a=>{const v=num(a[0]),n=nums([a[1]]),asc=tail(a,2,0)!==0;if(!n.includes(v))throw na();return 1+n.filter(x=>asc?x<v:x>v).length},
  COUNTIF:a=>matches(a).filter(Boolean).length,COUNTIFS:a=>matches(a).filter(Boolean).length,
  SUMIF:a=>sum(picked(a[2]??a[0],matches(a.slice(0,2)))),AVERAGEIF:a=>mean(picked(a[2]??a[0],matches(a.slice(0,2)))),
  SUMIFS:a=>sum(picked(a[0],matches(a.slice(1)))),AVERAGEIFS:a=>mean(picked(a[0],matches(a.slice(1)))),
  MINIFS:a=>{const n=picked(a[0],matches(a.slice(1)));return n.length?n.reduce((x,y)=>Math.min(x,y)):0},
  MAXIFS:a=>{const n=picked(a[0],matches(a.slice(1)));return n.length?n.reduce((x,y)=>Math.max(x,y)):0},
  SUMPRODUCT:a=>{const m=a.map(flat);if(m.some(x=>x.length!==m[0].length))throw new Err('#VALUE!');return sum(m[0].map((_,i)=>m.reduce((p,x)=>{const v=x[i];if(v instanceof Err)throw v;return p*(typeof v==='number'?v:typeof v==='boolean'?+v:0)},1)))},
  SUMSQ:a=>sum(nums(a).map(x=>x*x)),
  ABS:a=>Math.abs(num(a[0])),SIGN:a=>Math.sign(num(a[0])),INT:a=>Math.floor(num(a[0])),
  ROUND:a=>places(num(a[0]),tail(a,1,0),Math.round),ROUNDUP:a=>places(num(a[0]),tail(a,1,0),Math.ceil),ROUNDDOWN:a=>places(num(a[0]),tail(a,1,0),Math.floor),TRUNC:a=>places(num(a[0]),tail(a,1,0),Math.floor),
  CEILING:a=>{const s=tail(a,1,1);return s?clean(Math.ceil(num(a[0])/s)*s):0},FLOOR:a=>{const s=tail(a,1,1);if(!s)throw new Err('#DIV/0!');return clean(Math.floor(num(a[0])/s)*s)},
  MOD:a=>{const x=num(a[0]),y=num(a[1]);if(!y)throw new Err('#DIV/0!');return clean(x-y*Math.floor(x/y))},
  QUOTIENT:a=>{const y=num(a[1]);if(!y)throw new Err('#DIV/0!');return Math.trunc(num(a[0])/y)},
  POWER:a=>fin(num(a[0])**num(a[1])),SQRT:a=>fin(Math.sqrt(num(a[0]))),EXP:a=>fin(Math.exp(num(a[0]))),LN:a=>fin(Math.log(num(a[0]))),LOG10:a=>fin(Math.log10(num(a[0]))),
  LOG:a=>fin(Math.log(num(a[0]))/Math.log(tail(a,1,10))),PI:()=>Math.PI,RAND:()=>Math.random(),
  RANDBETWEEN:a=>{const l=Math.ceil(num(a[0])),h=Math.floor(num(a[1]));if(h<l)throw new Err('#NUM!');return l+Math.floor(Math.random()*(h-l+1))},
  AND:a=>bools(a).every(Boolean),OR:a=>bools(a).some(Boolean),XOR:a=>bools(a).filter(Boolean).length%2===1,NOT:a=>!bool(a[0]),
  NA:()=>{throw na()},
  ISBLANK:a=>scalar(a[0])==='',ISNUMBER:a=>typeof scalar(a[0])==='number',ISTEXT:a=>{const v=scalar(a[0]);return typeof v==='string'&&v!==''},ISLOGICAL:a=>typeof scalar(a[0])==='boolean',
  ISEVEN:a=>Math.trunc(num(a[0]))%2===0,ISODD:a=>Math.abs(Math.trunc(num(a[0]))%2)===1,
  LEN:a=>str(a[0]).length,LEFT:a=>str(a[0]).slice(0,Math.max(0,tail(a,1,1))),RIGHT:a=>{const s=str(a[0]),n=Math.max(0,tail(a,1,1));return n?s.slice(-n):''},
  MID:a=>{const s=num(a[1]),n=num(a[2]);if(s<1||n<0)throw new Err('#VALUE!');return str(a[0]).slice(s-1,s-1+n)},
  UPPER:a=>str(a[0]).toUpperCase(),LOWER:a=>str(a[0]).toLowerCase(),PROPER:a=>str(a[0]).toLowerCase().replace(/(^|[^\p{L}])(\p{L})/gu,(_,p,c)=>p+c.toUpperCase()),
  TRIM:a=>str(a[0]).trim().replace(/ +/g,' '),EXACT:a=>str(a[0])===str(a[1]),
  CONCAT:a=>short(str(a[0])+str(a[1])),CONCATENATE:a=>short(a.flatMap(flat).map(str).join('')),
  TEXTJOIN:a=>short(a.slice(2).flatMap(flat).map(str).filter(s=>s!==''||!bool(a[1])).join(str(a[0]))),
  JOIN:a=>short(a.slice(1).flatMap(flat).map(str).join(str(a[0]))),
  SPLIT:a=>{const s=str(a[0]),d=str(a[1]),each=a[2]===undefined?true:bool(a[2]),skip=a[3]===undefined?true:bool(a[3]);if(!d)throw new Err('#VALUE!');
    const parts=each?s.split(new RegExp('['+d.replace(/[\\\]^-]/g,'\\$&')+']')):s.split(d);
    const out=parts.filter(x=>!skip||x!=='').map(x=>x.trim()!==''&&!Number.isNaN(Number(x))?Number(x):x);return[out.length?out:['']]},
  SUBSTITUTE:a=>{const s=str(a[0]),f=str(a[1]),r=str(a[2]);if(!f)return s;if(a[3]===undefined)return short(s.split(f).join(r));
    let at=-1;for(let k=0;k<num(a[3]);k++){at=s.indexOf(f,at+1);if(at<0)return s}return short(s.slice(0,at)+r+s.slice(at+f.length))},
  REPLACE:a=>{const s=str(a[0]),p=num(a[1])-1;return short(s.slice(0,p)+str(a[3])+s.slice(p+num(a[2])))},
  FIND:a=>{const i=str(a[1]).indexOf(str(a[0]),tail(a,2,1)-1);if(i<0)throw new Err('#VALUE!');return i+1},
  SEARCH:a=>{const i=str(a[1]).toLowerCase().indexOf(str(a[0]).toLowerCase(),tail(a,2,1)-1);if(i<0)throw new Err('#VALUE!');return i+1},
  REPT:a=>{const s=str(a[0]),n=Math.trunc(num(a[1]));if(n<0||s.length*n>5000)throw new Err('#VALUE!');return s.repeat(n)},
  VALUE:a=>num(a[0]),CHAR:a=>{const n=num(a[0]);if(n<1||n>0x10ffff)throw new Err('#VALUE!');return String.fromCodePoint(n)},CODE:a=>{const c=str(a[0]).codePointAt(0);if(c===undefined)throw new Err('#VALUE!');return c},
  TEXT:a=>{const v=num(a[0]),f=str(a[1]);
    if(/[ymd]/i.test(f)&&/^[ymd\-/. ]+$/i.test(f)){const[y,m,d]=isoDate(v).split('-');return f.replace(/yyyy/gi,y).replace(/yy/gi,y.slice(2)).replace(/mm/gi,m).replace(/dd/gi,d)}
    const d=(/\.(0+)/.exec(f)?.[1].length)??0;return f.includes('%')?formatValue(String(v),'percent',d):f.includes(',')?formatValue(String(v),'number',d):v.toFixed(d)},
  REGEXMATCH:a=>regex(str(a[1])).test(short(str(a[0]))),
  REGEXEXTRACT:a=>{const m=regex(str(a[1])).exec(short(str(a[0])));if(!m)throw na();return m.length>2?[m.slice(1).map(x=>x??'')]:m[1]??m[0]},
  REGEXREPLACE:a=>short(short(str(a[0])).replace(regex(str(a[1]),'g'),str(a[2]))),
  TODAY:()=>Math.floor(toSerial(wallClock())),
  NOW:()=>toSerial(wallClock()),
  DATE:a=>ymd(Math.trunc(num(a[0])),Math.trunc(num(a[1])),Math.trunc(num(a[2]))),TIME:a=>(((num(a[0])*3600+num(a[1])*60+num(a[2]))/86400)%1+1)%1,
  DATEVALUE:a=>{const d=parseDate(str(a[0]));if(d===null)throw new Err('#VALUE!');return Math.floor(d)},
  YEAR:a=>fromSerial(num(a[0])).getUTCFullYear(),MONTH:a=>fromSerial(num(a[0])).getUTCMonth()+1,DAY:a=>fromSerial(num(a[0])).getUTCDate(),
  HOUR:a=>fromSerial(num(a[0])).getUTCHours(),MINUTE:a=>fromSerial(num(a[0])).getUTCMinutes(),SECOND:a=>fromSerial(num(a[0])).getUTCSeconds(),
  WEEKDAY:a=>{const d=fromSerial(num(a[0])).getUTCDay(),t=tail(a,1,1);return t===2?(d+6)%7+1:t===3?(d+6)%7:d+1},
  EOMONTH:a=>addMonths(num(a[0]),num(a[1]),true),EDATE:a=>addMonths(num(a[0]),num(a[1]),false),
  DAYS:a=>Math.floor(num(a[0]))-Math.floor(num(a[1])),
  DATEDIF:a=>{const s=Math.floor(num(a[0])),e=Math.floor(num(a[1])),u=str(a[2]).toUpperCase();if(e<s)throw new Err('#NUM!');if(u==='D')return e-s;
    const x=fromSerial(s),y=fromSerial(e),m=(y.getUTCFullYear()-x.getUTCFullYear())*12+y.getUTCMonth()-x.getUTCMonth()-(y.getUTCDate()<x.getUTCDate()?1:0);
    if(u==='M')return m;if(u==='Y')return Math.floor(m/12);throw new Err('#NUM!')},
  NETWORKDAYS:a=>{let s=Math.floor(num(a[0])),e=Math.floor(num(a[1])),sign=1;if(s>e){[s,e]=[e,s];sign=-1}if(e-s>100000)throw new Err('#NUM!');
    const off=new Set(a[2]===undefined?[]:nums([a[2]]).map(Math.floor));let n=0;for(let d=s;d<=e;d++){const w=fromSerial(d).getUTCDay();if(w&&w<6&&!off.has(d))n++}return n*sign},
  VLOOKUP:a=>{const m=mat(a[1]),i=num(a[2]),sorted=a[3]===undefined?true:bool(a[3]);if(i<1||i>(m[0]?.length??0))throw new Err('#VALUE!');
    const r=find(m.map(x=>x[0]),scalar(a[0]),sorted?1:0);if(r<0)throw na();return m[r][i-1]},
  HLOOKUP:a=>{const m=mat(a[1]),i=num(a[2]),sorted=a[3]===undefined?true:bool(a[3]);if(i<1||i>m.length)throw new Err('#VALUE!');
    const c=find(m[0]??[],scalar(a[0]),sorted?1:0);if(c<0)throw na();return m[i-1][c]},
  XLOOKUP:a=>{const keys=mat(a[1]),vals=mat(a[2]),across=keys.length===1&&keys[0].length>1;
    const mode=tail(a,4,0),i=find(keys.flat(),scalar(a[0]),mode===-1?1:mode===1?-1:0,tail(a,5,1)===-1);
    if(i<0){if(a[3]!==undefined&&a[3]!==EMPTY)return a[3];throw na()}
    if(across){if((vals[0]?.length??0)!==keys[0].length)throw new Err('#VALUE!');return vals.length===1?vals[0][i]:vals.map(r=>[r[i]])}
    if(vals.length!==keys.length)throw new Err('#VALUE!');return vals[i].length===1?vals[i][0]:[vals[i]]},
  MATCH:a=>{const m=mat(a[1]),i=find(m.flat(),scalar(a[0]),Math.sign(tail(a,2,1)));if(i<0)throw na();return i+1},
  INDEX:a=>{const m=mat(a[0]);let r=tail(a,1,0),c=tail(a,2,0);if(m.length===1&&a[2]===undefined){c=r;r=1}
    if(r<0||c<0||r>m.length||c>(m[0]?.length??0))throw new Err('#REF!');
    if(r&&c)return m[r-1][c-1];if(r)return m[r-1].length===1?m[r-1][0]:[m[r-1]];if(c)return m.length===1?m[0][c-1]:m.map(x=>[x[c-1]]);return m},
  ROWS:a=>mat(a[0]).length,COLUMNS:a=>mat(a[0])[0]?.length??0,
  TRANSPOSE:a=>transpose(mat(a[0])),
  FILTER:a=>{const m=mat(a[0]),conds=a.slice(1).map(mat);
    const across=conds[0]?.length===1&&conds[0][0].length===(m[0]?.length??0)&&m.length!==1,src=across?transpose(m):m;
    const flags=conds.map(c=>c.flat());if(flags.some(f=>f.length!==src.length))throw new Err('#VALUE!');
    const out=src.filter((_,i)=>flags.every(f=>f[i]!==''&&bool(f[i])));if(!out.length)throw na();return across?transpose(out):out},
  SORT:a=>{const m=mat(a[0]);const keys:{v:Item[],asc:boolean}[]=[];
    for(let i=1;i<a.length;i+=2){const k=a[i];keys.push({v:isMat(k)&&k.length===m.length&&k.length>1?k.map(r=>r[0]):(()=>{const c=num(k);if(c<1||c>(m[0]?.length??0))throw new Err('#VALUE!');return m.map(r=>r[c-1])})(),asc:a[i+1]===undefined?true:bool(a[i+1])})}
    if(!keys.length)keys.push({v:m.map(r=>r[0]),asc:true});
    return m.map((_,i)=>i).sort((x,y)=>{for(const k of keys){const p=k.v[x],q=k.v[y];if(p instanceof Err||q instanceof Err)continue;
      if(p===''||q===''){if(p!==q)return p===''?1:-1;continue}const d=cmp(p,q);if(d)return k.asc?d:-d}return x-y}).map(i=>m[i])},
  UNIQUE:a=>{const seen=new Set<string>();return mat(a[0]).filter(r=>{const k=JSON.stringify(r.map(x=>x instanceof Err?x.code:typeof x==='string'?x.toLowerCase():x));return seen.has(k)?false:!!seen.add(k)})},
  SEQUENCE:a=>{const r=Math.trunc(num(a[0])),c=Math.trunc(tail(a,1,1)),s=tail(a,2,1),d=tail(a,3,1);if(r<1||c<1||r*c>50000)throw new Err('#VALUE!');return Array.from({length:r},(_,i)=>Array.from({length:c},(_,j)=>s+d*(i*c+j)))},
};

/* ---------- further Google Sheets functions ---------- */
/** Registers a function with its argument count checked. */
const def=(name:string,min:number,max:number,fn:Fn)=>{F[name]=a=>{if(a.length<min||a.length>max)throw new Err('#N/A');return fn(a)}};
const bad=()=>new Err('#NUM!');
const whole=(v:Res,min=0)=>{const n=Math.trunc(num(v));if(n<min)throw bad();return n};
const sorted=(v:Res)=>{const n=nums([v]).sort((x,y)=>x-y);if(!n.length)throw bad();return n};
const percentile=(v:Res,k:number)=>{const n=sorted(v);if(k<0||k>1)throw bad();const at=k*(n.length-1),i=Math.floor(at);return n[i]+(at-i)*((n[i+1]??n[i])-n[i])};
/** Number pairs from two ranges of the same size; a pair with a non-number is skipped. */
const pairs=(ys:Res,xs:Res)=>{const y=flat(ys),x=flat(xs);if(y.length!==x.length)throw na();const out:[number,number][]=[];for(let i=0;i<x.length;i++){const a=x[i],b=y[i];if(a instanceof Err)throw a;if(b instanceof Err)throw b;if(typeof a==='number'&&typeof b==='number')out.push([a,b])}if(out.length<2)throw new Err('#DIV/0!');return out};
const regress=(ys:Res,xs:Res)=>{const p=pairs(ys,xs),mx=mean(p.map(v=>v[0])),my=mean(p.map(v=>v[1]));let xx=0,yy=0,xy=0;for(const[x,y]of p){xx+=(x-mx)**2;yy+=(y-my)**2;xy+=(x-mx)*(y-my)}if(!xx)throw new Err('#DIV/0!');return{mx,my,xx,yy,xy}};
const divide=(a:number,b:number)=>{if(!b)throw new Err('#DIV/0!');return a/b};
const gcd=(a:number,b:number):number=>b?gcd(b,a%b):a;
const choose=(n:number,k:number)=>{if(k>n)throw bad();let out=1;for(let i=1;i<=Math.min(k,n-k);i++){out=out*(n-i+1)/i;if(!Number.isFinite(out))throw bad()}return Math.round(out)};
/* Money: outgoing amounts are negative, as in Google Sheets. */
const future=(r:number,n:number,pmt:number,pv:number,type:number)=>r?-(pv*(1+r)**n+pmt*(1+r*type)*((1+r)**n-1)/r):-(pv+pmt*n);
const payment=(r:number,n:number,pv:number,fv:number,type:number)=>{if(!n)throw bad();return r?-(r*(pv*(1+r)**n+fv))/((1+r*type)*((1+r)**n-1)):-(pv+fv)/n};
const interest=(a:Res[])=>{const r=num(a[0]),per=num(a[1]),n=num(a[2]),pv=num(a[3]),type=tail(a,5,0)?1:0;if(per<1||per>n)throw bad();
  const pmt=payment(r,n,pv,tail(a,4,0),type);return{pmt,part:type?(per<2?0:(future(r,per-2,pmt,pv,1)-pmt)*r):future(r,per-1,pmt,pv,0)*r}};
function root(f:(x:number)=>number,guess:number){
  let x=guess;
  for(let i=0;i<100;i++){
    const y=f(x);if(Math.abs(y)<1e-9)return x;
    let next=x-y/((f(x+1e-7)-y)/1e-7);
    if(!Number.isFinite(next))break;
    if(next<=-1)next=(x-1)/2;
    if(Math.abs(next-x)<1e-11)return next;
    x=next;
  }
  throw bad();
}
const column=(v:Item[]):Mat=>{if(!v.length)throw na();return v.map(x=>[x])};
const pad=(m:Mat,width:number):Mat=>m.map(r=>Array.from({length:width},(_,i)=>i<r.length?r[i]:new Err('#N/A')));
const stack=(a:Res[]):Mat=>{const all=a.map(mat),width=Math.max(...all.map(m=>m[0]?.length??0));return all.flatMap(m=>pad(m,width))};
const chosen=(a:Res[],size:number)=>a.slice(1).flatMap(flat).map(v=>{const i=Math.trunc(num(v)),at=i<0?size+i:i-1;if(!i||at<0||at>=size)throw new Err('#VALUE!');return at});
const day=(v:Res)=>Math.floor(num(v));
const many=255;

for(const[name,f]of Object.entries({SIN:Math.sin,COS:Math.cos,TAN:Math.tan,ASIN:Math.asin,ACOS:Math.acos,ATAN:Math.atan,SINH:Math.sinh,COSH:Math.cosh,TANH:Math.tanh}))def(name,1,1,a=>fin(f(num(a[0]))));
def('ATAN2',2,2,a=>{const x=num(a[0]),y=num(a[1]);if(!x&&!y)throw new Err('#DIV/0!');return Math.atan2(y,x)});
def('RADIANS',1,1,a=>num(a[0])*Math.PI/180);def('DEGREES',1,1,a=>num(a[0])*180/Math.PI);def('SQRTPI',1,1,a=>fin(Math.sqrt(num(a[0])*Math.PI)));
def('FACT',1,1,a=>{const n=whole(a[0]);if(n>170)throw bad();let out=1;for(let i=2;i<=n;i++)out*=i;return out});
def('COMBIN',2,2,a=>choose(whole(a[0]),whole(a[1])));
def('PERMUT',2,2,a=>{const n=whole(a[0]),k=whole(a[1]);if(k>n)throw bad();let out=1;for(let i=0;i<k;i++){out*=n-i;if(!Number.isFinite(out))throw bad()}return out});
def('GCD',1,many,a=>nums(a).reduce((x,y)=>{if(y<0)throw bad();return gcd(x,Math.trunc(y))},0));
def('LCM',1,many,a=>nums(a).reduce((x,y)=>{if(y<0)throw bad();const n=Math.trunc(y);return n&&x?x/gcd(x,n)*n:0},1));
def('MROUND',2,2,a=>{const v=num(a[0]),m=num(a[1]);if(v*m<0)throw bad();return m?clean(Math.round(v/m)*m):0});
def('EVEN',1,1,a=>{const x=num(a[0]);return Math.sign(x)*Math.ceil(Math.abs(x)/2)*2});
def('ODD',1,1,a=>{const x=num(a[0]);return(x<0?-1:1)*(Math.ceil((Math.abs(x)+1)/2)*2-1)});

def('GEOMEAN',1,many,a=>{const n=nums(a);if(!n.length||n.some(x=>x<=0))throw bad();return Math.exp(mean(n.map(Math.log)))});
def('HARMEAN',1,many,a=>{const n=nums(a);if(!n.length||n.some(x=>x<=0))throw bad();return n.length/sum(n.map(x=>1/x))});
def('PERCENTILE',2,2,a=>percentile(a[0],num(a[1])));
def('QUARTILE',2,2,a=>{const q=whole(a[1]);if(q>4)throw bad();return percentile(a[0],q/4)});
def('AVEDEV',1,many,a=>{const n=nums(a),m=mean(n);return mean(n.map(x=>Math.abs(x-m)))});
def('DEVSQ',1,many,a=>{const n=nums(a),m=mean(n);return sum(n.map(x=>(x-m)**2))});
def('CORREL',2,2,a=>{const{xx,yy,xy}=regress(a[0],a[1]);return divide(xy,Math.sqrt(xx*yy))});
def('RSQ',2,2,a=>{const{xx,yy,xy}=regress(a[0],a[1]);return divide(xy*xy,xx*yy)});
def('SLOPE',2,2,a=>{const{xx,xy}=regress(a[0],a[1]);return xy/xx});
def('INTERCEPT',2,2,a=>{const{mx,my,xx,xy}=regress(a[0],a[1]);return my-xy/xx*mx});
def('FORECAST',3,3,a=>{const{mx,my,xx,xy}=regress(a[1],a[2]);return my+xy/xx*(num(a[0])-mx)});
def('AVERAGE.WEIGHTED',2,many,a=>{if(a.length%2)throw na();let top=0,weight=0;for(let i=0;i<a.length;i+=2){const v=flat(a[i]),w=flat(a[i+1]);if(v.length!==w.length)throw new Err('#VALUE!');v.forEach((x,j)=>{const k=w[j];if(x instanceof Err)throw x;if(k instanceof Err)throw k;if(typeof x==='number'&&typeof k==='number'){if(k<0)throw bad();top+=x*k;weight+=k}})}return divide(top,weight)});
def('COUNTUNIQUEIFS',3,many,a=>{const ok=matches(a.slice(1)),v=flat(a[0]);if(v.length!==ok.length)throw new Err('#VALUE!');return new Set(v.filter((x,i)=>ok[i]&&x!=='').map(x=>typeof x+':'+String(x))).size});
for(const[alias,name]of[['STDEV.S','STDEV'],['STDEV.P','STDEVP'],['VAR.S','VAR'],['VAR.P','VARP'],['MODE.SNGL','MODE']])F[alias]=F[name];

def('PMT',3,5,a=>payment(num(a[0]),num(a[1]),num(a[2]),tail(a,3,0),tail(a,4,0)?1:0));
def('FV',3,5,a=>future(num(a[0]),num(a[1]),num(a[2]),tail(a,3,0),tail(a,4,0)?1:0));
def('PV',3,5,a=>{const r=num(a[0]),n=num(a[1]),pmt=num(a[2]),fv=tail(a,3,0),type=tail(a,4,0)?1:0;return r?-(fv+pmt*(1+r*type)*((1+r)**n-1)/r)/(1+r)**n:-(fv+pmt*n)});
def('NPER',3,5,a=>{const r=num(a[0]),pmt=num(a[1]),pv=num(a[2]),fv=tail(a,3,0),type=tail(a,4,0)?1:0;if(!r)return divide(-(pv+fv),pmt);const k=pmt*(1+r*type);return fin(Math.log((k-fv*r)/(k+pv*r))/Math.log(1+r))});
def('RATE',3,6,a=>{const n=num(a[0]),pmt=num(a[1]),pv=num(a[2]),fv=tail(a,3,0),type=tail(a,4,0)?1:0;return root(r=>r?pv*(1+r)**n+pmt*(1+r*type)*((1+r)**n-1)/r+fv:pv+pmt*n+fv,tail(a,5,0.1))});
def('IPMT',4,6,a=>interest(a).part);
def('PPMT',4,6,a=>{const{pmt,part}=interest(a);return pmt-part});
def('NPV',2,many,a=>{const r=num(a[0]);return fin(nums(a.slice(1)).reduce((t,v,i)=>t+v/(1+r)**(i+1),0))});
def('IRR',1,2,a=>{const n=nums([a[0]]);if(!n.some(x=>x>0)||!n.some(x=>x<0))throw bad();return root(r=>n.reduce((t,v,i)=>t+v/(1+r)**i,0),tail(a,1,0.1))});

def('TRUE',0,0,()=>true);def('FALSE',0,0,()=>false);
def('N',1,1,a=>{const v=scalar(a[0]);return typeof v==='string'?0:Number(v)});
def('T',1,1,a=>{const v=scalar(a[0]);return typeof v==='string'?v:''});
def('TYPE',1,1,a=>{if(isMat(a[0])&&(a[0].length>1||a[0][0].length>1))return 64;const v=scalar(a[0]);return typeof v==='number'?1:typeof v==='string'?2:4});
def('ISNONTEXT',1,1,a=>{const v=scalar(a[0]);return typeof v!=='string'||v===''});
def('ISEMAIL',1,1,a=>/^[^\s@]+@[^\s@.]+(\.[^\s@.]+)+$/.test(str(a[0])));
def('ISURL',1,1,a=>/^(https?:\/\/)?[^\s\/.]+(\.[^\s\/.]+)+(\/\S*)?$/i.test(str(a[0])));
def('CLEAN',1,1,a=>str(a[0]).replace(/[\x00-\x1f]/g,''));
def('ENCODEURL',1,1,a=>short(encodeURIComponent(str(a[0]))));
F.UNICHAR=F.CHAR;F.UNICODE=F.CODE;
const fixed=(n:number,d:number,commas:boolean)=>{if(d>20)throw bad();return places(n,d,Math.round).toLocaleString('en-US',{minimumFractionDigits:Math.max(0,d),maximumFractionDigits:Math.max(0,d),useGrouping:commas})};
def('FIXED',1,3,a=>fixed(num(a[0]),Math.trunc(tail(a,1,2)),!(a[2]!==undefined&&bool(a[2]))));
def('DOLLAR',1,2,a=>{const n=num(a[0]);return(n<0?'-$':'$')+fixed(Math.abs(n),Math.trunc(tail(a,1,2)),true)});
def('ROMAN',1,1,a=>{let n=whole(a[0],1);if(n>3999)throw new Err('#VALUE!');let out='';for(const[v,s]of[[1000,'M'],[900,'CM'],[500,'D'],[400,'CD'],[100,'C'],[90,'XC'],[50,'L'],[40,'XL'],[10,'X'],[9,'IX'],[5,'V'],[4,'IV'],[1,'I']]as const)while(n>=v){out+=s;n-=v}return out});
def('BASE',2,3,a=>{const n=whole(a[0]),b=whole(a[1],2),len=Math.trunc(tail(a,2,0));if(b>36||len>255)throw bad();return n.toString(b).toUpperCase().padStart(len,'0')});
def('DECIMAL',2,2,a=>{const s=str(a[0]).trim().toLowerCase(),b=whole(a[1],2);if(b>36)throw bad();let out=0;for(const ch of s){const d=parseInt(ch,b);if(Number.isNaN(d))throw bad();out=out*b+d}return out});

def('ADDRESS',2,5,a=>{const r=whole(a[0],1),c=whole(a[1],1),kind=Math.trunc(tail(a,2,1));if(a[3]!==undefined&&a[3]!==EMPTY&&!bool(a[3]))throw new Err('#VALUE!');if(kind<1||kind>4||c>18278)throw new Err('#VALUE!');
  const sheet=a[4]===undefined?'':str(a[4]);return(sheet?quoteSheet(sheet)+'!':'')+(kind===1||kind===3?'$':'')+columnName(c-1)+(kind<3?'$':'')+r});
def('LOOKUP',2,3,a=>{const m=mat(a[1]),key=scalar(a[0]),across=(m[0]?.length??0)>m.length;
  if(a[2]!==undefined){const i=find(m.flat(),key,1),out=flat(a[2]);if(i<0||i>=out.length)throw na();return out[i]}
  const i=find(across?m[0]:m.map(r=>r[0]),key,1);if(i<0)throw na();return across?m[m.length-1][i]:m[i][m[i].length-1]});

def('WORKDAY',2,3,a=>{let d=day(a[0]),left=Math.trunc(num(a[1]));if(Math.abs(left)>100000)throw bad();const off=new Set(a[2]===undefined?[]:nums([a[2]]).map(Math.floor)),step=Math.sign(left);
  while(left){d+=step;const w=fromSerial(d).getUTCDay();if(w&&w<6&&!off.has(d))left-=step}return d});
def('WEEKNUM',1,2,a=>{const d=day(a[0]),type=Math.trunc(tail(a,1,1));if(type!==1&&type!==2)throw bad();const jan=day(ymd(fromSerial(d).getUTCFullYear(),1,1));return Math.floor((d-jan+(fromSerial(jan).getUTCDay()-(type-1)+7)%7)/7)+1});
def('ISOWEEKNUM',1,1,a=>{const d=day(a[0]),thursday=d-(fromSerial(d).getUTCDay()+6)%7+3;return Math.floor((thursday-day(ymd(fromSerial(thursday).getUTCFullYear(),1,1)))/7)+1});
def('YEARFRAC',2,3,a=>{let s=day(a[0]),e=day(a[1]);const basis=Math.trunc(tail(a,2,0));if(s>e)[s,e]=[e,s];
  if(basis===2)return(e-s)/360;if(basis===3)return(e-s)/365;if(basis!==0&&basis!==4)throw bad();
  const x=fromSerial(s),y=fromSerial(e),d1=Math.min(30,x.getUTCDate()),d2=basis===4||d1===30?Math.min(30,y.getUTCDate()):y.getUTCDate();
  return((y.getUTCFullYear()-x.getUTCFullYear())*360+(y.getUTCMonth()-x.getUTCMonth())*30+d2-d1)/360});

def('FLATTEN',1,many,a=>column(a.flatMap(flat)));
def('TOCOL',1,1,a=>column(flat(a[0])));
def('TOROW',1,1,a=>[flat(a[0])]);
def('VSTACK',1,many,a=>stack(a));
def('HSTACK',1,many,a=>transpose(stack(a.map(x=>transpose(mat(x))))));
def('CHOOSECOLS',2,many,a=>{const m=mat(a[0]),cols=chosen(a,m[0]?.length??0);return m.map(r=>cols.map(i=>r[i]))});
def('CHOOSEROWS',2,many,a=>{const m=mat(a[0]);return chosen(a,m.length).map(i=>m[i])});
def('ARRAY_CONSTRAIN',3,3,a=>{const h=whole(a[1],1),w=whole(a[2],1);return mat(a[0]).slice(0,h).map(r=>r.slice(0,w))});
def('MMULT',2,2,a=>{const x=mat(a[0]),y=mat(a[1]);if((x[0]?.length??0)!==y.length)throw new Err('#VALUE!');if(x.length*(y[0]?.length??0)*y.length>5e6)throw new Err('#REF!');
  const n=(v:Item)=>{if(v instanceof Err)throw v;if(typeof v!=='number')throw new Err('#VALUE!');return v};
  return x.map(r=>y[0].map((_,j)=>r.reduce<number>((t,v,k)=>t+n(v)*n(y[k][j]),0)))});

const LAZY=['IF','IFS','IFERROR','IFNA','SWITCH','CHOOSE','ARRAYFORMULA','ISERROR','ISERR','ISNA','ROW','COLUMN'];
export const FUNCTION_NAMES=[...Object.keys(F),...LAZY].sort();
const SPILLS=/\b(FILTER|SORT|UNIQUE|TRANSPOSE|SPLIT|ARRAYFORMULA|SEQUENCE|REGEXEXTRACT|INDEX|XLOOKUP|LOOKUP|FLATTEN|TOCOL|TOROW|VSTACK|HSTACK|CHOOSECOLS|CHOOSEROWS|ARRAY_CONSTRAIN|MMULT)\s*\(|^=\s*\{|^=[^(]*:/i;
const DATE_FNS:Record<string,'date'|'datetime'|'time'>={TODAY:'date',DATE:'date',EOMONTH:'date',EDATE:'date',DATEVALUE:'date',NOW:'datetime',TIME:'time',WORKDAY:'date'};

export type Book={
  /** Raw input of a cell; `sheet` undefined means the sheet being shown. */
  input:(row:number,col:number,sheet?:string)=>string,
  /** Last used [row,col] of a sheet, or null if the sheet does not exist. Bounds whole-column references. */
  used?:(sheet?:string)=>[number,number]|null,
  names?:Record<string,Area>,
  /** Cells on the shown sheet whose formulas may spill. */
  anchors?:[number,number][],
  regex?:boolean,
  /** Name of the shown sheet, so that Name!A1 and A1 are one cell. */
  current?:string,
};
export const mayspill=(input:string)=>input.startsWith('=')&&SPILLS.test(input);

/** Returns a memoised cell reader. Build a new one whenever cells change. */
export function evaluator(source:Book|Book['input'],opts:Omit<Book,'input'>={}){
  const book:Book=typeof source==='function'?{input:source,...opts}:source;
  const memo=new Map<string,Item>(),busy=new Set<string>(),spill=new Map<string,Item>(),kinds=new Map<string,string>(),done=new Set<string>();
  const key=(r:number,c:number,s?:string)=>(s?.toLowerCase()??'')+'\0'+r+','+c;
  const used=(s?:string):[number,number]=>{const u=book.used?book.used(s):[999,25] as [number,number];if(!u)throw new Err('#REF!');return u};
  let spilling=false,ctx:string|undefined;
  const norm=(s?:string)=>s!==undefined&&s.toLowerCase()===book.current?.toLowerCase()?undefined:s;
  function cell(r:number,c:number,sheet?:string):Item{
    sheet=norm(sheet);
    const k=key(r,c,sheet);
    let v=memo.get(k);
    if(v!==undefined)return v;
    if(busy.has(k))return new Err('#CIRC!');
    if(sheet!==undefined&&book.used&&!book.used(sheet))return new Err('#REF!');
    const s=book.input(r,c,sheet);
    if(s===''&&sheet===undefined&&book.anchors?.length){spillAll();const x=spill.get(k);if(x!==undefined)return x}
    busy.add(k);
    const outer=ctx;ctx=sheet;
    try{
      if(s.startsWith('=')){
        const node=parsed(s.slice(1)),res=run(node,false);
        if(node.t==='call'&&DATE_FNS[node.f])kinds.set(k,DATE_FNS[node.f]);
        if(isMat(res)){
          const h=res.length,w=res[0]?.length??0;
          if(!h||!w)v=new Err('#REF!');
          else if(h*w>50000)v=new Err('#REF!');
          else{
            v=res[0][0];
            for(let i=0;i<h;i++)for(let j=0;j<w;j++)if((i||j)&&(book.input(r+i,c+j,sheet)!==''||spill.has(key(r+i,c+j,sheet))))v=new Err('#REF!');
            if(!(v instanceof Err&&v.code==='#REF!'))for(let i=0;i<h;i++)for(let j=0;j<w;j++)if(i||j){spill.set(key(r+i,c+j,sheet),res[i][j]);memo.delete(key(r+i,c+j,sheet))}
          }
        }else v=res;
      }else v=literal(s,k);
    }catch(e){
      if(e instanceof RangeError){busy.delete(k);ctx=outer;throw e}
      v=e instanceof Err?e:new Err('#ERROR!');
    }
    ctx=outer;busy.delete(k);memo.set(k,v);
    return v;
  }
  function literal(s:string,k:string):Val{
    if(s==='')return'';
    if(s[0]==="'")return s.slice(1);
    const t=s.trim();if(t==='')return s;
    if(!Number.isNaN(Number(t)))return Number(t);
    if(/^-?\d+(\.\d+)?%$/.test(t)){kinds.set(k,'percent');return Number(t.slice(0,-1))/100}
    const u=t.toUpperCase();if(u==='TRUE'||u==='FALSE')return u==='TRUE';
    const d=parseDate(t);if(d!==null){kinds.set(k,d%1?'datetime':'date');return d}
    // A time of day with seconds, as written by "Insert current time".
    const h=/^([01]?\d|2[0-3]):([0-5]\d):([0-5]\d)$/.exec(t);if(h){kinds.set(k,'time');return(+h[1]*3600+ +h[2]*60+ +h[3])/86400}
    return s;
  }
  function spillAll(){
    if(spilling)return;spilling=true;
    for(const[r,c]of book.anchors!){const k=key(r,c);if(!done.has(k)){done.add(k);if(!busy.has(k))cell(r,c)}}
    spilling=false;
  }
  function area(a:Area):Mat{
    const sheet=norm(a.sheet??ctx),[maxR,maxC]=used(sheet);
    const r2=a.r2===Infinity?Math.max(maxR,a.r1):a.r2,c2=a.c2===Infinity?Math.max(maxC,a.c1):a.c2;
    if((r2-a.r1+1)*(c2-a.c1+1)>500000)throw new Err('#REF!');
    const out:Mat=[];
    for(let r=a.r1;r<=r2;r++){const row:Item[]=[];for(let c=a.c1;c<=c2;c++)row.push(cell(r,c,sheet));out.push(row)}
    return out;
  }
  function run(n:Node,arrays:boolean):Res{
    switch(n.t){
      case'lit':return n.v;
      case'empty':return EMPTY;
      case'err':throw new Err(n.code);
      case'ref':return n.single?cell(n.a.r1,n.a.c1,n.a.sheet??ctx):area(n.a);
      case'name':{const a=book.names?.[n.n];if(!a)throw new Err('#NAME?');return a.r1===a.r2&&a.c1===a.c2?cell(a.r1,a.c1,a.sheet??ctx):area(a)}
      case'arr':{const out:Mat=[];for(const row of n.rows){const parts=row.map(x=>mat(run(x,arrays)));if(parts.some(p=>p.length!==parts[0].length))throw new Err('#VALUE!');for(let i=0;i<parts[0].length;i++)out.push(parts.flatMap(p=>p[i]))}
        if(out.some(r=>r.length!==out[0].length))throw new Err('#VALUE!');return out}
      case'un':return lift(arrays,[run(n.a,arrays)],([x])=>n.o==='-'?-num(x):n.o==='%'?num(x)/100:num(x));
      case'bin':return lift(arrays,[run(n.a,arrays),run(n.b,arrays)],([a,b])=>{
        const o=n.o;
        if(o==='&')return short(str(a)+str(b));
        if(o==='='||o==='<>'||o==='<'||o==='>'||o==='<='||o==='>='){const d=cmp(scalar(a),scalar(b));return o==='='?d===0:o==='<>'?d!==0:o==='<'?d<0:o==='>'?d>0:o==='<='?d<=0:d>=0}
        const x=num(a),y=num(b);if(o==='/'&&y===0)throw new Err('#DIV/0!');
        return fin(o==='+'?x+y:o==='-'?x-y:o==='*'?x*y:o==='/'?x/y:x**y);
      });
      case'call':return call(n,arrays);
    }
  }
  /** Apply a scalar operation, element by element over arrays inside ARRAYFORMULA and array functions. */
  function lift(arrays:boolean,args:Res[],f:(a:Item[])=>Val):Res{
    if(!args.some(a=>isMat(a)&&(a.length>1||a[0].length>1)))return f(args.map(scalar));
    if(!arrays)throw new Err('#VALUE!');
    const ms=args.map(mat),h=Math.max(...ms.map(m=>m.length)),w=Math.max(...ms.map(m=>m[0].length));
    return Array.from({length:h},(_,i)=>Array.from({length:w},(_,j)=>{try{return f(ms.map(m=>{const row=m.length===1?m[0]:m[i];const v=row?.[row.length===1?0:j];if(v===undefined)throw na();if(v instanceof Err)throw v;return v}))}catch(e){return e instanceof Err?e:new Err('#ERROR!')}}));
  }
  function attempt(n:Node,arrays:boolean):Res{try{const v=run(n,arrays);if(v instanceof Err)return v;return v}catch(e){if(e instanceof Err)return e;throw e}}
  function call(n:Extract<Node,{t:'call'}>,arrays:boolean):Res{
    const{f,args}=n,need=(lo:number,hi=lo)=>{if(args.length<lo||args.length>hi)throw new Err('#N/A')};
    switch(f){
      case'IF':{need(2,3);const c=run(args[0],arrays);
        if(isMat(c)&&arrays){const a=run(args[1],true),b=args[2]?run(args[2],true):false;return lift(true,[c,a,b],([c,a,b])=>(bool(c)?a:b) as Val)}
        return bool(c)?run(args[1],arrays):args[2]?run(args[2],arrays):false}
      case'IFS':{if(args.length%2)throw new Err('#N/A');for(let i=0;i<args.length;i+=2)if(bool(run(args[i],arrays)))return run(args[i+1],arrays);throw na()}
      case'IFERROR':case'IFNA':{need(1,2);const v=attempt(args[0],arrays);
        if(v instanceof Err&&(f==='IFERROR'||v.code==='#N/A')){if(v.code==='#CIRC!')throw v;return args[1]?run(args[1],arrays):EMPTY}return v}
      case'ISERROR':case'ISERR':case'ISNA':{need(1);let v=attempt(args[0],arrays);if(isMat(v))v=v[0][0];return v instanceof Err&&(f==='ISERROR'||(f==='ISNA')===(v.code==='#N/A'))}
      case'SWITCH':{const v=scalar(run(args[0],arrays));let i=1;for(;i+1<args.length;i+=2)if(cmp(v,scalar(run(args[i],arrays)))===0)return run(args[i+1],arrays);if(i<args.length)return run(args[i],arrays);throw na()}
      case'CHOOSE':{const i=Math.trunc(num(run(args[0],arrays)));if(i<1||i>=args.length)throw new Err('#VALUE!');return run(args[i],arrays)}
      case'ARRAYFORMULA':need(1);return run(args[0],true);
      case'ROW':case'COLUMN':{const a=args[0];if(a?.t!=='ref')throw new Err('#VALUE!');return(f==='ROW'?a.a.r1:a.a.c1)+1}
    }
    if(!Object.hasOwn(F,f))throw new Err('#NAME?');
    if(!args.length&&!['PI','RAND','TODAY','NOW','NA','TRUE','FALSE'].includes(f))throw new Err('#N/A');
    const inner=arrays||f==='FILTER'||f==='SORT'||f==='SUMPRODUCT';
    regexAllowed=book.regex!==false;
    const out=F[f](args.map(a=>run(a,inner)));
    if(typeof out==='number'&&!Number.isFinite(out))throw new Err('#NUM!');
    return out;
  }
  /** Evaluate precedents bottom-up without recursion, for dependency chains too deep for the call stack. */
  function prime(r:number,c:number,sheet?:string){
    const stack:[number,number,string|undefined,boolean][]=[[r,c,sheet,false]],seen=new Set<string>();
    while(stack.length){
      const[r,c,s,ready]=stack.pop()!,k=key(r,c,s);
      if(ready){try{cell(r,c,s)}catch(e){if(!(e instanceof RangeError))throw e}continue}
      if(seen.has(k)||memo.has(k))continue;seen.add(k);
      const input=book.input(r,c,norm(s));if(!input.startsWith('='))continue;
      stack.push([r,c,s,true]);
      let root:Node;try{root=parsed(input.slice(1))}catch{continue}
      const todo:Node[]=[root];
      while(todo.length){const n=todo.pop()!;
        if(n.t==='bin')todo.push(n.a,n.b);else if(n.t==='un')todo.push(n.a);else if(n.t==='call')todo.push(...n.args);else if(n.t==='arr')todo.push(...n.rows.flat());
        else if(n.t==='ref'||n.t==='name'){const a=n.t==='ref'?n.a:book.names?.[n.n];if(!a)continue;
          const u=book.used?book.used(norm(a.sheet??s)):null,r2=Math.min(a.r2,u?.[0]??a.r2,a.r1+200000),c2=Math.min(a.c2,u?.[1]??a.c2,a.c1+701);
          for(let i=a.r1;i<=r2;i++)for(let j=a.c1;j<=c2;j++)if(book.input(i,j,norm(a.sheet??s)).startsWith('='))stack.push([i,j,norm(a.sheet??s),false])}
      }
    }
  }
  const value=(r:number,c:number,sheet?:string):Item=>{
    try{return cell(r,c,sheet)}catch(e){if(!(e instanceof RangeError))return new Err('#ERROR!');busy.clear();spilling=false;ctx=undefined;
      try{prime(r,c,sheet);return cell(r,c,sheet)}catch{busy.clear();return new Err('#ERROR!')}}
  };
  const read=(r:number,c:number,sheet?:string):string=>{const v=value(r,c,sheet);return v instanceof Err?v.code:str(v)};
  return Object.assign(read,{value,
    /** 'date', 'percent' and so on when the value implies a display format. */
    kind:(r:number,c:number)=>{value(r,c);return kinds.get(key(r,c))},
    /** Evaluate a formula as if it sat on the shown sheet. */
    test:(src:string):Item=>{try{const v=run(parsed(src.replace(/^=/,'')),false);return isMat(v)?v[0][0]:v}catch(e){return e instanceof Err?e:new Err('#ERROR!')}},
  });
}
