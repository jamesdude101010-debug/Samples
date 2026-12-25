import {useViews} from './useViews';
import {capacity,ROW_LIMIT} from '../../shared/capacity';
import {isValid} from '../../shared/valid';
import {DrawingDialog} from './DrawingDialog';
import {templateCells,templateRules} from '../../server/templates';
import {TEMPLATES} from '../../server/templates';
import * as tools from '../../shared/tools';
import {smallImage} from './image';
import {pivotCells} from '../../shared/pivot';
import {PivotDialog} from './PivotDialog';
import {uuid} from './uuid';
import {useEffect,useMemo,useRef,useState} from 'react';
import * as I from 'lucide-react';
import {useDoc,Cell,Sheet} from './sync';
import {isSpecial} from './store';
import {styler} from '../../shared/fmt';
import {Grid,CellView,HW,HH} from './Grid';
import {Drop,List,Popup,Item,flatten} from './Menu';
import {api} from './api';
import {Share} from './Share';
import * as P from './panels';
import {matches,mix} from './rules';
import {toDelimited,parseDelimited,escapeHtml,download,toXlsx,Table,Imported} from './files';
import {ChartView,chartData,ChartSpec} from './Chart';
import type {Ctx} from './ctx';
import {evaluator,mayspill,FUNCTION_NAMES,Area,Val,Err} from '../../shared/formula';
import {colName,colIndex,offset,quoteSheet} from '../../shared/refs';
import {idAt,indexOf,size} from '../../shared/axis';
import {Dim,OrderDim} from '../../shared/dim';
import {CUSTOM,setClock,isDatePattern,wallClock,formatValue,isoDate,toSerial,isPattern,setCustomDecimals} from '../../shared/format';
import {overlaps,Range} from '../../shared/meta';

const FONTS=['IBM Plex Sans','Arial','Georgia','Courier New','Times New Roman','Verdana'];
const SIZES=[6,7,8,9,10,11,12,14,18,24,36];
const NUMBER_FORMATS:[string,string,string?][]=[['auto','Automatic'],['plain','Plain text'],['number','Number','1,000.12'],['percent','Percent','10.12%'],['scientific','Scientific','1.01E+03'],['accounting','Accounting'],['financial','Financial','(1,000.12)'],['currency','Currency'],['currencyRounded','Currency rounded'],['date','Date'],['time','Time'],['datetime','Date time'],['duration','Duration']];
const FUNCTION_GROUPS:[string,string[]][]=[
  ['Common',['SUM','AVERAGE','COUNT','MAX','MIN']],['Lookup',['VLOOKUP','HLOOKUP','XLOOKUP','INDEX','MATCH','CHOOSE']],['Logical',['IF','IFS','IFERROR','IFNA','AND','OR','NOT','SWITCH']],
  ['Maths',['ROUND','ABS','MOD','POWER','SQRT','SUMIF','SUMIFS','SUMPRODUCT','PRODUCT']],['Statistical',['COUNTA','COUNTIF','COUNTIFS','MEDIAN','STDEV','VAR','LARGE','SMALL','RANK']],
  ['Text',['CONCATENATE','TEXTJOIN','SPLIT','LEFT','RIGHT','MID','LEN','TRIM','UPPER','LOWER','SUBSTITUTE','REGEXMATCH','REGEXEXTRACT','REGEXREPLACE']],['Date',['TODAY','NOW','DATE','YEAR','MONTH','DAY','EOMONTH','EDATE','DATEDIF','WEEKDAY','NETWORKDAYS']],['Array',['FILTER','SORT','UNIQUE','TRANSPOSE','ARRAYFORMULA','SEQUENCE','FLATTEN','VSTACK','HSTACK','CHOOSECOLS','CHOOSEROWS','MMULT']],['Financial',['PMT','PV','FV','NPER','RATE','NPV','IRR','IPMT','PPMT']]];
const HINTS:Record<string,string>={SUM:'SUM(value1, [value2, …])',IF:'IF(condition, if_true, [if_false])',VLOOKUP:'VLOOKUP(key, range, column, [is_sorted])',HLOOKUP:'HLOOKUP(key, range, row, [is_sorted])',XLOOKUP:'XLOOKUP(key, lookup_range, result_range, [if_missing], [match_mode], [search_mode])',INDEX:'INDEX(range, [row], [column])',MATCH:'MATCH(key, range, [type])',SUMIF:'SUMIF(range, criterion, [sum_range])',SUMIFS:'SUMIFS(sum_range, range1, criterion1, …)',COUNTIF:'COUNTIF(range, criterion)',COUNTIFS:'COUNTIFS(range1, criterion1, …)',FILTER:'FILTER(range, condition1, …)',SORT:'SORT(range, [column], [ascending], …)',TEXTJOIN:'TEXTJOIN(delimiter, ignore_empty, text1, …)',IFERROR:'IFERROR(value, [if_error])',DATE:'DATE(year, month, day)',PMT:'PMT(rate, periods, present_value, [future_value], [end_or_beginning])',PV:'PV(rate, periods, payment, [future_value], [end_or_beginning])',FV:'FV(rate, periods, payment, [present_value], [end_or_beginning])',NPV:'NPV(rate, cashflow1, [cashflow2, …])',IRR:'IRR(cashflows, [guess])',WORKDAY:'WORKDAY(start_date, days, [holidays])',LOOKUP:'LOOKUP(key, search_range, [result_range])',EOMONTH:'EOMONTH(start_date, months)',REGEXMATCH:'REGEXMATCH(text, pattern)'};
const NAMES=[['Monday','Tuesday','Wednesday','Thursday','Friday','Saturday','Sunday'],['Mon','Tue','Wed','Thu','Fri','Sat','Sun'],['January','February','March','April','May','June','July','August','September','October','November','December'],['Jan','Feb','Mar','Apr','May','Jun','Jul','Aug','Sep','Oct','Nov','Dec']];
/** Continues day and month names, and labels such as "Item 1, Item 3", to position i counted from the first source cell. */
function series(inputs:string[],i:number):string|null{
  const n=inputs.length,list=NAMES.find(l=>inputs.every(v=>l.includes(v)));
  if(list){const at=inputs.map(v=>list.indexOf(v)),step=n>1?(at[1]-at[0]+list.length)%list.length:1;
    if(at.every((v,k)=>v===(at[0]+step*k)%list.length))return list[(((at[0]+step*i)%list.length)+list.length)%list.length]}
  const parts=inputs.map(v=>/^(.*?\D)(\d{1,9})$/.exec(v));
  if(n>1&&parts.every(p=>p&&p[1]===parts[0]![1])){const at=parts.map(p=>+p![2]),step=at[1]-at[0];
    if(at.every((v,k)=>v===at[0]+step*k))return parts[0]![1]+Math.abs(at[0]+step*i)}
  return null;
}
/** Autocomplete offers the everyday functions first, in the order of the function menu. */
const POPULAR=FUNCTION_GROUPS.flatMap(g=>g[1]),rank=(n:string)=>{const i=POPULAR.indexOf(n);return i<0?POPULAR.length:i};
type Write={r:number,c:number,input?:string,style?:any,clear?:boolean};
type Panel=null|{k:'find'|'sort'|'cond'|'bands'|'valid'|'names'|'protect'|'comments'|'versions'|'import'|'settings'|'share'|'shortcuts'|'functions'|'details'|'search'}|{k:'chart',id:string};

export function Editor({id}:{id:string}){
  const doc=useDoc(id);
  const{tick,role,note,setNote,peers,sheets,docMeta}=doc;
  const grid=useRef<HTMLDivElement>(null),editBase=useRef(0),editAt=useRef({sheet:'',r:0,c:0}),clip=useRef<{text:string,r:number,c:number,data:Cell[][],widths?:(number|undefined)[],valid?:any[],cond?:any[]}>(undefined),pasteMode=useRef('all');
  const drag=useRef<null|{k:'select'|'ref'|'rows'|'cols'|'fill'|'move',box?:Range,to?:[number,number],base?:string}>(null);
  const[cur,setCur]=useState(''),[sel,setSel]=useState([0,0,0,0]),[edit,setEdit]=useState<string|null>(null),[fillTo,setFillTo]=useState<Range|null>(null);
  const[panel,setPanel]=useState<Panel>(null),[preview,setPreview]=useState<any>(null),[pop,setPop]=useState<{x:number,y:number,items?:Item[],filter?:number,cell?:boolean,head?:'r'|'c'}|null>(null);
  const[bar,setBar]=useState(true),[lines,setLines]=useState(true),[formulas,setFormulas]=useState(false),[showProtect,setShowProtect]=useState(false),[showComments,setShowComments]=useState(true),[zoom,setZoom]=useState(1);
  const[comments,setComments]=useState<any[]>([]),[starred,setStarred]=useState(false),[search,setSearch]=useState('');

  const visibleSheets=sheets.filter(s=>!s.meta.hidden);
  const sheet=(visibleSheets.find(s=>s.id===cur)??visibleSheets[0]??sheets[0]) as Sheet|undefined;
  const can=(role==='owner'||role==='editor')&&!!sheet;
  const cols=sheet?size(sheet.layout.cols):0;
  const byName=(n?:string)=>n===undefined?sheet:sheets.find(s=>s.name.toLowerCase()===n.toLowerCase());
  const looks=new WeakMap<Sheet,ReturnType<typeof styler>>();
  const getOn=(s:Sheet,r:number,c:number):Cell=>{
    let look=looks.get(s);if(!look)looks.set(s,look=styler(s.layout,s.meta.fmt));
    const v=doc.raw(s.id,idAt(s.layout.rows,r),idAt(s.layout.cols,c)),style=look.style(r,c,v.style);
    return style===v.style?v:{input:v.input,style};
  };
  const get=(r:number,c:number):Cell=>sheet?getOn(sheet,r,c):{input:'',style:{}};
  const toIds=(x:Range):Range=>[idAt(sheet!.layout.rows,x[0]),idAt(sheet!.layout.cols,x[1]),idAt(sheet!.layout.rows,x[2]),idAt(sheet!.layout.cols,x[3])];
  const idsToRange=(s:Sheet,x:Range):Range|null=>{const out:Range=[indexOf(s.layout.rows,x[0]),indexOf(s.layout.cols,x[1]),indexOf(s.layout.rows,x[2]),indexOf(s.layout.cols,x[3])];return out.some(v=>v<0)?null:out};
  const fromIds=(x:Range)=>sheet?idsToRange(sheet,x):null;

  /* ---------- evaluation ---------- */
  const calc=useMemo(()=>{
    setClock(docMeta.timeZone);
    const data=new Map<string,ReturnType<typeof read>>();
    function read(s:Sheet){
      const src=doc.index(s.id);
      const positions=(a:Sheet['layout']['rows'])=>{const m=new Map<number,number>();return(i:number)=>{let v=m.get(i);if(v===undefined){v=indexOf(a,i);m.set(i,v)}return v}};
      const ri=positions(s.layout.rows),ci=positions(s.layout.cols);
      const look=styler(s.layout,s.meta.fmt);
      const place=(list:[number,number,Cell][])=>{const out:[number,number,Cell][]=[];for(const[r,c,v]of list){const i=ri(r),j=ci(c);if(i>=0&&j>=0){const style=look.style(i,j,v.style);out.push([i,j,style===v.style?v:{input:v.input,style}])}}return out};
      let mr=0,mc=0;for(const id of src.rows)mr=Math.max(mr,ri(id));for(const id of src.cols)mc=Math.max(mc,ci(id));
      let all:[number,number,Cell][]|undefined;
      /** `cells` visits every cell and is built only when something needs it. */
      return{used:[mr,mc] as [number,number],special:look.tall?place(src.all()).filter(x=>isSpecial(x[2])):place(src.special),get cells(){return all??=place(src.all())}};
    }
    const info=(s:Sheet)=>{let x=data.get(s.id);if(!x)data.set(s.id,x=read(s));return x};
    const make=(shown:Sheet)=>{
      const find=(n?:string)=>n===undefined?shown:sheets.find(s=>s.name.toLowerCase()===n.toLowerCase());
      const names:Record<string,Area>={};
      for(const[k,v]of Object.entries<any>(docMeta.names??{})){const s=sheets.find(x=>x.id===v.sheet),at=s&&idsToRange(s,v.range);if(at)names[k]={sheet:s!.id===shown.id?undefined:s!.name,r1:at[0],c1:at[1],r2:at[2],c2:at[3]}}
      return evaluator({input:(r,c,n)=>{const s=find(n);return s?getOn(s,r,c).input:''},used:n=>{const s=find(n);return s?info(s).used:null},names,current:shown.name,
        anchors:info(shown).special.filter(x=>mayspill(x[2].input)).map(x=>[x[0],x[1]])});
    };
    return{info,make,value:sheet?make(sheet):evaluator(()=>'')};
  },[tick,sheet?.id,sheets.length,docMeta.timeZone]);
  const value=calc.value;
  const extent=():[number,number]=>sheet?calc.info(sheet).used:[0,0];
  const mergedTo=sheet?Object.values<any>(sheet.meta.merges??{}).reduce((n:number,m:any)=>Math.max(n,indexOf(sheet.layout.rows,m[2])),0):0;
  const rows=sheet?capacity(sheet.meta.rowCount,Math.max(extent()[0],mergedTo),size(sheet.layout.rows),sheet.meta.trimmed):0;

  /* ---------- formatting ---------- */
  const locale=docMeta.locale??'en-US',currency=docMeta.currency??'USD';
  const displayOn=(ev:typeof value,r:number,c:number,style:any)=>{const v=ev(r,c);if(v===''||v.startsWith('#'))return v;const k=style.format&&style.format!=='auto'?style.format:ev.kind(r,c);return formatValue(v,k,style.decimals,locale,currency)};
  const text=(r:number,c:number)=>displayOn(value,r,c,get(r,c).style);
  const fv=useViews(id,sheet?.id,msg=>doc.setNote(msg),doc.me?.id);
  const stored=sheet?.meta??{};
  const meta=fv.active?{...stored,filter:fv.active.filter}:stored;
  const ranged=<T extends{range:Range}>(list:T[]|undefined)=>(list??[]).flatMap(x=>{const at=fromIds(x.range);return at?[{...x,at}]:[]});
  const inside=(x:Range,r:number,c:number)=>r>=x[0]&&r<=x[2]&&c>=x[1]&&c<=x[3];
  const conds=ranged<any>(meta.cond),valids=ranged<any>(meta.valid),protects=ranged<any>(meta.protect),bands=meta.bands&&fromIds(meta.bands.range),filterAt=meta.filter&&fromIds(meta.filter.range);
  const merges=Object.values<any>(meta.merges??{}).flatMap(x=>{const at=fromIds(x);return at?[at]:[]});
  const scales=new Map<object,[number,number]>();
  const condStyle=(r:number,c:number)=>{
    for(const x of conds){
      if(!inside(x.at,r,c))continue;
      const v=value.value(r,c);
      if(x.kind==='scale'){
        if(typeof v!=='number'||!x.scale)continue;
        let span=scales.get(x);if(!span){let lo=Infinity,hi=-Infinity;for(const[i,j]of calc.info(sheet!).cells)if(inside(x.at,i,j)){const n=value.value(i,j);if(typeof n==='number'){lo=Math.min(lo,n);hi=Math.max(hi,n)}}span=[lo,hi];scales.set(x,span)}
        return{bg:mix(x.scale[0],x.scale[1],span[1]===span[0]?1:(v-span[0])/(span[1]-span[0]))};
      }
      if(x.kind==='formula'){const res=value.test(offset('='+String(x.v??'').replace(/^=/,''),r-x.at[0],c-x.at[1]));if(!(res instanceof Err)&&res!==''&&res!==false&&res!==0)return x.style;continue}
      if(matches(x.kind,v instanceof Err?v.code:v,text(r,c),x.v,x.v2))return x.style;
    }
  };
  const rule=(r:number,c:number)=>valids.find(x=>inside(x.at,r,c));
  const valid=isValid;

  /* ---------- row and column sizes, including hidden and filtered ---------- */
  const{rowDim,colDim,filtered}=useMemo(()=>{
    let order:number[]|undefined;
    const rh=new Map<number,number>(),cw=new Map<number,number>(),filtered=new Set<number>();
    if(sheet){
      for(const[r,c,v]of calc.info(sheet).special){const s=v.style;
        if(s.size>10||s.wrap==='wrap'){const lines=s.wrap==='wrap'?value(r,c).split('\n').reduce((n,l)=>n+Math.max(1,Math.ceil(l.length*7/(meta.colW?.[idAt(sheet.layout.cols,c)]??100))),0):1;
          rh.set(r,Math.max(rh.get(r)??HH,Math.min(600,Math.ceil(lines*(s.size??10)*1.8+4))))}}
      for(const[k,v]of Object.entries<number>(meta.rowH??{})){const i=indexOf(sheet.layout.rows,+k);if(i>=0)rh.set(i,v)}
      for(const[k,v]of Object.entries<number>(meta.colW??{})){const i=indexOf(sheet.layout.cols,+k);if(i>=0)cw.set(i,v)}
      for(const k of Object.keys(meta.hiddenR??{})){const i=indexOf(sheet.layout.rows,+k);if(i>=0)rh.set(i,0)}
      for(const k of Object.keys(meta.hiddenC??{})){const i=indexOf(sheet.layout.cols,+k);if(i>=0)cw.set(i,0)}
      if(filterAt){
        const rules=Object.entries<any>(meta.filter.cols).map(([cid,f])=>[indexOf(sheet.layout.cols,+cid),f] as const).filter(x=>x[0]>=0);
        const last=Math.max(filterAt[2],extent()[0]);
        // As in Google Sheets, the formula is written for the first data row and moves down with each row.
        const passes=(v:string,down:number)=>{const res=value.test(offset('='+String(v??'').replace(/^=/,''),down,0));return!(res instanceof Err)&&res!==''&&res!==false&&res!==0};
        const saved=fv.active?.filter,levels=((saved?.sorts??(saved?.sort?[saved.sort]:[])) as any[]).map(by=>({by,sc:indexOf(sheet.layout.cols,by.c)})).filter(x=>x.sc>=0);
        if(levels.length){
          const list=Array.from({length:last-filterAt[0]},(_,i)=>filterAt[0]+1+i),blank=(v:unknown)=>v===''||v===null||v===undefined;
          const key=(r:number,{by,sc}:typeof levels[number])=>{const prop=by.bg?'bg':by.color?'color':null,v=value.value(r,sc);return prop?(get(r,sc).style[prop]===by[prop]?0:1):v instanceof Err?v.code:v};
          const keys=new Map(list.map(r=>[r,levels.map(l=>key(r,l))]));
          list.sort((x,y)=>{
            for(const[i,{by}]of levels.entries()){
              const p=keys.get(x)![i],q=keys.get(y)![i];
              if(by.bg||by.color){const d=Number(p)-Number(q);if(d)return by.asc?d:-d;continue}
              if(blank(p)||blank(q)){const d=Number(blank(p))-Number(blank(q));if(d)return d;continue}
              const d=typeof p==='number'&&typeof q==='number'?p-q:String(p).localeCompare(String(q),undefined,{numeric:true});if(d)return by.asc?d:-d;
            }
            return x-y});
          order=Array.from({length:rows},(_,i)=>i);list.forEach((r,i)=>{if(filterAt[0]+1+i<rows)order![filterAt[0]+1+i]=r});
        }
        if(rules.length)for(let r=filterAt[0]+1;r<=last;r++)if(!rules.every(([c,f])=>{const s=get(r,c).style,v=value.value(r,c);
          const one=(op:string,a:string,b:string)=>op==='formula'?passes(a,r-filterAt[0]-1):matches(op,v instanceof Err?v.code:v,text(r,c),a,b);
          if(f.op&&f.op2){const first=one(f.op,f.v,f.v2);return f.join==='or'?first||one(f.op2,f.w,f.w2):first&&one(f.op2,f.w,f.w2)}
          return f.hide?!f.hide.includes(text(r,c)):f.op?one(f.op,f.v,f.v2):f.bg?s.bg===f.bg:f.color?s.color===f.color:true})){rh.set(r,0);filtered.add(r)}
      }
    }
    return{rowDim:order?new OrderDim(rows,HH,rh,order):new Dim(rows,HH,rh),colDim:new Dim(cols,100,cw),filtered};
  },[calc,sheet?.meta,rows,cols,locale,currency,fv.active]);

  /* ---------- selection ---------- */
  const[r,c]=sel;
  let box:Range=[Math.min(sel[0],sel[2]),Math.min(sel[1],sel[3]),Math.max(sel[0],sel[2]),Math.max(sel[1],sel[3])];
  // Grow the selection to take in any merged cell it touches.
  for(let again=true;again;){again=false;for(const m of merges)if(overlaps(box,m)){const n:Range=[Math.min(box[0],m[0]),Math.min(box[1],m[1]),Math.max(box[2],m[2]),Math.max(box[3],m[3])];if(n.some((v,i)=>v!==box[i])){box=n;again=true}}}
  const[r1,c1,r2,c2]=box;
  const a1=(x:Range)=>colName(x[1])+(x[0]+1)+(x[0]===x[2]&&x[1]===x[3]?'':':'+colName(x[3])+(x[2]+1));
  const parseA1=(s:string):Range|null=>{
    const m=/^\s*\$?([A-Za-z]{1,2})\$?(\d+)?(?::\$?([A-Za-z]{1,2})\$?(\d+)?)?\s*$/.exec(s);if(!m)return null;
    const x1=colIndex(m[1]),y1=m[2]?+m[2]-1:0,x2=m[3]?colIndex(m[3]):x1,y2=m[4]?+m[4]-1:m[2]&&!m[3]?y1:Math.max(extent()[0],y1);
    const out:Range=[Math.min(y1,y2),Math.min(x1,x2),Math.max(y1,y2),Math.max(x1,x2)];return out[0]<0||out[2]>=rows||out[3]>=cols?null:out;
  };
  const scrollTo=(y:number,x:number)=>{
    const g=grid.current;if(!g)return;const[fr,fc]=meta.freeze??[0,0];
    if(y>=fr){const top=rowDim.pos(y),head=HH+rowDim.pos(fr),h=rowDim.size(y);if((top+HH-head)*zoom<g.scrollTop)g.scrollTop=(top+HH-head)*zoom;else if((top+HH+h+HH)*zoom>g.scrollTop+g.clientHeight)g.scrollTop=(top+h+HH*2)*zoom-g.clientHeight}
    if(x>=fc){const left=colDim.pos(x),head=HW+colDim.pos(fc),w=colDim.size(x);if((left+HW-head)*zoom<g.scrollLeft)g.scrollLeft=(left+HW-head)*zoom;else if((left+HW+w)*zoom>g.scrollLeft+g.clientWidth)g.scrollLeft=(left+HW+w+20)*zoom-g.clientWidth}
  };
  const focus=()=>grid.current?.focus({preventScroll:true});
  const select=(x:Range)=>{setSel([...x]);scrollTo(x[0],x[1]);focus()};
  const merged=(y:number,x:number)=>merges.find(m=>inside(m,y,x));
  const move=(dr:number,dc:number,extend=false)=>{
    let[y,x]=extend?[sel[2],sel[3]]:[r,c];
    const m=merged(y,x);if(m){if(dr>0)y=m[2];if(dr<0)y=m[0];if(dc>0)x=m[3];if(dc<0)x=m[1]}
    if(dr)y=rowDim.step(y,dr);if(dc)x=colDim.step(x,dc);
    if(!extend){const to=merged(y,x);if(to){y=to[0];x=to[1]}}
    setSel(extend?[r,c,y,x]:[y,x,y,x]);scrollTo(y,x);focus();
  };
  /** Ctrl+arrow: the last filled cell of a block, or the start of the next one. */
  const jump=(dr:number,dc:number,extend:boolean)=>{
    let[y,x]=extend?[sel[2],sel[3]]:[r,c];const[mr,mc]=extent();
    const has=(y:number,x:number)=>get(y,x).input!=='',ok=(y:number,x:number)=>y>=0&&x>=0&&y<rows&&x<cols;
    const block=has(y,x)&&ok(y+dr,x+dc)&&has(y+dr,x+dc);
    while(ok(y+dr,x+dc)){
      if(block&&!has(y+dr,x+dc))break;y+=dr;x+=dc;
      if(!block&&has(y,x))break;
      if(!block&&((dr>0&&y>mr)||(dc>0&&x>mc))){y=dr>0?rows-1:y;x=dc>0?cols-1:x;break}
    }
    setSel(extend?[r,c,y,x]:[y,x,y,x]);scrollTo(y,x);
  };

  /* ---------- writing ---------- */
  const write=(list:Write[],base?:number)=>{
    if(!can||!sheet)return false;
    if(list.length>20000){setNote('Select 20,000 cells or fewer for this.');return false}
    for(const x of list){if(x.input===undefined)continue;const v=rule(x.r,x.c);if(v?.strict&&!valid(v,x.input)){setNote(`${colName(x.c)+(x.r+1)}: “${x.input}” does not meet the data validation rule.`);return false}}
    // Where ranges are formatted, a full replacement must not show their formatting through.
    const layered=!!sheet.meta.fmt?.length;
    if(list.length){setNote('');doc.writeIds(sheet.id,list.map(x=>({...x,...(layered&&x.clear&&{style:{...x.style,own:true}}),r:idAt(sheet.layout.rows,x.r),c:idAt(sheet.layout.cols,x.c)})),base)}
    return true;
  };
  /** Cells of the selection that are visible. Whole rows or columns stop just past the data. */
  const targets=(x:Range=box)=>{
    const[mr,mc]=extent(),lastR=x[0]===0&&x[2]===rows-1?Math.min(x[2],Math.max(mr,999)):x[2],lastC=x[1]===0&&x[3]===cols-1?Math.min(x[3],Math.max(mc,25)):x[3],out:{r:number,c:number}[]=[];
    for(let y=x[0];y<=lastR&&out.length<=20000;y++)if(rowDim.size(y))for(let z=x[1];z<=lastC;z++)if(colDim.size(z))out.push({r:y,c:z});
    return out;
  };
  /** Whole rows, whole columns and very large selections are formatted as one range, not cell by cell. */
  const bulk=(x:Range=box)=>{const n=(x[2]-x[0]+1)*(x[3]-x[1]+1);return n>1&&((x[0]===0&&x[2]===rows-1)||(x[1]===0&&x[3]===cols-1)||n>5000)};
  const later=useRef<number>(undefined);
  const formatRange=(change:{set?:object,clear?:boolean},group?:string,[r1,c1,r2,c2]:Range=box)=>{
    if(!can||!sheet)return;
    const{rows:ys,cols:xs}=sheet.layout;
    // A selection of whole columns or rows also covers those added later or not shown yet.
    const range=[idAt(ys,r1),idAt(xs,c1),idAt(ys,r1===0&&r2===rows-1?size(ys)-1:r2),idAt(xs,c1===0&&c2===cols-1?size(xs)-1:c2)];
    setNote('');doc.send({type:'format',sheet:sheet.id,range,...change},undefined,group);
  };
  const format=(style:object)=>{
    if(!bulk())return write(targets().map(x=>({...x,style})));
    // A colour picker reports every shade it passes over; only the last one is sent.
    clearTimeout(later.current);
    if('color' in style||'bg' in style)later.current=window.setTimeout(()=>formatRange({set:style}),350);
    else formatRange({set:style});
  };
  const toggle=(k:string)=>format({[k]:!get(r,c).style[k]});
  const clearValues=()=>write(targets().filter(x=>get(x.r,x.c).input!=='').map(x=>({...x,input:''})));
  const clearFormat=()=>bulk()?formatRange({clear:true}):write(targets().filter(x=>Object.keys(get(x.r,x.c).style).length).map(x=>({...x,style:{},clear:true})));
  /** Replace the formatting of a large selection with one cell's formatting. */
  const restyle=(style:Record<string,any>)=>{const{note:_n,link:_l,own:_o,...set}=style,group=uuid();formatRange({clear:true},group);if(Object.keys(set).length)formatRange({set},group)};
  /** Borders on a large selection: each edge is its own narrow range, undone together. */
  const rangeBorders=(kind:'all'|'outer'|'top'|'bottom'|'left'|'right'|'inner'|'none')=>{
    const group=uuid(),add=(border:object,area:Range=box)=>formatRange({set:{border}},group,area);
    if(kind==='all')return add({t:true,r:true,b:true,l:true});
    if(kind==='none')return add({});
    if(kind==='inner'){if(r2>r1)add({b:true},[r1,c1,r2-1,c2]);if(c2>c1)add({r:true},[r1,c1,r2,c2-1]);return}
    if(kind==='outer'||kind==='top')add({t:true},[r1,c1,r1,c2]);
    if(kind==='outer'||kind==='bottom')add({b:true},[r2,c1,r2,c2]);
    if(kind==='outer'||kind==='left')add({l:true},[r1,c1,r2,c1]);
    if(kind==='outer'||kind==='right')add({r:true},[r1,c2,r2,c2]);
  };
  const borders=(kind:'all'|'outer'|'top'|'bottom'|'left'|'right'|'inner'|'none')=>bulk()?rangeBorders(kind):write(targets().map(({r:y,c:x})=>{
    const b={...get(y,x).style.border};
    if(kind==='none')return{r:y,c:x,style:{border:{}}};
    if(kind==='all')Object.assign(b,{t:true,r:true,b:true,l:true});
    if(kind==='inner'){if(y<r2)b.b=true;if(x<c2)b.r=true}
    if((kind==='outer'||kind==='top')&&y===r1)b.t=true;if((kind==='outer'||kind==='bottom')&&y===r2)b.b=true;
    if((kind==='outer'||kind==='left')&&x===c1)b.l=true;if((kind==='outer'||kind==='right')&&x===c2)b.r=true;
    return{r:y,c:x,style:{border:b}};
  }));
  const decimals=(d:number)=>{const s=get(r,c).style,now=s.decimals??(text(r,c).split('.')[1]?.replace(/\D/g,'').length??0);const next=Math.max(0,Math.min(10,now+d));if(s.format?.startsWith(CUSTOM)){const p=s.format.slice(CUSTOM.length);format({format:CUSTOM+setCustomDecimals(p,next)})}else format({decimals:next})};

  /* ---------- settings operations ---------- */
  const send=(body:object)=>{if(can)doc.send(body)};
  const patch=(p:object)=>send({type:'meta',sheet:sheet!.id,patch:p});
  const ids=(dim:'r'|'c',from:number,to:number)=>Array.from({length:Math.min(1000,to-from+1)},(_,i)=>idAt(dim==='r'?sheet!.layout.rows:sheet!.layout.cols,from+i));
  const picked:Range=[Math.min(sel[0],sel[2]),Math.min(sel[1],sel[3]),Math.max(sel[0],sel[2]),Math.max(sel[1],sel[3])];
  const wholeCols=picked[0]===0&&picked[2]===rows-1,wholeRows=picked[1]===0&&picked[3]===cols-1;
  const delSpan=(dim:'r'|'c'):[number,number]=>dim==='r'?(wholeRows?[picked[0],picked[2]]:[r1,r2]):(wholeCols?[picked[1],picked[3]]:[c1,c2]);
  const delLabel=(dim:'r'|'c')=>{const[a,b]=delSpan(dim),word=dim==='r'?'row':'column',name=(i:number)=>dim==='r'?String(i+1):colName(i);return a===b?`${word} ${name(a)}`:`${word}s ${name(a)}-${name(b)}`};
  const structure=(dim:'r'|'c',del:boolean,after=false)=>{
    const[a,b]=dim==='r'?[r1,r2]:[c1,c2],list=ids(dim,a,b);
    if(del){
      const[a,b]=delSpan(dim);
      if(b-a+1>5000){setNote(`Delete 5,000 ${dim==='r'?'rows':'columns'} or fewer at once.`);return}
      const axis=dim==='r'?sheet!.layout.rows:sheet!.layout.cols;
      send({type:'axis.delete',sheet:sheet!.id,dim,ids:Array.from({length:b-a+1},(_,i)=>idAt(axis,a+i))});return;
    }
    send(del?{type:'axis.delete',sheet:sheet!.id,dim,ids:list}:{type:'axis.insert',sheet:sheet!.id,dim,before:list[after?list.length-1:0],count:list.length,after});
  };
  const shiftBy=(dim:'r'|'c',d:-1|1)=>{
    const[a,b]=dim==='r'?[r1,r2]:[c1,c2],axis=dim==='r'?sheet!.layout.rows:sheet!.layout.cols,to=d<0?a-1:b+1;
    if(to<0||to>=(dim==='r'?rows:cols))return;
    send({type:'axis.move',sheet:sheet!.id,dim,ids:ids(dim,a,b),before:idAt(axis,to),after:d>0});
    setSel(dim==='r'?[r+d,c,sel[2]+d,sel[3]]:[r,c+d,sel[2],sel[3]+d]);
  };
  const moveItems=(dim:'r'|'c')=>(dim==='r'?[['Move up',-1],['Move down',1]] as const:[['Move left',-1],['Move right',1]] as const)
    .map(([label,d])=>({label:`${label.replace('Move',dim==='r'?'Move row':'Move column')}`,off:!can||(d<0?(dim==='r'?r1:c1)===0:(dim==='r'?r2>=rows-1:c2>=cols-1)),run:()=>shiftBy(dim,d)}));
  const shiftCellsOp=(dim:'r'|'c',del:boolean)=>send({type:'cells.shift',sheet:sheet!.id,dim,del,range:[idAt(sheet!.layout.rows,r1),idAt(sheet!.layout.cols,c1),idAt(sheet!.layout.rows,r2),idAt(sheet!.layout.cols,c2)]});
  const hide=(dim:'r'|'c',hidden:boolean)=>{
    const[a,b]=dim==='r'?[r1,r2]:[c1,c2];
    if(hidden){patch({[dim==='r'?'hiddenR':'hiddenC']:Object.fromEntries(ids(dim,a,b).map(i=>[i,true]))});return}
    patch({[dim==='r'?'hiddenR':'hiddenC']:Object.fromEntries(Object.keys(meta[dim==='r'?'hiddenR':'hiddenC']??{}).map(k=>[k,null]))});
  };
  const freeze=(fr:number,fc:number)=>patch({freeze:fr||fc?[Math.min(20,fr),Math.min(10,fc)]:null});
  const autofit=(dim:'r'|'c',i:number)=>{
    if(dim==='r'){patch({rowH:{[idAt(sheet!.layout.rows,i)]:null}});return}
    const ctx=document.createElement('canvas').getContext('2d')!;let w=20;
    for(const[y,x,v]of calc.info(sheet!).cells)if(x===i){ctx.font=`${v.style.bold?700:400} ${(v.style.size??10)*1.333}px "IBM Plex Sans"`;w=Math.max(w,Math.ceil(ctx.measureText(text(y,x)).width)+14)}
    patch({colW:{[idAt(sheet!.layout.cols,i)]:Math.min(1000,w)}});
  };
  const resize=(dim:'r'|'c',i:number,px:number)=>{
    const[a,b]=dim==='r'?[r1,r2]:[c1,c2],whole=dim==='r'?c1===0&&c2===cols-1:r1===0&&r2===rows-1;
    const which=whole&&i>=a&&i<=b?ids(dim,a,b):ids(dim,i,i);
    patch({[dim==='r'?'rowH':'colW']:Object.fromEntries(which.map(k=>[k,px]))});
  };
  const merge=(mode:'all'|'across'|'down')=>{
    const x=box,parts:Range[]=mode==='all'?[x]:mode==='across'?Array.from({length:x[2]-x[0]+1},(_,i)=>[x[0]+i,x[1],x[0]+i,x[3]] as Range):Array.from({length:x[3]-x[1]+1},(_,i)=>[x[0],x[1]+i,x[2],x[1]+i] as Range);
    const good=parts.filter(p=>p[0]!==p[2]||p[1]!==p[3]).slice(0,200);if(!good.length){setNote('Select two or more cells to merge.');return}
    const lost=good.flatMap(p=>targets(p).filter(t=>(t.r!==p[0]||t.c!==p[1])&&get(t.r,t.c).input!==''));
    if(lost.length&&!confirm('Merging keeps only the upper-left value. Continue?'))return;
    if(lost.length&&!write(lost.map(t=>({...t,input:''}))))return;
    const removed=Object.fromEntries(Object.entries<any>(meta.merges??{}).filter(([,v])=>{const at=fromIds(v);return at&&overlaps(at,x)}).map(([k])=>[k,null]));
    patch({merges:{...removed,...Object.fromEntries(good.map(p=>[uuid(),toIds(p)]))}});
  };
  const unmerge=()=>patch({merges:Object.fromEntries(Object.entries<any>(meta.merges??{}).filter(([,v])=>{const at=fromIds(v);return at&&overlaps(at,box)}).map(([k])=>[k,null]))});
  /** The selection, or the whole data block when a single cell is selected. */
  const dataRange=():Range=>r1!==r2||c1!==c2?box:[0,0,Math.max(extent()[0],0),extent()[1]];
  /** While a view is open, the ordinary filter menu edits that view and never the sheet. */
  const viewCtx=()=>{const v=fv.active!;return{...ctx,can:true,sheet:{...ctx.sheet,meta},
    patch:(p:any)=>{if(p.filter)fv.update(v.id,{filter:p.filter});else fv.show('')},
    send:(o:any)=>{if(o.type==='sort'){const old:any[]=v.filter.sorts??(v.filter.sort?[v.filter.sort]:[]),{sort:_,...rest}=v.filter;fv.update(v.id,{filter:{...rest,sorts:[o.keys[0],...old.filter(k=>k.c!==o.keys[0].c)].slice(0,5)}})}}} as typeof ctx};
  const newView=()=>{const name=window.prompt('Name for the new filter view',`Filter view ${fv.mine.length+1}`)?.trim().slice(0,60);if(!name)return;
    const x=fv.active?fromIds(fv.active.filter.range):stored.filter?fromIds(stored.filter.range):dataRange();if(!x)return;
    fv.create(name,{range:toIds(x),cols:fv.active?.filter.cols??stored.filter?.cols??{}})};
  const toggleFilter=()=>fv.active?fv.show(''):patch({filter:meta.filter?null:{range:toIds(dataRange()),cols:{}}});
  const sortSheet=(asc:boolean)=>{
    const[mr,mc]=extent(),from=meta.freeze?.[0]??0;if(mr<=from){setNote('There is nothing to sort.');return}
    send({type:'sort',sheet:sheet!.id,range:toIds([from,0,mr,Math.max(mc,c)]),keys:[{c:idAt(sheet!.layout.cols,c),asc}]});
  };
  const sortRange=(asc:boolean)=>send({type:'sort',sheet:sheet!.id,range:toIds(box),keys:[{c:idAt(sheet!.layout.cols,c1),asc}]});
  const addChart=()=>{
    const x=dataRange(),spec={id:uuid(),type:'column',range:toIds(x),title:'Chart',x:HW+colDim.pos(Math.min(x[3]+1,cols-1))+16,y:HH+rowDim.pos(x[0])+8,w:420,h:280,legend:true};
    patch({charts:[...(meta.charts??[]),spec]});setPanel({k:'chart',id:spec.id});
  };
  const cleanup=(kind:'trim'|'dupes'|'split')=>{
    const x=dataRange();
    if(kind==='trim')write(targets(x).flatMap(t=>{const v=get(t.r,t.c).input,n=v.startsWith('=')?v:v.trim().replace(/\s+/g,' ');return n===v?[]:[{...t,input:n}]}));
    else if(kind==='dupes'){
      const header=confirm('Does the range have a header row?\nOK: yes. Cancel: no.')?1:0,seen=new Set<string>(),keep:Cell[][]=[];let dropped=0;
      for(let y=x[0]+header;y<=x[2];y++){const row=Array.from({length:x[3]-x[1]+1},(_,i)=>get(y,x[1]+i)),k=JSON.stringify(row.map((_,i)=>text(y,x[1]+i)));if(seen.has(k))dropped++;else{seen.add(k);keep.push(row)}}
      const list:Write[]=[];for(let y=x[0]+header;y<=x[2];y++){const i=y-x[0]-header,row=keep[i];for(let z=x[1];z<=x[3];z++){const src=row?.[z-x[1]],input=src?offset(src.input,i+x[0]+header-y,0):'';if(input!==get(y,z).input)list.push({r:y,c:z,input,style:src?.style??{},clear:true})}}
      if(write(list))setNote(`Removed ${dropped} duplicate row${dropped===1?'':'s'}.`);
    }else{
      const sep=prompt('Separator to split on',',');if(!sep)return;
      const list:Write[]=[];for(let y=r1;y<=r2;y++){const v=get(y,c1).input;if(v===''||v.startsWith('='))continue;v.split(sep).forEach((part,i)=>{if(c1+i<cols)list.push({r:y,c:c1+i,input:part.trim()})})}
      write(list);
    }
  };

  /* ---------- clipboard ---------- */
  const selectionData=()=>{const data=Array.from({length:r2-r1+1},(_,i)=>Array.from({length:c2-c1+1},(_,j)=>get(r1+i,c1+j)));
    const out=data.map((row,i)=>row.map((x,j)=>x.input?text(r1+i,c1+j):'').join('\t')).join('\n');// Rules are remembered relative to the copied block, trimmed to it.
    const cut=(list:any[])=>list.filter(x=>overlaps(x.at,box)).map(({at,range:_,...x})=>({...x,at:[Math.max(at[0],r1)-r1,Math.max(at[1],c1)-c1,Math.min(at[2],r2)-r1,Math.min(at[3],c2)-c1]}));
    return{text:out,r:r1,c:c1,data,widths:Array.from({length:c2-c1+1},(_,j)=>meta.colW?.[idAt(sheet!.layout.cols,c1+j)] as number|undefined),valid:cut(valids),cond:cut(conds)}};
  const tooBig=()=>(r2-r1+1)*(c2-c1+1)>20000&&(setNote('Copy 20,000 cells or fewer at once.'),true);
  const copy=(e:React.ClipboardEvent,cut=false)=>{
    if(edit!==null||tooBig())return;
    const d=selectionData();e.preventDefault();e.clipboardData.setData('text/plain',d.text);clip.current=d;
    if(cut)clearValues();
  };
  const pasteText=(raw:string,mode:string)=>{
    const t=raw.replace(/\r/g,''),own=clip.current&&clip.current.text===t?clip.current:undefined;
    let data:{input:string,style?:any,value?:string}[][]=own?own.data:parseDelimited(t,'\t').map(l=>l.map(input=>({input})));
    if(!data.length)return;
    if(own&&mode==='values'){const ev=value;data=own.data.map((row,i)=>row.map((x,j)=>({input:x.input.startsWith('=')?ev(own.r+i,own.c+j):x.input})))}
    if(mode==='transpose')data=data[0].map((_,j)=>data.map(row=>row[j]));
    const h=data.length,w=Math.max(...data.map(x=>x.length));
    if(own&&mode==='format'&&h===1&&w===1&&bulk()){restyle(data[0][0].style??{});return}
    // A selection that is a whole multiple of the copied block is tiled.
    const th=(r2-r1+1)%h===0?r2-r1+1:h,tw=(c2-c1+1)%w===0?c2-c1+1:w,list:Write[]=[];
    for(let i=0;i<th;i++)for(let j=0;j<tw;j++){
      const x=data[i%h][j%w]??{input:''},y=r1+i,z=c1+j;if(y>=size(sheet!.layout.rows)||z>=cols)continue;
      const input=own&&mode!=='values'&&mode!=='transpose'?offset(x.input,y-own.r-i%h,z-own.c-j%w):x.input;
      if(mode==='format')list.push({r:y,c:z,style:x.style??{},clear:true});
      else list.push({r:y,c:z,input,...(own&&(mode==='all'||mode==='transpose')?{style:x.style??{},clear:true}:{}),...(own&&mode==='noborders'?{style:{...x.style,border:get(y,z).style.border??{}},clear:true}:{})});
    }
    if(write(list))setSel([r1,c1,Math.min(rows-1,r1+th-1),Math.min(cols-1,c1+tw-1)]);
  };
  const pasteExtra=(kind:'widths'|'valid'|'cond')=>{
    const d=clip.current;if(!d){setNote('Copy cells in this spreadsheet first.');return}
    if(kind==='widths'){patch({colW:Object.fromEntries(d.widths!.flatMap((w,j)=>c1+j<cols?[[idAt(sheet!.layout.cols,c1+j),w??null]]:[]))});return}
    const rules=d[kind]!;if(!rules.length){setNote(`The copied cells have no ${kind==='valid'?'data validation':'conditional formatting'}.`);return}
    const added=rules.flatMap(({at,...x})=>{const to:Range=[r1+at[0],c1+at[1],Math.min(rows-1,r1+at[2]),Math.min(cols-1,c1+at[3])];return to[0]<rows&&to[1]<cols?[{...x,range:toIds(to)}]:[]});
    const dest:Range=[r1,c1,Math.min(rows-1,r1+d.data.length-1),Math.min(cols-1,c1+d.data[0].length-1)];
    // New rules go first so they win; rules wholly under the pasted block are replaced.
    const kept=(kind==='valid'?valids:conds).filter(x=>!(x.at[0]>=dest[0]&&x.at[1]>=dest[1]&&x.at[2]<=dest[2]&&x.at[3]<=dest[3])).map(({at:_,...x})=>x);
    const next=[...added,...kept];if(next.length>(kind==='valid'?200:100)){setNote('This sheet has too many rules to add more.');return}
    patch({[kind]:next});
  };
  const paste=(e:React.ClipboardEvent)=>{if(edit!==null)return;e.preventDefault();pasteText(e.clipboardData.getData('text/plain'),pasteMode.current);pasteMode.current='all'};
  const menuCopy=(cut:boolean)=>{if(tooBig())return;const d=selectionData();clip.current=d;navigator.clipboard?.writeText(d.text).catch(()=>{});if(cut)clearValues()};
  const menuPaste=async(mode:string)=>{let t='';try{t=await navigator.clipboard.readText()}catch{t=clip.current?.text??''}if(!t)t=clip.current?.text??'';if(t)pasteText(t,mode);else setNote('Use Ctrl+V to paste from another application.')};

  /* ---------- fill handle ---------- */
  const doFill=(src:Range,dest:Range)=>{
    const down=dest[2]>src[2],up=dest[0]<src[0],right=dest[3]>src[3],vertical=down||up,list:Write[]=[];
    const lanes=vertical?[src[1],src[3]]:[src[0],src[2]];
    for(let lane=lanes[0];lane<=lanes[1];lane++){
      const at=(i:number):[number,number]=>vertical?[src[0]+i,lane]:[lane,src[1]+i];
      const n=(vertical?src[2]-src[0]:src[3]-src[1])+1,source=Array.from({length:n},(_,i)=>get(...at(i))),inputs=source.map(x=>x.input);
      const numeric=inputs.every(v=>v!==''&&!Number.isNaN(Number(v))),dated=inputs.every(v=>/^\d{4}-\d\d-\d\d$/.test(v)),labelled=/^(.*?)(\d+)$/.exec(inputs[n-1]);
      const serial=dated?inputs.map(v=>toSerial(Date.parse(v))):[];
      const count=up?src[0]-dest[0]:down?dest[2]-src[2]:right?dest[3]-src[3]:src[1]-dest[1];
      for(let pos=1,k=0;pos<=count;pos++){
        const edge=down||right?n-1+pos:-pos;if(vertical&&!rowDim.size(at(edge)[0]))continue;k++;
        const i=down||right?n-1+k:-k,from=((i%n)+n)%n,[y,z]=at(edge),[sy,sz]=at(from);let input=inputs[from];
        const step=(list:number[])=>n>1?(list[n-1]-list[0])/(n-1):0;
        if(dated){const d=n>1?step(serial):1;input=isoDate(serial[0]+d*i)}
        else if(numeric&&n>1)input=String(Number((Number(inputs[0])+step(inputs.map(Number))*i).toPrecision(15)));
        else if(input.startsWith('='))input=offset(input,y-sy,z-sz);
        else if(series(inputs,i)!==null)input=series(inputs,i)!;
        else if(n===1&&labelled&&Number.isNaN(Number(input)))input=labelled[1]+Math.abs(Number(labelled[2])+(down||right?k:-k));
        list.push({r:y,c:z,input,style:source[from].style,clear:true});
      }
    }
    if(write(list))setSel([...dest]);
  };
  /** Fill as far down as the neighbouring column has data, stopping before anything already typed. */
  const fillDown=()=>{
    const beside=[c1-1,c2+1].find(x=>x>=0&&x<cols&&r2+1<rows&&get(r2+1,x).input!=='');if(beside===undefined)return;
    const empty=(y:number)=>{for(let x=c1;x<=c2;x++)if(get(y,x).input!=='')return false;return true};
    let end=r2;while(end+1<rows&&end-r2<5000&&get(end+1,beside).input!==''&&empty(end+1))end++;
    if(end>r2)doFill(box,[r1,c1,end,c2]);
  };
  /* ---------- paint format ---------- */
  const[painter,setPainter]=useState<any[][]|null>(null),paintLock=useRef(false);
  const togglePainter=()=>{
    paintLock.current=false;
    if(painter){setPainter(null);return}
    if(tooBig())return;
    setPainter(Array.from({length:r2-r1+1},(_,i)=>Array.from({length:c2-c1+1},(_,j)=>get(r1+i,c1+j).style??{})));focus();
  };
  /** Copy the picked-up formatting onto the new selection. Notes and links belong to their cell, so they stay. */
  const paint=()=>{
    const h=painter!.length,w=painter![0].length,single=r1===r2&&c1===c2;
    const dest:Range=single?[r1,c1,Math.min(rows-1,r1+h-1),Math.min(cols-1,c1+w-1)]:box;
    if(h===1&&w===1&&bulk(dest)){
      restyle(painter![0][0]);
      if(!paintLock.current)setPainter(null);return;
    }
    const list=targets(dest).map(({r:y,c:z})=>{
      const{note:_n,link:_l,...style}=painter![(y-dest[0])%h][(z-dest[1])%w],{note,link}=get(y,z).style??{};
      return{r:y,c:z,style:{...style,...(note!==undefined&&{note}),...(link!==undefined&&{link})},clear:true};
    });
    if(write(list)){setSel([...dest]);if(!paintLock.current)setPainter(null)}
  };
  /** Where the pointer is during a fill or move drag. */
  const track=(y:number,x:number)=>{
    const d=drag.current;if(!d)return;
    if(d.k==='move'){const b=d.box!,to:Range=[y,x,y+b[2]-b[0],x+b[3]-b[1]];(d as any).target=to;setFillTo(to)}
    if(d.k==='fill'){const b=d.box!,dy=y>b[2]?y-b[2]:y<b[0]?y-b[0]:0,dx=x>b[3]?x-b[3]:x<b[1]?x-b[1]:0;
      const end:Range|null=!dy&&!dx?null:Math.abs(dy)>=Math.abs(dx)?[Math.min(b[0],y),b[1],Math.max(b[2],y),b[3]]:[b[0],Math.min(b[1],x),b[2],Math.max(b[3],x)];(d as any).end=end;setFillTo(end)}
  };
  useEffect(()=>{
    // Dragging against an edge scrolls, so a range can be extended past what is on screen.
    const near=(e:MouseEvent)=>{const g=grid.current;if(!g||!drag.current||!(e.buttons&1))return;const b=g.getBoundingClientRect();
      // Dragging along a header only scrolls in that header's direction.
      if(drag.current.k!=='cols'){if(e.clientY>b.bottom-28)g.scrollTop+=24;else if(e.clientY<b.top+28)g.scrollTop-=24}
      if(drag.current.k!=='rows'){if(e.clientX>b.right-28)g.scrollLeft+=32;else if(e.clientX<b.left+60)g.scrollLeft-=32}};
    const cancel=(e:KeyboardEvent)=>{if(e.key==='Escape'&&(drag.current?.k==='fill'||drag.current?.k==='move')){drag.current=null;setFillTo(null)}};
    addEventListener('mousemove',near);addEventListener('keydown',cancel);
    return()=>{removeEventListener('mousemove',near);removeEventListener('keydown',cancel)};
  },[]);
  // The browser's own Save and Bookmark dialogs are never what is wanted here.
  useEffect(()=>{const keys=(e:KeyboardEvent)=>{const k=e.key.toLowerCase();if((e.ctrlKey||e.metaKey)&&!e.altKey&&(k==='s'||k==='d')){e.preventDefault();if(k==='s')setNote('Changes are saved automatically.')}};
    addEventListener('keydown',keys);return()=>removeEventListener('keydown',keys)},[]);
  useEffect(()=>{
    const up=(e:MouseEvent)=>{
      // The release can arrive before the last cell reports the pointer, so read the cell under it.
      if(drag.current?.k==='fill'||drag.current?.k==='move'){
        const at=(document.elementFromPoint(e.clientX,e.clientY) as HTMLElement|null)?.closest<HTMLElement>('.gridview [data-cell]');
        const m=/^([A-Z]+)(\d+)$/.exec(at?.dataset.cell??'');if(m)track(+m[2]-1,colIndex(m[1]));
      }
      const d=drag.current;drag.current=null;const to=(d as any)?.end as Range|null|undefined;const dest=to===undefined?fillTo:to;if(d?.k==='fill'&&d.box&&dest){doFill(d.box,dest)}else if(d?.k==='move'&&d.box&&(d as any).target){dropRange(d.box,(d as any).target)}else if(painter&&(d?.k==='select'||d?.k==='rows'||d?.k==='cols'))paint();setFillTo(null)};
    addEventListener('mouseup',up);return()=>removeEventListener('mouseup',up);
  });

  // Deleting rows or columns can leave the selection beyond the new edge.
  useEffect(()=>{if(rows&&cols&&(sel[0]>=rows||sel[2]>=rows||sel[1]>=cols||sel[3]>=cols))setSel(sel.map((v,i)=>Math.min(v,(i%2?cols:rows)-1)))},[rows,cols,sel]);

  /* ---------- editing ---------- */
  const begin=(v:string)=>{if(can){const m=merged(r,c);if(m&&(m[0]!==r||m[1]!==c))setSel([m[0],m[1],m[0],m[1]]);editBase.current=doc.rev.current;const[y,x]=m??[r,c];editAt.current={sheet:sheet!.id,r:idAt(sheet!.layout.rows,y),c:idAt(sheet!.layout.cols,x)};setEdit(v)}};
  /** Saves to the cell that was opened, even if someone else has since moved it. */
  const commit=()=>{
    const at=editAt.current,s=sheets.find(x=>x.id===at.sheet);
    if(edit!==null&&s&&can&&edit!==doc.raw(s.id,at.r,at.c).input){
      const y=indexOf(s.layout.rows,at.r),x=indexOf(s.layout.cols,at.c),v=s.id===sheet?.id&&y>=0&&x>=0?rule(y,x):undefined;
      if(v?.strict&&!valid(v,edit))setNote(`${colName(x)+(y+1)}: “${edit}” does not meet the data validation rule.`);
      else{setNote('');doc.writeIds(s.id,[{r:at.r,c:at.c,input:edit}],editBase.current)}
    }
    setEdit(null);
  };
  const partial=edit?.startsWith('=')?/(?:^=|[(,+\-*/&<>= ])([A-Za-z_][A-Za-z_.]*)$/.exec(edit)?.[1]:undefined;
  const suggestions=partial?[...FUNCTION_NAMES,...Object.keys(docMeta.names??{})].filter(n=>n.startsWith(partial.toUpperCase())&&n!==partial.toUpperCase()).sort((a,b)=>rank(a)-rank(b)).slice(0,8):[];
  const openFn=edit?.startsWith('=')?[...edit.matchAll(/([A-Z][A-Z0-9.]*)\(/gi)].pop()?.[1].toUpperCase():undefined;
  const accept=(n:string)=>setEdit(edit!.slice(0,edit!.length-partial!.length)+n+(FUNCTION_NAMES.includes(n)?'(':''));
  const[pick,setPick]=useState(0);
  useEffect(()=>setPick(0),[partial]);
  const editKey=(e:React.KeyboardEvent)=>{
    if(e.nativeEvent.isComposing)return;
    if(suggestions.length){
      if(e.key==='ArrowDown'||e.key==='ArrowUp'){e.preventDefault();e.stopPropagation();setPick((pick+(e.key==='ArrowDown'?1:suggestions.length-1))%suggestions.length);return}
      if(e.key==='Tab'){e.preventDefault();e.stopPropagation();accept(suggestions[pick]);return}
    }
    const mod=e.ctrlKey||e.metaKey;
    if(mod&&e.code==='Semicolon'){e.preventDefault();e.stopPropagation();const iso=new Date(wallClock()).toISOString();setEdit(edit+(e.shiftKey?iso.slice(11,19):iso.slice(0,10)));return}
    // Ctrl+Enter puts what was typed into every selected cell; formulas move with each cell.
    if(mod&&e.key==='Enter'&&(r1!==r2||c1!==c2)&&edit!==null&&editAt.current.sheet===sheet?.id){e.preventDefault();e.stopPropagation();
      if(write(targets().map(t=>({...t,input:edit.startsWith('=')?offset(edit,t.r-r,t.c-c):edit})),editBase.current)){setEdit(null);focus()}return}
    if(e.key==='Enter'||e.key==='Tab'){e.preventDefault();e.stopPropagation();commit();move(e.key==='Enter'?(e.shiftKey?-1:1):0,e.key==='Tab'?(e.shiftKey?-1:1):0)}
    if(e.key==='Escape'){e.stopPropagation();setEdit(null);focus()}
    if(e.key==='F4'){e.preventDefault();setEdit(edit!.replace(/(\$?)([A-Za-z]{1,2})(\$?)(\d+)$/,(_,a,col,b,row)=>a&&b?col+'$'+row:b?'$'+col+row:a?col+row:'$'+col+'$'+row))}
  };
  const insertFunction=(n:string)=>{
    const above:number[]=[];for(let y=r-1;y>=0&&typeof value.value(y,c)==='number';y--)above.push(y);
    begin(`=${n}(${above.length&&['SUM','AVERAGE','COUNT','MAX','MIN'].includes(n)?colName(c)+(above[above.length-1]+1)+':'+colName(c)+r:''}`);
  };

  /* ---------- sheets ---------- */
  const pickSheet=(s:string)=>{commit();setCur(s);setSel([0,0,0,0]);if(grid.current){grid.current.scrollTop=0;grid.current.scrollLeft=0}};
  // Open a sheet this person added or duplicated as soon as the server has made it.
  const awaited=useRef<null|{known:Set<string>,name:string}>(null);
  const expect=(name:string)=>{awaited.current={known:new Set(sheets.map(s=>s.id)),name}};
  useEffect(()=>{const w=awaited.current,made=w&&sheets.find(s=>!w.known.has(s.id)&&s.name.startsWith(w.name));if(made){awaited.current=null;pickSheet(made.id)}},[sheets]);
  const addSheet=()=>{if(!can)return;let n=sheets.length+1;while(byName('Sheet'+n))n++;expect('Sheet'+n);send({type:'sheet.add',name:'Sheet'+n})};
  const duplicateSheet=(s:Sheet)=>{expect('Copy of '+s.name);send({type:'sheet.duplicate',sheet:s.id})};
  const deleteSheet=(s:Sheet)=>{if(!confirm(`Delete “${s.name}”? Edit > Undo brings it back.`))return;
    if(s.id===sheet?.id){const i=visibleSheets.findIndex(x=>x.id===s.id),next=visibleSheets[i+1]??visibleSheets[i-1];if(next)pickSheet(next.id)}
    else commit();
    send({type:'sheet.delete',sheet:s.id})};
  /** One place left or right among the tabs that are shown. */
  const shiftSheet=(s:Sheet,d:-1|1)=>{const next=visibleSheets[visibleSheets.findIndex(x=>x.id===s.id)+d];if(next)send({type:'sheet.move',sheet:s.id,to:sheets.findIndex(x=>x.id===next.id)})};
  const renameSheetPrompt=(s:Sheet)=>{const n=prompt('Sheet name',s.name)?.trim();if(n&&n!==s.name)send({type:'sheet.rename',sheet:s.id,name:n.slice(0,50)})};
  const sheetMenu=(s:Sheet):Item[]=>{const i=visibleSheets.findIndex(x=>x.id===s.id);return[
    {label:'Delete',off:!can||visibleSheets.length<2,run:()=>deleteSheet(s)},
    {label:'Duplicate',off:!can,run:()=>duplicateSheet(s)},{label:'Rename',off:!can,run:()=>renameSheetPrompt(s)},
    {label:'Change colour',off:!can,sub:[...['#5b2a86','#0f7c78','#b4540a','#2f6fb0','#a8326b'].map(x=>({label:x,icon:<i className="dot" style={{background:x}}/>,run:()=>send({type:'meta',sheet:s.id,patch:{color:x}})})),{label:'Reset',run:()=>send({type:'meta',sheet:s.id,patch:{color:null}})}]},
    {label:'Protect range',run:()=>{setCur(s.id);setPanel({k:'protect'})}},'-',
    {label:'Hide sheet',off:!can||visibleSheets.length<2,run:()=>send({type:'meta',sheet:s.id,patch:{hidden:true}})},'-',
    {label:'Move right',off:!can||i>=visibleSheets.length-1,run:()=>shiftSheet(s,1)},{label:'Move left',off:!can||i<1,run:()=>shiftSheet(s,-1)}]};

  /* ---------- files ---------- */
  const tableOf=(s:Sheet):Table=>{
    const ev=s.id===sheet!.id?value:calc.make(s),[mr,mc]=calc.info(s).used;
    if((mr+1)*(mc+1)>2000000)throw new Error('This sheet is too large to export.');
    const at=(axis:Sheet['layout']['rows'],map:Record<string,any>|undefined)=>Object.entries(map??{}).map(([k,v])=>[indexOf(axis,+k),v] as const).filter(x=>x[0]>=0);
    const rules=(list:any[]|undefined)=>(list??[]).flatMap(({range,...x})=>{const at=idsToRange(s,range);return at?[{...x,at}]:[]});
    const layout={valid:rules(s.meta.valid),cond:rules(s.meta.cond),colW:{},rowH:Object.fromEntries(at(s.layout.rows,s.meta.rowH)),hiddenR:at(s.layout.rows,s.meta.hiddenR).map(x=>x[0]),hiddenC:at(s.layout.cols,s.meta.hiddenC).map(x=>x[0]),freeze:s.meta.freeze};
    return{layout,name:s.name,merges:Object.values<any>(s.meta.merges??{}).flatMap(x=>{const at=idsToRange(s,x);return at?[at]:[]}),colW:Array.from({length:mc+1},(_,i)=>s.meta.colW?.[idAt(s.layout.cols,i)]),
      rows:Array.from({length:mr+1},(_,y)=>Array.from({length:mc+1},(_,x)=>{const v=getOn(s,y,x);return{input:v.input,style:v.style,value:v.input?ev(y,x):'',text:v.input?displayOn(ev,y,x,v.style):'',kind:v.input?ev.kind(y,x):undefined}}))};
  };
  // Excel cannot show WebP, so pictures are converted to PNG on the way out.
  const asPng=async(src:string)=>{const i=new Image();i.src=src;await i.decode();const c=document.createElement('canvas');c.width=i.naturalWidth;c.height=i.naturalHeight;c.getContext('2d')!.drawImage(i,0,0);return c.toDataURL('image/png')};
  const withPictures=async(s:Sheet):Promise<Table>=>{
    const t=tableOf(s),list:any[]=s.meta.images??[];if(!list.length)return t;
    const byIndex=(ids:any,sizes:Record<string,number>|undefined)=>Object.fromEntries(Array.from({length:1000},(_,i)=>[i,sizes?.[idAt(ids,i)]]).filter(x=>x[1]!==undefined));
    return{...t,moreColW:byIndex(s.layout.cols,s.meta.colW),rowH:byIndex(s.layout.rows,s.meta.rowH),images:await Promise.all(list.map(async p=>({...p,src:p.src.startsWith('data:image/webp')?await asPng(p.src):p.src})))};
  };
  const htmlTable=(t:Table)=>'<table>'+t.rows.map((row,y)=>'<tr>'+row.map((x,z)=>{
    const m=t.merges.find(m=>y>=m[0]&&y<=m[2]&&z>=m[1]&&z<=m[3]);if(m&&(m[0]!==y||m[1]!==z))return'';
    const s=x.style,css=[s.bold&&'font-weight:700',s.italic&&'font-style:italic',(s.underline||s.strike)&&`text-decoration:${s.underline?'underline ':''}${s.strike?'line-through':''}`,s.color&&`color:${s.color}`,s.bg&&`background:${s.bg}`,(s.align||(x.value!==''&&!Number.isNaN(Number(x.value))&&'right'))&&`text-align:${s.align||'right'}`].filter(Boolean).join(';');
    return`<td${m?` rowspan="${m[2]-m[0]+1}" colspan="${m[3]-m[1]+1}"`:''}${css?` style="${css}"`:''}>${escapeHtml(x.text)}</td>`}).join('')+'</tr>').join('')+'</table>';
  const page=(t:Table)=>`<!doctype html><meta charset="utf-8"><title>${escapeHtml(doc.title)}</title><style>body{font:11px 'IBM Plex Sans',sans-serif}table{border-collapse:collapse}td{border:1px solid #DDD9E3;padding:2px 6px;min-width:40px;white-space:pre-wrap;-webkit-print-color-adjust:exact;print-color-adjust:exact}@page{margin:12mm}</style><h3>${escapeHtml(doc.title)} — ${escapeHtml(t.name)}</h3>${htmlTable(t)}`;
  const exportAs=async(kind:'csv'|'tsv'|'html'|'xlsx')=>{
    try{
      setNote('Preparing download…');
      if(kind==='xlsx')download(doc.title+'.xlsx',await toXlsx(await Promise.all(sheets.map(withPictures)),Object.entries<any>(docMeta.names??{}).flatMap(([name,v])=>{const s=sheets.find(x=>x.id===v.sheet),at=s&&idsToRange(s,v.range);return at?[{name,sheet:s!.name,at}]:[]})),'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet');
      else{const t=tableOf(sheet!);download(`${doc.title} - ${t.name}.${kind}`,kind==='html'?page(t):'\uFEFF'+toDelimited(t.rows.map(x=>x.map(y=>y.text)),kind==='csv'?',':'\t'),kind==='html'?'text/html':'text/'+(kind==='csv'?'csv':'tab-separated-values'))}
      setNote('');
    }catch(e:any){setNote(e.message)}
  };
  const print=()=>{
    const f=document.createElement('iframe');f.className='printframe';f.title='Print';document.body.appendChild(f);
    try{f.srcdoc=page(tableOf(sheet!))}catch(e:any){setNote(e.message);f.remove();return}
    f.onload=()=>{f.contentWindow!.focus();f.contentWindow!.print();setTimeout(()=>f.remove(),60000)};
  };
  // Imports run across several renders: new sheets only appear once the server confirms them.
  const[pendingImport,setImport]=useState<{data:Imported,name:string}[]>([]);
  const uniqueName=(n:string,taken:string[])=>{let out=n.slice(0,45),i=2;while(taken.some(t=>t.toLowerCase()===out.toLowerCase()))out=`${n.slice(0,45)} ${i++}`;return out};
  const fillSheet=(s:Sheet,data:Imported,top:number,left:number,replace:boolean)=>{
    const h=data.cells.reduce((n,x)=>Math.max(n,x.r+1),0)+top,w=data.cells.reduce((n,x)=>Math.max(n,x.c+1),0)+left;
    if(h>size(s.layout.rows)||w>size(s.layout.cols)){setNote(`The sheet needs ${h} rows and ${w} columns. Add rows or columns first, or import as a new sheet.`);return false}
    const list=new Map<string,any>();
    if(replace)for(const[y,x]of calc.info(s).cells)list.set(y+','+x,{r:y,c:x,input:'',style:{},clear:true});
    for(const x of data.cells)list.set((x.r+top)+','+(x.c+left),{r:x.r+top,c:x.c+left,input:x.input,...(x.style||replace?{style:x.style??{},clear:true}:{})});
    // Replacing a sheet drops its range formatting; otherwise imported styles sit on top of it.
    if(s.meta.fmt?.length){if(replace)doc.send({type:'meta',sheet:s.id,patch:{fmt:null}});else for(const x of list.values())if(x.clear)x.style={...x.style,own:true}}
    doc.writeIds(s.id,[...list.values()].map(x=>({...x,r:idAt(s.layout.rows,x.r),c:idAt(s.layout.cols,x.c)})));
    if(data.merges.length)doc.send({type:'meta',sheet:s.id,patch:{merges:Object.fromEntries(data.merges.slice(0,200).map(m=>[uuid(),[idAt(s.layout.rows,m[0]),idAt(s.layout.cols,m[1]),idAt(s.layout.rows,m[2]),idAt(s.layout.cols,m[3])]]))}});
    const l=data.layout;
    if(l&&!top&&!left){
      const map=(axis:Sheet['layout']['rows'],list:[number,unknown][])=>Object.fromEntries(list.filter(x=>x[0]<size(axis)).map(([i,v])=>[idAt(axis,i),v]));
      const nums=(o:Record<number,number>)=>Object.entries(o).map(([i,v])=>[+i,v] as [number,unknown]),on=(a:number[])=>a.map(i=>[i,true] as [number,unknown]);
      doc.send({type:'meta',sheet:s.id,patch:{colW:map(s.layout.cols,nums(l.colW)),rowH:map(s.layout.rows,nums(l.rowH)),hiddenR:map(s.layout.rows,on(l.hiddenR)),hiddenC:map(s.layout.cols,on(l.hiddenC)),...(l.freeze&&{freeze:l.freeze})}});
      const fits=<T extends{at:number[]}>(list:T[]|undefined)=>(list??[]).filter(x=>x.at[2]<size(s.layout.rows)&&x.at[3]<size(s.layout.cols))
        .map(({at,...x})=>({...x,range:[idAt(s.layout.rows,at[0]),idAt(s.layout.cols,at[1]),idAt(s.layout.rows,at[2]),idAt(s.layout.cols,at[3])]}));
      const valid=fits(l.valid),cond=fits(l.cond);
      if(valid.length)doc.send({type:'meta',sheet:s.id,patch:{valid}});
      if(cond.length)doc.send({type:'meta',sheet:s.id,patch:{cond}});
    }
    if(data.pivot&&!top&&!left)doc.send({type:'meta',sheet:s.id,patch:{pivot:data.pivot}});
    else if(replace&&s.meta.pivot)doc.send({type:'meta',sheet:s.id,patch:{pivot:null}});
    if(data.images?.length&&!top&&!left)addImported(s,data.images,replace?[]:s.meta.images??[]);
    return true;
  };
  const addImported=async(s:Sheet,list:NonNullable<Imported['images']>,had:any[])=>{
    const out=[...had];let skipped=0;
    for(const p of list){
      if(out.length>=8){skipped++;continue}
      try{
        const bytes=typeof p.data==='string'?Uint8Array.from(atob(p.data.replace(/^data:[^,]*,/,'')),ch=>ch.charCodeAt(0)):new Uint8Array(p.data);
        const small=await smallImage(new File([bytes],'picture',{type:p.type}));
        out.push({id:uuid(),src:small.src,x:p.x,y:p.y,w:p.w,h:p.h});
      }catch{skipped++}
    }
    if(out.length>had.length)doc.send({type:'meta',sheet:s.id,patch:{images:out}});
    if(skipped)setNote(`${skipped} picture${skipped===1?' was':'s were'} not imported (unsupported type, too detailed, or over 8 per sheet).`);
  };
  const[pivot,setPivot]=useState<Range|null>(null);
  const openPivot=()=>{const x=dataRange();if(x[2]-x[0]<1){setNote('Select data with a header row first.');return}setPivot(x)};
  const createPivot=(o:any)=>{
    const x=pivot!,abs=(n:number)=>x[1]+n;
    try{
      const cells=pivotCells({sheet:sheet!.name,range:x,...o,row:abs(o.row),row2:o.row2===undefined?undefined:abs(o.row2),col:o.col===undefined?undefined:abs(o.col),val:abs(o.val),filter:o.filter&&{col:abs(o.filter.col),value:o.filter.value}},
        (y,z)=>{const v=value.value(y,z);return v instanceof Err?v.code:v},get(x[0]+1,abs(o.val)).style.format);
      const colId=(i:number)=>idAt(sheet!.layout.cols,abs(i));
      const saved={source:sheet!.id,range:toIds(x),row:colId(o.row),...(o.row2!==undefined&&{row2:colId(o.row2)}),...(o.col!==undefined&&{col:colId(o.col)}),val:colId(o.val),agg:o.agg,...(o.filter&&{filter:{col:colId(o.filter.col),value:o.filter.value}}),size:extentOf(cells)};
      runImport([{name:'Pivot table',cells,merges:[],pivot:saved}],'sheets');return null;
    }catch(e){return (e as Error).message}
  };
  const extentOf=(cells:{r:number,c:number}[]):[number,number]=>[cells.reduce((n,x)=>Math.max(n,x.r+1),0),cells.reduce((n,x)=>Math.max(n,x.c+1),0)];
  /** Rebuild the pivot table on this sheet, picking up new groups and rows added directly under the source. */
  const refreshPivot=()=>{
    const p=meta.pivot,source=sheets.find(s=>s.id===p?.source);
    const at=source&&idsToRange(source,p.range);
    if(!source||!at){setNote('The data behind this pivot table was removed. Create a new pivot table.');return}
    const col=(cid:number)=>{const i=indexOf(source.layout.cols,cid);if(i<at[1]||i>at[3])throw new Error('A column used by this pivot table was removed. Create a new pivot table.');return i};
    try{
      const[mr]=calc.info(source).used;let end=at[2];
      while(end+1<=mr&&Array.from({length:at[3]-at[1]+1},(_,i)=>getOn(source,end+1,at[1]+i).input).some(v=>v!==''))end++;
      const ev=calc.make(source);
      const cells=pivotCells({sheet:source.name,range:[at[0],at[1],end,at[3]],row:col(p.row),row2:p.row2===undefined?undefined:col(p.row2),col:p.col===undefined?undefined:col(p.col),val:col(p.val),agg:p.agg,filter:p.filter&&{col:col(p.filter.col),value:p.filter.value}},
        (y,z)=>{const v=ev.value(y,z);return v instanceof Err?v.code:v},getOn(source,at[0]+1,col(p.val)).style.format);
      const[h,w]=extentOf(cells),[oh,ow]=p.size;
      if(h>rows){setNote('This sheet needs more rows first.');return}
      if(w>cols){send({type:'axis.insert',sheet:sheet!.id,dim:'c',before:idAt(sheet!.layout.cols,cols-1),count:w-cols,after:true});setNote('Columns were added. Choose Refresh pivot table again.');return}
      if(cells.some(x=>(x.r>=oh||x.c>=ow)&&get(x.r,x.c).input!=='')&&!confirm('The pivot table has grown. Replace the cells in its way?'))return;
      const list=new Map<string,Write>();
      for(let y=0;y<Math.min(oh,rows);y++)for(let z=0;z<Math.min(ow,cols);z++)if(get(y,z).input!==''||Object.keys(get(y,z).style).length)list.set(y+','+z,{r:y,c:z,input:'',style:{},clear:true});
      for(const x of cells)list.set(x.r+','+x.c,{...x,clear:true});
      if(write([...list.values()]))patch({pivot:{...p,range:[p.range[0],p.range[1],idAt(source.layout.rows,end),p.range[3]],size:[h,w]}});
    }catch(err){setNote((err as Error).message)}
  };
  const runImport=async(data:Imported[],where:P.ImportWhere)=>{
    if(!data.length||!sheet)return;
    if(where==='sheets'){const taken=sheets.map(s=>s.name);const queue=data.map(d=>{const name=uniqueName(d.name,taken);taken.push(name);return{data:d,name}});for(const q of queue)send({type:'sheet.add',name:q.name});setImport(queue);return}
    const top=where==='append'?(doc.index(sheet.id).rows.size?extent()[0]+1:0):where==='cell'?r:0,left=where==='cell'?c:0;
    if(!fillSheet(sheet,where==='replaceSheet'?data[0]:{...data[0],layout:undefined},top,left,where==='replaceSheet'))throw new Error('The data does not fit this sheet. Import it as a new sheet.');
  };
  useEffect(()=>{
    const next=pendingImport[0];if(!next)return;const s=byName(next.name);if(!s)return;
    const needR=next.data.cells.reduce((n,x)=>Math.max(n,x.r+1),0),needC=next.data.cells.reduce((n,x)=>Math.max(n,x.c+1),0);
    if(needC>size(s.layout.cols)){send({type:'axis.insert',sheet:s.id,dim:'c',before:idAt(s.layout.cols,size(s.layout.cols)-1),count:Math.min(1000,needC-size(s.layout.cols)),after:true});setImport([...pendingImport]);return}
    if(needR<=size(s.layout.rows))fillSheet(s,next.data,0,0,false);
    else setNote(`“${next.name}” was not imported: it needs more than ${size(s.layout.rows).toLocaleString()} rows.`);
    setImport(pendingImport.slice(1));setCur(s.id);
  },[pendingImport,sheets]);

  /* ---------- live extras ---------- */
  useEffect(()=>{if(sheet)doc.presence({sheet:sheet.id,r:idAt(sheet.layout.rows,r),c:idAt(sheet.layout.cols,c),r2:idAt(sheet.layout.rows,sel[2]),c2:idAt(sheet.layout.cols,sel[3])})},[sel,sheet?.id,role,peers.length]);
  useEffect(()=>{api(`/documents/${id}/comments`).then(setComments).catch(()=>setComments([]))},[doc.commentTick]);
  useEffect(()=>{api('/documents').then(list=>setStarred(!!list.find((d:any)=>d.id===id)?.starred)).catch(()=>{})},[id]);
  useEffect(()=>{if(!role){setPanel(null);setPreview(null)}},[role]);
  const marked=new Set(comments.filter(x=>!x.resolved&&!x.parent_id&&x.sheet_id===sheet?.id).map(x=>x.row_id+','+x.col_id));

  const rename=()=>{const t=prompt('Name',doc.title)?.trim();if(t)api('/documents/'+id,'PATCH',{title:t}).then(()=>doc.setTitle(t)).catch(e=>setNote(e.message))};
  const goto=(path:string)=>{location.hash=path};
  const newDoc=()=>api('/documents','POST').then(x=>window.open('#doc='+x.id,'_blank')??goto('doc='+x.id)).catch(e=>setNote(e.message));
  const addLink=()=>{const u=prompt('Link address (https://…)',get(r,c).style.link??'https://');if(u===null)return;if(u&&!/^(https?:\/\/|mailto:)/i.test(u)){setNote('Links must start with https://, http:// or mailto:.');return}write([{r,c,style:{link:u},...(u&&!get(r,c).input?{input:u}:{})}])};
  const addNote=()=>{const v=prompt('Note',get(r,c).style.note??'');if(v!==null)write([{r,c,style:{note:v.slice(0,2000)}}])};
  const tickBox=()=>{patch({valid:[...valids.filter(x=>!overlaps(x.at,box)).map(({at:_,...x})=>x),{range:toIds(box),kind:'checkbox',strict:true}]});write(targets().filter(x=>!/^(true|false)$/i.test(get(x.r,x.c).input)).map(x=>({...x,input:'FALSE'})))};

  /* ---------- menus ---------- */
  const count=(n:number,w:string)=>n===1?w:`${n} ${w}s`;
  const rowsLabel=count(r2-r1+1,'row'),colsLabel=count(c2-c1+1,'column'),style=get(r,c).style,hasMerge=merges.some(m=>overlaps(m,box)),single=r1===r2&&c1===c2;
  const off=!can;
  const insertRows:Item[]=[{label:`Insert ${rowsLabel} above`,off,run:()=>structure('r',false)},{label:`Insert ${rowsLabel} below`,off,run:()=>structure('r',false,true)}];
  const insertCols:Item[]=[{label:`Insert ${colsLabel} to the left`,off,run:()=>structure('c',false)},{label:`Insert ${colsLabel} to the right`,off,run:()=>structure('c',false,true)}];
  const pasteSpecial:Item[]=[{label:'Values only',hint:'Ctrl+Shift+V',off,run:()=>menuPaste('values')},{label:'Format only',off,run:()=>menuPaste('format')},{label:'Formula only',off,run:()=>menuPaste('formula')},'-',{label:'Transposed',off,run:()=>menuPaste('transpose')},{label:'All except borders',off,run:()=>menuPaste('noborders')},'-',
    {label:'Column widths only',off,run:()=>pasteExtra('widths')},{label:'Data validation only',off,run:()=>pasteExtra('valid')},{label:'Conditional formatting only',off,run:()=>pasteExtra('cond')}];
  const borderMenu:Item[]=([['all','All borders'],['inner','Inner borders'],['outer','Outer borders'],['top','Top border'],['bottom','Bottom border'],['left','Left border'],['right','Right border'],['none','Clear borders']] as const).map(([k,label])=>({label,off,run:()=>borders(k)}));
  /* ---------- selection tools ---------- */
  // Hidden and filtered-out rows and columns are left alone by every tool.
  const shownRows=()=>Array.from({length:r2-r1+1},(_,i)=>r1+i).filter(y=>rowDim.size(y)),shownCols=()=>Array.from({length:c2-c1+1},(_,i)=>c1+i).filter(x=>colDim.size(x));
  const chosen=()=>{const out:string[]=[],xs=shownCols().filter(x=>x<=extent()[1]);for(const y of shownRows())if(y<=extent()[0])for(const x of xs){const v=get(y,x);out.push(v.input?value(y,x):'')}return out};
  const small=()=>{if((r2-r1+1)*(c2-c1+1)>20000){setNote('Select 20,000 cells or fewer for this.');return false}return true};
  const apply=(make:()=>tools.Put[])=>{if(small())write(make().filter(x=>rowDim.size(x.r)&&colDim.size(x.c)))};
  const stamp=(time:boolean)=>{const iso=new Date(wallClock()).toISOString();
    write([{r,c,input:time?iso.slice(11,19):iso.slice(0,10)}])};
  const fillLine=(down:boolean)=>apply(()=>tools.fill(get,box,down).map(x=>({...x,clear:true})));
  const reorder=(order:(n:number)=>number[])=>apply(()=>{const ys=shownRows();return tools.arrangeRows(get,ys,c1,c2,order(ys.length))});
  const showStats=()=>{if(!small())return;const s=tools.stats(chosen()),f=(v:number)=>v.toLocaleString(undefined,{maximumFractionDigits:4});
    window.alert(`Filled: ${s.filled}\nBlank: ${s.blank}\nUnique: ${s.unique}\nNumbers: ${s.numbers}\nSum: ${f(s.sum)}\nAverage: ${f(s.mean)}\nMedian: ${f(s.median)}\nMin: ${f(s.min)}\nMax: ${f(s.max)}\nStandard deviation: ${f(s.deviation)}`)};
  const showWords=()=>{if(!small())return;const n=tools.wordCount(chosen());window.alert(`Words: ${n.words}\nCharacters: ${n.characters}`)};
  const selectionCsv=()=>{if(!small())return;download('selection.csv','\uFEFF'+toDelimited(shownRows().map(y=>shownCols().map(x=>{const v=get(y,x);return v.input||value(y,x)!==''?displayOn(value,y,x,v.style):''})),','),'text/csv')};
  const toolMenu=[
    {label:'Fill down',hint:'Ctrl+D',off,run:()=>fillLine(true)},{label:'Fill right',hint:'Ctrl+R',off,run:()=>fillLine(false)},
    {label:'Insert today’s date',hint:'Ctrl+;',off,run:()=>stamp(false)},{label:'Insert current time',hint:'Ctrl+Shift+;',off,run:()=>stamp(true)},
    {label:'Change case',off,sub:([['upper','UPPERCASE'],['lower','lowercase'],['title','Title Case']] as const).map(([k,label])=>({label,run:()=>apply(()=>tools.changeCase(get,box,k))}))},
    {label:'Convert text to numbers',off,run:()=>apply(()=>tools.toNumbers(get,box))},
    {label:'Number the rows',off,run:()=>apply(()=>shownRows().map((y,i)=>({r:y,c:c1,input:String(i+1)})))},
    {label:'Reverse row order',off,run:()=>reorder(tools.reversed)},
    {label:'Shuffle rows',off,run:()=>reorder(n=>tools.shuffled(n))},
    {label:'Column statistics',run:showStats},{label:'Word count',run:showWords},{label:'Download selection as CSV',run:selectionCsv}];
  /* ---------- row and column groups ---------- */
  const groups=(meta.groups??[]).flatMap((g:any)=>{
    // Only the grouped direction matters, so deleting a row never loses a column group.
    const d:'r'|'c'=g.dim,axis=d==='r'?sheet!.layout.rows:sheet!.layout.cols,k=d==='r'?0:1,p=indexOf(axis,g.range[k]),q=indexOf(axis,g.range[k+2]);
    if(p<0||q<0)return[];
    const from=Math.min(p,q),to=Math.max(p,q),list=Array.from({length:to-from+1},(_,i)=>String(idAt(axis,from+i))),key=d==='r'?'hiddenR':'hiddenC';
    return[{id:g.id as string,dim:d,key,ids:list,closed:g.closed!==false&&list.every((x:string)=>meta[key]?.[x]),name:d==='r'?`Rows ${from+1}–${to+1}`:`Columns ${colName(from)}–${colName(to)}`}]});
  type Group=(typeof groups)[number];
  const addGroup=(dim:'r'|'c')=>{if((meta.groups??[]).length>=100){setNote('A sheet can hold up to 100 groups.');return}patch({groups:[...(meta.groups??[]),{id:String(Date.now()),dim,range:toIds(box),closed:false}]})};
  /** Is this row or column also inside another collapsed group? */
  const heldBy=(g:Group,x:string)=>groups.some((o:Group)=>o.id!==g.id&&o.dim===g.dim&&o.closed&&o.ids.includes(x));
  const toggleGroup=(g:Group)=>patch({[g.key]:Object.fromEntries(g.ids.map((x:string)=>[x,!g.closed||heldBy(g,x)?true:null])),
    groups:meta.groups.map((x:any)=>({...x,closed:x.id===g.id?!g.closed:!!groups.find((o:Group)=>o.id===x.id)?.closed}))});
  const removeGroup=(g:Group)=>patch({groups:meta.groups.filter((x:any)=>x.id!==g.id),...(g.closed?{[g.key]:Object.fromEntries(g.ids.filter((x:string)=>!heldBy(g,x)).map((x:string)=>[x,null]))}:{})});
  const groupMenu=[{label:'Group selected rows',off,run:()=>addGroup('r')},{label:'Group selected columns',off,run:()=>addGroup('c')},
    ...groups.map((g:Group)=>({label:'Ungroup '+g.name.toLowerCase(),off,run:()=>removeGroup(g)}))];
  /* ---------- emoji, pre-built tables, drawing ---------- */
  const emojiMenu=['😀','🙂','😂','😍','🤔','👍','👎','👏','🎉','✅','❌','⚠️','⭐','🔥','💡','📌','📅','💰','📈','📉'].map(x=>({label:x,run:()=>{if(edit!==null)setEdit(edit+x);else write([{r,c,input:get(r,c).input+x}])}}));
  const tableMenu=Object.values(TEMPLATES).map(t=>({label:t.name,run:()=>{
    const cells=templateCells(t).map(x=>({r:r+Number(x.r),c:c+Number(x.c),input:x.input.startsWith('=')?offset(x.input,r,c):x.input,style:x.style}));
    if(cells.some(x=>x.r>=rows||x.c>=cols)){setNote('There is not enough room for that table here.');return}
    if(cells.some(x=>get(x.r,x.c).input!=='')&&!confirm('Replace the data under the new table?'))return;
    const added=templateRules(t,r,c).filter(x=>x.range[2]<rows&&x.range[3]<cols);
    if(write(cells)&&added.length){
      const kept=valids.filter(x=>!added.some(a=>overlaps(x.at,a.range))).map(({at:_,...x})=>x);
      patch({valid:[...kept,...added.map(x=>({...x,range:toIds(x.range)}))].slice(-200)});
    }}}));
  const[drawing,setDrawing]=useState(false);
  const saveDrawing=(src:string,w:number,h:number)=>{
    if(images.length>=8)return'A sheet can hold up to 8 pictures.';
    if(src.length>200000)return'This drawing is too detailed to save. Clear part of it.';
    patch({images:[...images,{id:String(Date.now()),src,x:80,y:60,w:w*.66|0,h:h*.66|0}]});return null};
  const applyPattern=(p:string)=>{if(isDatePattern(p)&&targets().some(t=>{const v=value(t.r,t.c),st=get(t.r,t.c).style.format??'';
      return v!==''&&Number.isFinite(Number(v))&&!/date|time/.test(value.kind(t.r,t.c)??'')&&!(st==='date'||(st.startsWith('custom:')&&isDatePattern(st.slice(7))))}))
      window.alert('A date pattern cannot be applied to a plain number. The format was not changed.');
    else if(isPattern(p))format({format:'custom:'+p});else window.alert('Unsupported pattern. Use 0 # , . % and put words in double quotes. Date patterns use y, m, d, h, s and AM/PM.')};
  const customFormat=()=>{const p=window.prompt('Number or date pattern, e.g. #,##0.000, "Rs "#,##0 or dd/mm/yyyy',style.format?.startsWith('custom:')?style.format.slice(7):'#,##0.00');if(p===null)return;applyPattern(p)};
  const PRESETS:[string,string][]=[['Rupees','"Rs "#,##0.00'],['Thousands, no decimals','#,##0'],['Day/month/year','dd/mm/yyyy'],['Short month','d mmm yyyy'],['Long date','dddd, d mmmm yyyy'],['12-hour time','h:mm AM/PM']];
  const numberMenu:Item[]=[...NUMBER_FORMATS.map(([k,label,hint])=>({label,hint,off,check:(style.format??'auto')===k,run:()=>format({format:k})})),{label:'More formats',off,sub:PRESETS.map(([label,p])=>({label,off,check:style.format===CUSTOM+p,run:()=>applyPattern(p)}))},{label:'Custom number format…',off,check:!!style.format?.startsWith('custom:'),run:customFormat}];
  const alignMenu:Item[]=[...(['left','center','right'] as const).map(a=>({label:a==='center'?'Centre':a[0].toUpperCase()+a.slice(1),off,check:style.align===a,run:()=>format({align:a})})),'-',...(['top','middle','bottom'] as const).map(a=>({label:a[0].toUpperCase()+a.slice(1),off,check:(style.valign??'bottom')===a,run:()=>format({valign:a})}))];
  const wrapMenu:Item[]=(['overflow','wrap','clip'] as const).map(k=>({label:k[0].toUpperCase()+k.slice(1),off,check:(style.wrap??'overflow')===k,run:()=>format({wrap:k})}));
  const rotateMenu:Item[]=([[0,'None'],[45,'Tilt up'],[-45,'Tilt down'],['stack','Stack vertically'],[90,'Rotate up'],[-90,'Rotate down']] as const).map(([k,label])=>({label,off,check:(style.rotate??0)===k,run:()=>format({rotate:k})})).concat({label:'Custom angle…',off,check:false,run:()=>{const v=prompt('Angle from -90 to 90','30');if(v!==null&&Math.abs(+v)<=90)format({rotate:Math.round(+v)})}} as any);
  const sizeMenu:Item[]=SIZES.map(n=>({label:String(n),off,check:(style.size??10)===n,run:()=>format({size:n})}));
  const mergeMenu:Item[]=[{label:'Merge all',off:off||single,run:()=>merge('all')},{label:'Merge vertically',off:off||r1===r2,run:()=>merge('down')},{label:'Merge horizontally',off:off||c1===c2,run:()=>merge('across')},{label:'Unmerge',off:off||!hasMerge,run:unmerge}];
  const functionMenu:Item[]=[...FUNCTION_GROUPS[0][1].map(n=>({label:n,off,run:()=>insertFunction(n)})),'-',...FUNCTION_GROUPS.slice(1).map(([g,list])=>({label:g,off,sub:list.map(n=>({label:n,off,run:()=>insertFunction(n)}))}))];
  const freezeMenu:Item[]=[{label:'No rows',off,run:()=>freeze(0,meta.freeze?.[1]??0)},{label:'1 row',off,run:()=>freeze(1,meta.freeze?.[1]??0)},{label:'2 rows',off,run:()=>freeze(2,meta.freeze?.[1]??0)},{label:`Up to row ${r+1}`,off:off||r>19,run:()=>freeze(r+1,meta.freeze?.[1]??0)},'-',
    {label:'No columns',off,run:()=>freeze(meta.freeze?.[0]??0,0)},{label:'1 column',off,run:()=>freeze(meta.freeze?.[0]??0,1)},{label:'2 columns',off,run:()=>freeze(meta.freeze?.[0]??0,2)},{label:`Up to column ${colName(c)}`,off:off||c>9,run:()=>freeze(meta.freeze?.[0]??0,c+1)}];
  const hiddenSheets=sheets.filter(s=>s.meta.hidden);
  const hasHidden=Object.keys(meta.hiddenR??{}).length+Object.keys(meta.hiddenC??{}).length>0;
  const sentence=(t:string)=>t[0].toUpperCase()+t.slice(1);
  const deleteMenu:Item[]=[{label:'Values',hint:'Delete',off,run:clearValues},{label:sentence(delLabel('r')),off,run:()=>structure('r',true)},{label:sentence(delLabel('c')),off,run:()=>structure('c',true)},{label:'Notes',off,run:()=>write(targets().filter(x=>get(x.r,x.c).style.note).map(x=>({...x,style:{note:''}})))}];
  const sortMenu=(label:string,run:(asc:boolean)=>void,disabled:boolean):Item=>({label,off:disabled,sub:[{label:`By column ${colName(label==='Sort sheet'?c:c1)} (A to Z)`,run:()=>run(true)},{label:`By column ${colName(label==='Sort sheet'?c:c1)} (Z to A)`,run:()=>run(false)},...(label==='Sort range'?[{label:'Advanced sorting options…',run:()=>setPanel({k:'sort'})}]:[])]});
  const viewItems:Item[]=[
      {label:'Create new filter view…',run:()=>newView()},
      ...fv.mine.map(v=>({label:v.name,check:v.id===fv.active?.id,run:()=>fv.show(v.id)})),
      ...(fv.active?[{label:'Rename this view…',run:()=>{const n=window.prompt('Name for this filter view',fv.active!.name)?.trim().slice(0,60);if(n)fv.update(fv.active!.id,{name:n})}},
        {label:'Delete this view',run:()=>{if(confirm(`Delete the filter view “${fv.active!.name}”?`))fv.remove(fv.active!.id)}},
        {label:'Exit view',run:()=>fv.show('')}]:[]),
      // Views saved for everyone by an earlier version can be copied into your own list.
      ...((stored.views??[]) as any[]).map(v=>({label:'Copy shared view: '+v.name,run:()=>{fv.create(v.name,v.filter)}}))];
  const menus:[string,Item[]][]=[
    ['File',[{label:'New',sub:[{label:'Spreadsheet',run:newDoc}]},{label:'Open',run:()=>goto('')},{label:'Import',off,run:()=>setPanel({k:'import'})},{label:'Make a copy',run:()=>api(`/documents/${id}/copy`,'POST').then(x=>goto('doc='+x.id)).catch(e=>setNote(e.message))},'-',
      {label:'Share',off:role!=='owner',run:()=>setPanel({k:'share'})},{label:'Download',sub:[{label:'Microsoft Excel (.xlsx)',run:()=>exportAs('xlsx')},{label:'PDF (print to PDF)',run:print},{label:'Web page (.html)',run:()=>exportAs('html')},{label:'Comma-separated values (.csv)',run:()=>exportAs('csv')},{label:'Tab-separated values (.tsv)',run:()=>exportAs('tsv')}]},'-',
      {label:'Rename',off,run:rename},{label:'Move to bin',off:role!=='owner',run:()=>{if(confirm('Move this spreadsheet to the bin?'))api('/documents/'+id,'PATCH',{trashed:true}).then(()=>goto('')).catch(e=>setNote(e.message))}},'-',
      {label:'Version history',off,sub:[{label:'Name current version',run:()=>{const name=prompt('Version name')?.trim();if(name)api(`/documents/${id}/versions`,'POST',{name}).then(()=>setNote('Version saved.')).catch(e=>setNote(e.message))}},{label:'See version history',run:()=>setPanel({k:'versions'})}]},'-',
      {label:'Details',run:()=>setPanel({k:'details'})},{label:'Settings',off,run:()=>setPanel({k:'settings'})},'-',{label:'Print',hint:'Ctrl+P',run:print}]],
    ['Edit',[{label:'Undo',hint:'Ctrl+Z',off,run:()=>doc.history()},{label:'Redo',hint:'Ctrl+Y',off,run:()=>doc.history(true)},'-',{label:'Cut',hint:'Ctrl+X',off,run:()=>menuCopy(true)},{label:'Copy',hint:'Ctrl+C',run:()=>menuCopy(false)},{label:'Paste',hint:'Ctrl+V',off,run:()=>menuPaste('all')},{label:'Paste special',off,sub:pasteSpecial},'-',{label:'Move',off,sub:[...moveItems('r'),...moveItems('c')]},{label:'Delete',off,sub:[...deleteMenu,{label:'Cells and shift up',run:()=>shiftCellsOp('r',true)},{label:'Cells and shift left',run:()=>shiftCellsOp('c',true)}]},'-',{label:'Find and replace',hint:'Ctrl+H',run:()=>setPanel({k:'find'})}]],
    ['View',[{label:'Group',sub:groupMenu},{label:'Show',sub:[{label:'Formula bar',check:bar,run:()=>setBar(!bar)},{label:'Gridlines',check:lines,run:()=>setLines(!lines)},{label:'Formulae',hint:'Ctrl+`',check:formulas,run:()=>setFormulas(!formulas)},{label:'Protected ranges',check:showProtect,run:()=>setShowProtect(!showProtect)}]},{label:'Freeze',off,sub:freezeMenu},
      {label:'Hide and unhide',off,sub:[{label:`Hide ${rowsLabel}`,run:()=>hide('r',true)},{label:`Hide ${colsLabel}`,run:()=>hide('c',true)},{label:'Unhide all rows',off:!Object.keys(meta.hiddenR??{}).length,run:()=>hide('r',false)},{label:'Unhide all columns',off:!Object.keys(meta.hiddenC??{}).length,run:()=>hide('c',false)}]},
      {label:'Comments',sub:[{label:'Show markers',check:showComments,run:()=>setShowComments(!showComments)},{label:'Show all comments',run:()=>setPanel({k:'comments'})}]},'-',
      {label:'Hidden sheets',off:off||!hiddenSheets.length,sub:hiddenSheets.map(s=>({label:s.name,run:()=>send({type:'meta',sheet:s.id,patch:{hidden:null}})}))},'-',
      {label:'Zoom',sub:[50,75,90,100,125,150,200].map(z=>({label:z+'%',check:zoom===z/100,run:()=>setZoom(z/100)}))},{label:'Full screen',run:()=>{document.fullscreenElement?document.exitFullscreen():document.documentElement.requestFullscreen().catch(()=>setNote('Full screen is not available here.'))}}]],
    ['Insert',[{label:'Pivot table',off,run:openPivot},{label:'Image',off,run:()=>insertImage()},{label:'Drawing',off,run:()=>setDrawing(true)},{label:'Pre-built tables',off,sub:tableMenu},{label:'Emoji',off,sub:emojiMenu},{label:'Cells',off,sub:[{label:'Insert cells and shift right',run:()=>shiftCellsOp('c',false)},{label:'Insert cells and shift down',run:()=>shiftCellsOp('r',false)}]},{label:'Rows',off,sub:insertRows},{label:'Columns',off,sub:insertCols},{label:'Sheet',hint:'Shift+F11',off,run:addSheet},'-',{label:'Chart',off,run:addChart},'-',{label:'Function',off,sub:functionMenu},{label:'Link',hint:'Ctrl+K',off,run:addLink},'-',
      {label:'Tick box',off,run:tickBox},{label:'Drop-down',off,run:()=>setPanel({k:'valid'})},'-',{label:'Comment',hint:'Ctrl+Alt+M',off:role==='viewer',run:()=>setPanel({k:'comments'})},{label:'Note',hint:'Shift+F2',off,run:addNote}]],
    ['Format',[{label:'Number',off,sub:numberMenu},{label:'Text',off,sub:[['bold','Bold','Ctrl+B'],['italic','Italic','Ctrl+I'],['underline','Underline','Ctrl+U'],['strike','Strikethrough','Alt+Shift+5']].map(([k,label,hint])=>({label,hint,off,check:!!style[k],run:()=>toggle(k)}))},
      {label:'Alignment',off,sub:alignMenu},{label:'Wrapping',off,sub:wrapMenu},{label:'Rotation',off,sub:rotateMenu},'-',{label:'Font size',off,sub:sizeMenu},{label:'Merge cells',off,sub:mergeMenu},{label:'Borders',off,sub:borderMenu},'-',
      {label:'Conditional formatting',off,run:()=>setPanel({k:'cond'})},{label:'Alternating colours',off,run:()=>setPanel({k:'bands'})},'-',{label:'Clear formatting',hint:'Ctrl+\\',off,run:clearFormat}]],
    ['Data',[{label:'Tools',sub:toolMenu},...(meta.pivot?[{label:'Refresh pivot table',off,run:refreshPivot}]:[]),'-',sortMenu('Sort sheet',sortSheet,off),sortMenu('Sort range',sortRange,off||single),'-',{label:meta.filter?'Remove filter':'Create a filter',off,run:toggleFilter},{label:'Filter views',sub:viewItems},'-',{label:'Protect sheets and ranges',run:()=>setPanel({k:'protect'})},{label:'Named ranges',run:()=>setPanel({k:'names'})},'-',
      {label:'Data validation',off,run:()=>setPanel({k:'valid'})},{label:'Data clean-up',off,sub:[{label:'Remove duplicates',run:()=>cleanup('dupes')},{label:'Trim whitespace',run:()=>cleanup('trim')}]},{label:'Split text to columns',off,run:()=>cleanup('split')}]],
    ['Help',[{label:'Search the menus',hint:'Alt+/',run:()=>{setSearch('');setPanel({k:'search'})}},{label:'Function list',run:()=>setPanel({k:'functions'})},{label:'Keyboard shortcuts',hint:'Ctrl+/',run:()=>setPanel({k:'shortcuts'})}]],
  ];
  const cellMenu=(head?:'r'|'c'):Item[]=>[
    {label:'Cut',hint:'Ctrl+X',off,run:()=>menuCopy(true)},{label:'Copy',hint:'Ctrl+C',run:()=>menuCopy(false)},{label:'Paste',hint:'Ctrl+V',off,run:()=>menuPaste('all')},{label:'Paste special',off,sub:pasteSpecial},'-',
    ...(head!=='c'?insertRows:[]),...(head!=='r'?insertCols:[]),
    ...(head!=='c'?[{label:`Delete ${delLabel('r')}`,off,run:()=>structure('r',true)}]:[]),...(head!=='r'?[{label:`Delete ${delLabel('c')}`,off,run:()=>structure('c',true)}]:[]),
    ...(head?[]:[{label:'Delete cells',off,sub:[{label:'Shift cells up',run:()=>shiftCellsOp('r',true)},{label:'Shift cells left',run:()=>shiftCellsOp('c',true)}]}]),
    ...(head?[...moveItems(head),{label:`Hide ${head==='r'?rowsLabel:colsLabel}`,off,run:()=>hide(head,true)},...(hasHidden?[{label:`Unhide all ${head==='r'?'rows':'columns'}`,off,run:()=>hide(head,false)}]:[]),
      {label:`Resize ${head==='r'?rowsLabel:colsLabel}…`,off,run:()=>{const v=Number(prompt('Size in pixels',head==='r'?'24':'100'));if(v>=(head==='r'?16:20))resize(head,head==='r'?r1:c1,Math.min(head==='r'?600:1000,Math.round(v)))}},
      ...(head==='c'?[{label:'Fit to data',off,run:()=>autofit('c',c1)},sortMenu('Sort sheet',sortSheet,off)]:[])]:[{label:'Clear contents',off,run:clearValues}]),'-',
    {label:meta.filter?'Remove filter':'Create a filter',off,run:toggleFilter},{label:'Merge cells',off:off||single,sub:mergeMenu},{label:'Comment',off:role==='viewer',run:()=>setPanel({k:'comments'})},{label:'Note',off,run:addNote},{label:'Link',off,run:addLink},{label:'Data validation',off,run:()=>setPanel({k:'valid'})}];

  /* ---------- keyboard ---------- */
  const key=(e:React.KeyboardEvent)=>{
    if(edit!==null||((e.target as HTMLElement).tagName==='INPUT'&&(e.target as HTMLInputElement).type!=='checkbox'))return;
    if(e.key===' '&&!e.shiftKey&&!e.ctrlKey&&!e.metaKey&&!e.altKey&&rule(r,c)?.kind==='checkbox'){e.preventDefault();
      const next=get(r,c).input.toUpperCase()==='TRUE'?'FALSE':'TRUE';
      write(targets().filter(t=>rule(t.r,t.c)?.kind==='checkbox').map(t=>({...t,input:next})));return}
    if(e.key==='Escape'&&painter){setPainter(null);return}
    // Enter on a selected cell opens it; a focused button or list inside the grid keeps its own Enter.
    if(e.key==='Enter'){if((e.target as HTMLElement).closest('button,select,textarea'))return;
      if(!e.shiftKey&&!e.ctrlKey&&!e.metaKey&&!e.altKey&&can){e.preventDefault();if(!e.repeat)begin(get(r,c).input);return}}
    const d=({ArrowUp:[-1,0],ArrowDown:[1,0],ArrowLeft:[0,-1],ArrowRight:[0,1],Tab:[0,e.shiftKey?-1:1],Enter:[e.shiftKey?-1:1,0]} as Record<string,number[]>)[e.key];
    const mod=e.ctrlKey||e.metaKey,k=e.key.toLowerCase(),styleKey=({b:'bold',i:'italic',u:'underline'} as Record<string,string>)[k],stop=()=>e.preventDefault();
    const shiftFormat=mod&&e.shiftKey?({Digit1:'number',Digit2:'time',Digit3:'date',Digit4:'currency',Digit5:'percent',Digit6:'scientific'} as Record<string,string>)[e.code]:undefined;
    const align=mod&&e.shiftKey?({l:'left',e:'center',r:'right'} as Record<string,string>)[k]:undefined;
    if(shiftFormat){stop();format({format:shiftFormat})}
    else if(align){stop();format({align})}
    else if(mod&&e.altKey&&e.code==='Equal'){stop();if(can)structure(wholeCols&&!wholeRows?'c':'r',false)}
    else if(mod&&e.altKey&&e.code==='Minus'){stop();if(can)structure(wholeCols&&!wholeRows?'c':'r',true)}
    else if(e.altKey&&!mod&&(e.key==='ArrowUp'||e.key==='ArrowDown')){stop();const i=visibleSheets.findIndex(s=>s.id===sheet?.id),next=visibleSheets[i+(e.key==='ArrowDown'?1:-1)];if(next)pickSheet(next.id)}
    else if(d){stop();if(mod&&e.key.startsWith('Arrow'))jump(d[0],d[1],e.shiftKey);else move(d[0],d[1],e.shiftKey&&e.key.startsWith('Arrow'))}
    else if(e.key==='F2'){stop();e.shiftKey?addNote():begin(get(r,c).input)}
    else if(e.key==='F11'&&e.shiftKey){stop();addSheet()}
    else if(e.key==='Delete'||e.key==='Backspace'){stop();clearValues()}
    else if(e.key==='Home'){stop();const y=mod?0:r;setSel([y,0,y,0]);scrollTo(y,0)}
    else if(e.key==='PageDown'||e.key==='PageUp'){stop();const n=Math.max(1,Math.floor(grid.current!.clientHeight/HH/zoom)-2),y=Math.max(0,Math.min(rows-1,r+(e.key==='PageDown'?n:-n)));setSel([y,c,y,c]);scrollTo(y,c)}
    else if(mod&&e.altKey&&k==='m'){stop();setPanel({k:'comments'})}
    else if(e.altKey&&e.shiftKey&&e.code==='Digit5'){stop();toggle('strike')}
    else if(e.altKey&&e.key==='/'){stop();setSearch('');setPanel({k:'search'})}
    else if(mod&&k==='d'){stop();fillLine(true)}
    else if(mod&&k==='r'&&!e.shiftKey){stop();fillLine(false)}
    else if(mod&&e.code==='Semicolon'){stop();stamp(e.shiftKey)}
    else if(mod&&k==='z'){stop();doc.history(e.shiftKey)}
    else if(mod&&k==='y'){stop();doc.history(true)}
    else if(mod&&k==='a'){stop();setSel([0,0,rows-1,cols-1])}
    else if(mod&&e.key===' '){stop();setSel([0,c1,rows-1,c2])}
    else if(e.shiftKey&&e.key===' '){stop();setSel([r1,0,r2,cols-1])}
    else if(mod&&(k==='h'||k==='f')){stop();setPanel({k:'find'})}
    else if(mod&&k==='k'){stop();addLink()}
    else if(mod&&k==='p'){stop();print()}
    else if(mod&&k==='v'&&e.shiftKey){pasteMode.current='values'}
    else if(mod&&e.key==='\\'){stop();clearFormat()}
    else if(mod&&e.key==='`'){stop();setFormulas(!formulas)}
    else if(mod&&e.key==='/'){stop();setPanel({k:'shortcuts'})}
    else if(mod&&styleKey){stop();toggle(styleKey)}
    else if(e.key.length===1&&!mod&&!e.altKey){stop();begin(e.key)}
  };

  /* ---------- mouse ---------- */
  const down=(y:number,x:number,e:React.MouseEvent)=>{
    if(e.button!==0)return;
    if((e.target as HTMLElement).closest('input,button,.auto'))return;
    if(edit!==null){
      if(y===r&&x===c)return;
      // While typing a formula, clicking another cell inserts its reference.
      if(edit.startsWith('=')&&/[=(,+\-*/&<>^:]\s*$/.test(edit)){e.preventDefault();drag.current={k:'ref',to:[y,x],base:edit};setEdit(edit+colName(x)+(y+1));return}
    }
    commit();setPop(null);
    drag.current={k:'select'};setSel(e.shiftKey?[r,c,y,x]:[y,x,y,x]);
    e.preventDefault();focus();
  };
  const dropRange=(b:Range,to:Range)=>{
    if(to[0]===b[0]&&to[1]===b[1])return;
    for(let r=to[0];r<=to[2];r++)for(let c=to[1];c<=to[3];c++)if((r<b[0]||r>b[2]||c<b[1]||c>b[3])&&get(r,c).input!==''){if(!confirm('Replace the data in the destination cells?'))return;r=to[2];break}
    send({type:'range.move',sheet:sheet!.id,range:toIds(b),to:toIds(to).slice(0,2)});setSel([to[0],to[1],to[2],to[3]]);
  };
  const enter=(y:number,x:number,e:React.MouseEvent)=>{
    const d=drag.current;if(!d||!(e.buttons&1))return;
    if(d.k==='select')setSel(s=>[s[0],s[1],y,x]);
    if(d.k==='ref')setEdit(d.base+a1([Math.min(y,d.to![0]),Math.min(x,d.to![1]),Math.max(y,d.to![0]),Math.max(x,d.to![1])]));
    if(d.k==='move'||d.k==='fill')track(y,x);
  };
  const header=(dim:'r'|'c',i:number,e:React.MouseEvent)=>{
    if(e.button!==0)return;e.preventDefault();commit();
    if(i<0){setSel([0,0,rows-1,cols-1]);focus();return}
    drag.current={k:dim==='r'?'rows':'cols'};
    if(dim==='c')setSel(e.shiftKey?[0,c,rows-1,i]:[0,i,rows-1,i]);else setSel(e.shiftKey?[r,0,i,cols-1]:[i,0,i,cols-1]);
    focus();
  };
  const headerEnter=(dim:'r'|'c',i:number,e:React.MouseEvent)=>{const d=drag.current;if(!(e.buttons&1)||!d)return;if(d.k===(dim==='r'?'rows':'cols'))setSel(s=>dim==='r'?[s[0],0,i,cols-1]:[0,s[1],rows-1,i])};
  const context=(e:React.MouseEvent,y:number,x:number,head?:'r'|'c')=>{
    e.preventDefault();commit();
    const within=head==='r'?wholeRows&&y>=picked[0]&&y<=picked[2]:head==='c'?wholeCols&&x>=picked[1]&&x<=picked[3]:inside(box,y,x);
    if(!within)setSel(head==='r'?[y,0,y,cols-1]:head==='c'?[0,x,rows-1,x]:[y,x,y,x]);
    setPop({x:e.clientX,y:e.clientY,cell:true,head});
  };

  /* ---------- one cell ---------- */
  const view=(y:number,x:number):CellView=>{
    const v=get(y,x),spilled=v.input===''?value(y,x):'';
    const shown=formulas&&v.input.startsWith('=')?v.input:v.input||spilled!==''?displayOn(value,y,x,v.style):'';
    let s:any=v.style;
    if(bands&&inside(bands,y,x)&&!s.bg)s={...s,bg:y===bands[0]?meta.bands.header:(y-bands[0])%2?meta.bands.a:meta.bands.b};
    const cs=conds.length?condStyle(y,x):undefined;if(cs)s={...s,...cs};
    const rl=valids.length?rule(y,x):undefined,extra:React.ReactNode[]=[];let title:string|undefined=v.style.note,cls='',out:string=shown;
    if(shown!==''&&!formulas){const t=value.value(y,x);if(typeof t==='number'){cls+=' num';if(!s.align)s={...s,align:'right'}}else if(typeof t==='boolean'&&!s.align)s={...s,align:'center'}}
    if(rl){
      if(rl.kind==='checkbox'&&/^(true|false)$/i.test(v.input)){out='';s={...s,align:s.align??'center'};extra.push(<input key="cb" type="checkbox" aria-label={'Tick box '+colName(x)+(y+1)} disabled={!can} checked={v.input.toUpperCase()==='TRUE'} onChange={e=>write([{r:y,c:x,input:e.target.checked?'TRUE':'FALSE'}])}/>)}
      else if(rl.kind==='list')extra.push(<button key="dd" className="dd" aria-label={'Options for '+colName(x)+(y+1)} disabled={!can} onClick={e=>setPop({x:e.clientX,y:e.clientY,items:[...rl.values.map((o:string)=>({label:o,check:o===v.input,run:()=>write([{r:y,c:x,input:o}])})),'-',{label:'Clear',run:()=>write([{r:y,c:x,input:''}])}]})}>▾</button>);
      if(!valid(rl,v.input)){cls+=' invalid';title='Invalid value for the data validation rule'}
    }
    if(filterAt&&y===filterAt[0]&&x>=filterAt[1]&&x<=filterAt[3]){const active=!!meta.filter.cols[idAt(sheet!.layout.cols,x)];
      extra.push(<button key="f" className={'fbtn'+(active?' active':'')} aria-label={'Filter column '+colName(x)} onMouseDown={e=>e.stopPropagation()} onClick={e=>setPop({x:e.clientX,y:e.clientY,filter:x})}><I.ListFilter size={12}/></button>)}
    if(showComments&&marked.size&&marked.has(idAt(sheet!.layout.rows,y)+','+idAt(sheet!.layout.cols,x))){cls+=' commented';extra.push(<button key="c" className="cmark" aria-label={'Comments on '+colName(x)+(y+1)} onClick={()=>setPanel({k:'comments'})}/>)}
    if(v.style.link&&/^(https?:\/\/|mailto:)/i.test(v.style.link))extra.push(<a key="l" className="olink" href={v.style.link} target="_blank" rel="noopener noreferrer" title={v.style.link} aria-label={'Open link in '+colName(x)+(y+1)} onMouseDown={e=>e.stopPropagation()}><I.ExternalLink size={11}/></a>);
    if(v.style.note)cls+=' noted';
    if(showProtect&&protects.some(p=>inside(p.at,y,x)))cls+=' locked';
    for(const p of peers){const q=p.sel;if(!q||q.sheet!==sheet!.id)continue;
      if(q.r===idAt(sheet!.layout.rows,y)&&q.c===idAt(sheet!.layout.cols,x)){cls+=' remote';title=p.name}
      else if(q.r2!==undefined){const at=idsToRange(sheet!,[q.r,q.c,q.r2,q.c2!]);if(at&&inside([Math.min(at[0],at[2]),Math.min(at[1],at[3]),Math.max(at[0],at[2]),Math.max(at[1],at[3])],y,x))cls+=' remote-in'}}
    if(fillTo&&inside(fillTo,y,x)&&!inside(box,y,x))cls+=' filling';
    return{text:out,style:s,cls,title,extra};
  };
  const assist=edit!==null&&(suggestions.length>0||(openFn&&HINTS[openFn]))?<div className="auto" onMouseDown={e=>e.preventDefault()}>
    {suggestions.map((n,i)=><button key={n} aria-current={i===pick} onClick={()=>accept(n)}>{n}</button>)}{!suggestions.length&&<small>{HINTS[openFn!]}</small>}</div>:null;
  const editor=edit!==null?<><input autoFocus aria-label="Edit cell" value={edit} onFocus={e=>{const n=e.target.value.length;e.target.setSelectionRange(n,n)}} onChange={e=>setEdit(e.target.value)} onKeyDown={editKey}/>{assist}</>:null;

  /* ---------- summary of the selection ---------- */
  let summary='';
  if(sheet&&!single){const list=calc.info(sheet).cells.filter(x=>inside(box,x[0],x[1])&&x[2].input!==''&&rowDim.size(x[0]));
    if(list.length>1&&list.length<=20000){const n=list.map(x=>value.value(x[0],x[1])).filter((v):v is number=>typeof v==='number'),sum=n.reduce((a,b)=>a+b,0),f=(v:number)=>Number(v.toPrecision(12)).toLocaleString(locale);
      summary=n.length>1?`Sum: ${f(sum)} · Average: ${f(sum/n.length)} · Min: ${f(n.reduce((a,b)=>Math.min(a,b)))} · Max: ${f(n.reduce((a,b)=>Math.max(a,b)))} · Count: ${list.length}`:`Count: ${list.length}`}}

  const ctx:Ctx={id,title:doc.title,role,can,sheet:sheet!,sheets,docMeta,box,cursor:[r,c],rows,cols,get,text,value:(y,x)=>value.value(y,x),extent,a1,parseA1,toIds,fromIds,write,patch,send,select,setNote};
  const close=()=>{setPanel(null);focus()};
  const charts:ChartSpec[]=meta.charts??[];
  type Pic={id:string,src:string,x:number,y:number,w:number,h:number};
  const images:Pic[]=meta.images??[];
  const insertImage=()=>{const i=document.createElement('input');i.type='file';i.accept='image/png,image/jpeg,image/webp';i.onchange=async()=>{const file=i.files?.[0];if(!file)return;
    try{if(images.length>=8)throw new Error('A sheet can hold up to 8 pictures.');
      const p=await smallImage(file),k=Math.min(1,400/p.width);patch({images:[...images,{id:crypto.randomUUID?.()??String(Date.now()),src:p.src,x:40,y:40,w:Math.max(20,Math.round(p.width*k)),h:Math.max(20,Math.round(p.height*k))}]})}
    catch(e){setNote((e as Error).message)}};i.click()};
  const objectMenu=(key:'images'|'charts',list:any[],item:any)=>(e:React.MouseEvent)=>{
    e.preventDefault();e.stopPropagation();if(!can)return;
    const rest=list.filter(x=>x.id!==item.id),save=(next:any[])=>patch({[key]:next});
    setPop({x:e.clientX,y:e.clientY,items:[
      {label:'Bring to front',run:()=>save([...rest,item])},{label:'Send to back',run:()=>save([item,...rest])},
      {label:'Duplicate',off:list.length>=(key==='images'?8:30),run:()=>save([...list,{...item,id:uuid(),x:item.x+20,y:item.y+20}])},
      {label:'Delete',run:()=>save(rest)}]});
  };
  const dragImage=(pic:Pic,size:boolean)=>(e:React.PointerEvent)=>{
    if(!can||e.button!==0)return;e.preventDefault();e.stopPropagation();
    const el=(e.target as HTMLElement).closest('.chart') as HTMLElement,sx=e.clientX,sy=e.clientY;let next={x:pic.x,y:pic.y,w:pic.w,h:pic.h};
    const mv=(ev:PointerEvent)=>{const dx=(ev.clientX-sx)/zoom,dy=(ev.clientY-sy)/zoom,fit=(n:number)=>Math.round(Math.max(20,Math.min(2000,n)));
      next=size?{...next,w:fit(pic.w+dx),h:fit(pic.h+dy)}:{...next,x:Math.max(0,Math.round(pic.x+dx)),y:Math.max(0,Math.round(pic.y+dy))};
      Object.assign(el.style,{left:next.x+'px',top:next.y+'px',width:next.w+'px',height:next.h+'px'})};
    const up=()=>{removeEventListener('pointermove',mv);removeEventListener('pointerup',up);removeEventListener('pointercancel',up);if(next.x!==pic.x||next.y!==pic.y||next.w!==pic.w||next.h!==pic.h)patch({images:images.map(c=>c.id===pic.id?{...c,...next}:c)})};
    addEventListener('pointermove',mv);addEventListener('pointerup',up);addEventListener('pointercancel',up);
  };
  const dragChart=(spec:ChartSpec,size:boolean)=>(e:React.PointerEvent)=>{
    if(!can||e.button!==0)return;e.preventDefault();e.stopPropagation();
    const el=(e.target as HTMLElement).closest('.chart') as HTMLElement,sx=e.clientX,sy=e.clientY;let next={x:spec.x,y:spec.y,w:spec.w,h:spec.h};
    const mv=(ev:PointerEvent)=>{const dx=(ev.clientX-sx)/zoom,dy=(ev.clientY-sy)/zoom;
      next=size?{...next,w:Math.round(Math.max(150,Math.min(2000,spec.w+dx))),h:Math.round(Math.max(100,Math.min(2000,spec.h+dy)))}:{...next,x:Math.max(0,Math.round(spec.x+dx)),y:Math.max(0,Math.round(spec.y+dy))};
      Object.assign(el.style,{left:next.x+'px',top:next.y+'px',width:next.w+'px',height:next.h+'px'})};
    const up=()=>{removeEventListener('pointermove',mv);removeEventListener('pointerup',up);removeEventListener('pointercancel',up);if(next.x!==spec.x||next.y!==spec.y||next.w!==spec.w||next.h!==spec.h)patch({charts:charts.map(c=>c.id===spec.id?{...c,...next}:c)})};
    addEventListener('pointermove',mv);addEventListener('pointerup',up);addEventListener('pointercancel',up);
  };
  const found=panel?.k==='search'?menus.flatMap(([m,items])=>flatten(items,m+' › ')).filter(x=>x.label.toLowerCase().includes(search.toLowerCase())).slice(0,30):[];
  const tool=(label:string,Icon:I.LucideIcon,run:()=>void,pressed?:boolean,disabled=off)=><button type="button" aria-label={label} title={label} aria-pressed={pressed} disabled={disabled} onClick={run}><Icon size={16}/></button>;
  return <div className="editor">
    <header className="title"><a href="#" aria-label="Back to home"><I.Table2 size={28}/></a>
      <div><div className="titleline"><button className="name" disabled={!can} onClick={rename}>{doc.title}</button>
          <button aria-label="Star" aria-pressed={starred} onClick={()=>api('/documents/'+id,'PATCH',{starred:!starred}).then(()=>setStarred(!starred))}><I.Star size={15} fill={starred?'#5B2A86':'none'}/></button>
          <small aria-live="polite">{role?doc.saving?'Saving…':'Saved':''}</small></div>
        <nav aria-label="Menus">{menus.map(([m,items])=><Drop key={m} label={m} items={items} className="menubtn" disabled={!role}>{m}</Drop>)}</nav></div>
      <span className="right">{peers.map(p=><b className="peer" key={p.key} title={p.name+' is here'}>{p.name[0].toUpperCase()}</b>)} {role}
        {tool('Version history',I.History,()=>setPanel({k:'versions'}),panel?.k==='versions',off)}{tool('Comments',I.MessageSquare,()=>setPanel(panel?.k==='comments'?null:{k:'comments'}),panel?.k==='comments',!role)}
        {role==='owner'&&<button className="primary share" onClick={()=>setPanel({k:'share'})}><I.Users size={15}/> Share</button>}</span></header>
    <div className="tools" role="toolbar">
      {tool('Search the menus',I.Search,()=>{setSearch('');setPanel({k:'search'})},undefined,!role)}{tool('Undo',I.Undo2,()=>doc.history())}{tool('Redo',I.Redo2,()=>doc.history(true))}{tool('Print',I.Printer,print,undefined,!role)}<button type="button" aria-label="Paint format" title="Paint format (double-click to keep it on)" aria-pressed={!!painter} disabled={off} onClick={togglePainter}
        onDoubleClick={()=>{if(tooBig())return;paintLock.current=true;setPainter(Array.from({length:r2-r1+1},(_,i)=>Array.from({length:c2-c1+1},(_,j)=>get(r1+i,c1+j).style??{})));focus()}}><I.PaintRoller size={16}/></button>
      <select aria-label="Zoom" value={zoom} onChange={e=>setZoom(+e.target.value)}>{[.5,.75,.9,1,1.25,1.5,2].map(z=><option key={z} value={z}>{z*100}%</option>)}</select><i/>
      <Drop label="Filter view" items={viewItems} disabled={!role} className={'viewbtn'+(fv.active?' on':'')}><I.ListFilterPlus size={16}/><span>{fv.active?fv.active.name:'Filter view'}</span></Drop><i/>
      {tool('Format as currency',I.DollarSign,()=>format({format:'currency'}))}{tool('Format as percent',I.Percent,()=>format({format:'percent'}))}{tool('Decrease decimal places',I.ArrowLeftToLine,()=>decimals(-1))}{tool('Increase decimal places',I.ArrowRightToLine,()=>decimals(1))}
      <select aria-label="Number format" disabled={!can} value={style.format??'auto'} onChange={e=>format({format:e.target.value})}>{NUMBER_FORMATS.map(([k,l])=><option key={k} value={k}>{l}</option>)}{style.format?.startsWith('custom:')&&<option value={style.format}>{style.format.slice(7)}</option>}</select><i/>
      <select aria-label="Font" disabled={!can} value={style.font??'IBM Plex Sans'} onChange={e=>format({font:e.target.value})}>{FONTS.map(f=><option key={f}>{f}</option>)}</select>
      <select aria-label="Font size" disabled={!can} value={style.size??10} onChange={e=>format({size:+e.target.value})}>{SIZES.map(n=><option key={n}>{n}</option>)}</select><i/>
      {tool('Bold',I.Bold,()=>toggle('bold'),!!style.bold)}{tool('Italic',I.Italic,()=>toggle('italic'),!!style.italic)}{tool('Underline',I.Underline,()=>toggle('underline'),!!style.underline)}{tool('Strikethrough',I.Strikethrough,()=>toggle('strike'),!!style.strike)}
      <label title="Text colour"><I.Baseline size={16}/><input type="color" aria-label="Text colour" disabled={!can} value={style.color??'#1e1b24'} onChange={e=>format({color:e.target.value})}/></label>
      <label title="Fill colour"><I.PaintBucket size={16}/><input type="color" aria-label="Fill colour" disabled={!can} value={style.bg??'#ffffff'} onChange={e=>format({bg:e.target.value})}/></label>
      <Drop label="Borders" items={borderMenu} disabled={off}><I.Grid2x2 size={16}/></Drop><Drop label="Merge cells" items={mergeMenu} disabled={off}><I.Combine size={16}/></Drop><i/>
      {([['left',I.AlignLeft],['center',I.AlignCenter],['right',I.AlignRight]] as const).map(([a,Icon])=><button key={a} aria-label={'Align '+a} title={'Align '+a} aria-pressed={style.align===a} disabled={!can} onClick={()=>format({align:a})}><Icon size={16}/></button>)}
      <Drop label="Vertical align" items={alignMenu.slice(4)} disabled={off}><I.AlignVerticalJustifyEnd size={16}/></Drop><Drop label="Text wrapping" items={wrapMenu} disabled={off}><I.WrapText size={16}/></Drop><Drop label="Text rotation" items={rotateMenu} disabled={off}><I.RotateCw size={16}/></Drop><i/>
      {tool('Insert link',I.Link,addLink)}{tool('Insert comment',I.MessageSquarePlus,()=>setPanel({k:'comments'}),undefined,!role||role==='viewer')}{tool('Insert chart',I.BarChart3,addChart)}{tool(meta.filter?'Remove filter':'Create a filter',I.ListFilter,toggleFilter,!!meta.filter)}
      <Drop label="Functions" items={functionMenu} disabled={off}><I.Sigma size={16}/></Drop></div>
    {groups.length>0&&<div role="group" aria-label="Row and column groups" style={{display:'flex',gap:6,flexWrap:'wrap',padding:'2px 8px'}}>{groups.map((g:Group)=><button key={g.id} disabled={!can} aria-expanded={!g.closed} onClick={()=>toggleGroup(g)}>{g.closed?'＋':'－'} {g.name}</button>)}</div>}
    {fv.active&&<div role="status" style={{padding:'2px 8px',background:'#2b2b2b',color:'#fff'}}>Filter view “{fv.active.name}” (only you see this) {(fv.active.filter.sorts?.length||fv.active.filter.sort)&&<button onClick={()=>{const{sort:_a,sorts:_b,...rest}=fv.active!.filter;fv.update(fv.active!.id,{filter:rest})}}>Clear sorting</button>} <button onClick={()=>fv.show('')}>Exit view</button></div>}
    {fv.resume&&<div role="status" style={{padding:'2px 8px'}}>You last used the filter view “{fv.resume.name}”. <button onClick={()=>fv.show(fv.resume!.id)}>Reopen view</button> <button onClick={fv.dismiss}>Dismiss</button></div>}
    {bar&&<div className="fx"><output aria-label="Cell">{a1(single?box:[r,c,r,c])}</output><em>fx</em>
      <input aria-label="Formula bar" readOnly={!can} value={edit??get(r,c).input} onFocus={()=>{if(edit===null)begin(get(r,c).input)}} onChange={e=>setEdit(e.target.value)} onKeyDown={editKey}/></div>}
    <p role="status">{note}</p>
    <div className="work">
      {preview?<P.VersionPreview ctx={ctx} version={preview} close={()=>setPreview(null)}/>:
      sheet&&<Grid scroller={grid} rows={rowDim} cols={colDim} freeze={meta.freeze??[0,0]} zoom={zoom} gridlines={lines} merges={merges} sel={[r,c,sel[2],sel[3]]}
        view={view} editor={editor} editable={can} down={down} enter={enter} double={(y,x)=>begin(get(y,x).input)} header={header} headerEnter={headerEnter} context={context}
        resize={resize} autofit={autofit} fill={()=>{drag.current={k:'fill',box}}} fillDown={fillDown} move={()=>{drag.current={k:'move',box}}} onKeyDown={key} onCopy={e=>copy(e)} onCut={e=>copy(e,true)} onPaste={paste}
        addRows={can&&sheet&&rows<ROW_LIMIT?()=>send({type:'rows.add',sheet:sheet.id}):undefined}
        overlay={[...images.map(pic=><div key={pic.id} className="chart" style={{left:pic.x,top:pic.y,width:pic.w,height:pic.h}} onPointerDown={dragImage(pic,false)} onContextMenu={objectMenu('images',images,pic)}><img src={pic.src} alt="Inserted picture" draggable={false} style={{width:'100%',height:'100%'}}/>{can&&<><button aria-label="Delete picture" onPointerDown={e=>e.stopPropagation()} onClick={()=>patch({images:images.filter(c=>c.id!==pic.id)})}>×</button><u aria-label="Resize picture" onPointerDown={dragImage(pic,true)}/></>}</div>),...charts.map(spec=><div key={spec.id} className="chart" style={{left:spec.x,top:spec.y,width:spec.w,height:spec.h}} onPointerDown={dragChart(spec,false)} onContextMenu={objectMenu('charts',charts,spec)} onDoubleClick={()=>setPanel({k:'chart',id:spec.id})}>
          <ChartView spec={spec} data={chartData(ctx,spec.range)}/>{can&&<><button aria-label="Edit chart" onPointerDown={e=>e.stopPropagation()} onClick={()=>setPanel({k:'chart',id:spec.id})}><I.Settings2 size={14}/></button><u aria-label="Resize chart" onPointerDown={dragChart(spec,true)}/></>}</div>)]}/>}
      {panel?.k==='cond'&&<P.CondPanel ctx={ctx} close={close}/>}{panel?.k==='bands'&&<P.BandsPanel ctx={ctx} close={close}/>}{panel?.k==='valid'&&<P.ValidationPanel ctx={ctx} close={close}/>}
      {panel?.k==='names'&&<P.NamesPanel ctx={ctx} close={close}/>}{panel?.k==='protect'&&<P.ProtectPanel ctx={ctx} close={close}/>}{panel?.k==='chart'&&<P.ChartPanel key={panel.id+charts.length} ctx={ctx} chart={panel.id} close={close}/>}
      {panel?.k==='comments'&&sheet&&<P.CommentsPanel ctx={ctx} tick={doc.commentTick} close={close}/>}{panel?.k==='versions'&&can&&<P.VersionsPanel ctx={ctx} preview={preview} setPreview={setPreview} close={close}/>}
    </div>
    <nav className="tabs" aria-label="Sheets"><button aria-label="Add sheet" disabled={!can} onClick={addSheet}><I.Plus size={16}/></button>
      <Drop label="All sheets" items={sheets.map(s=>({label:s.name+(s.meta.hidden?' (hidden)':''),check:s.id===sheet?.id,off:s.meta.hidden&&!can,run:()=>{if(s.meta.hidden)send({type:'meta',sheet:s.id,patch:{hidden:null}});pickSheet(s.id)}}))}><I.Menu size={16}/></Drop>
      {visibleSheets.map(s=><span key={s.id} className="tab" draggable={can} onDragStart={e=>e.dataTransfer.setData('text/tg-sheet',s.id)} onDragOver={e=>{if(e.dataTransfer.types.includes('text/tg-sheet'))e.preventDefault()}}
          onDrop={e=>{const from=e.dataTransfer.getData('text/tg-sheet');if(!from)return;e.preventDefault();if(from!==s.id)send({type:'sheet.move',sheet:from,to:sheets.findIndex(x=>x.id===s.id)})}} style={s.meta.color?{borderBottom:'3px solid '+s.meta.color}:undefined}>
        <button aria-current={s.id===sheet?.id} onClick={()=>pickSheet(s.id)} onDoubleClick={()=>can&&renameSheetPrompt(s)} onContextMenu={e=>{e.preventDefault();setPop({x:e.clientX,y:e.clientY,items:sheetMenu(s)})}}>{s.name}</button>
        {s.id===sheet?.id&&<Drop label={'Options for sheet '+s.name} items={sheetMenu(s)}><I.ChevronDown size={14}/></Drop>}</span>)}
      <output className="summary" aria-label="Selection summary">{summary}</output></nav>
    {pop&&<Popup x={pop.x} y={pop.y} close={()=>setPop(null)}>{pop.filter!==undefined&&filterAt?<P.FilterMenu ctx={fv.active?viewCtx():ctx} col={pop.filter} close={()=>setPop(null)}/>:<List items={pop.cell?cellMenu(pop.head):pop.items??[]} close={()=>setPop(null)}/>}</Popup>}
    {drawing&&<DrawingDialog save={saveDrawing} close={()=>setDrawing(false)}/>}
    {pivot&&<PivotDialog headers={Array.from({length:pivot[3]-pivot[1]+1},(_,i)=>String(value.value(pivot[0],pivot[1]+i)||colName(pivot[1]+i)))} create={createPivot} close={()=>setPivot(null)}/>}
    {panel?.k==='find'&&<P.FindReplace ctx={ctx} close={close}/>}{panel?.k==='sort'&&<P.SortDialog ctx={ctx} close={close}/>}{panel?.k==='import'&&<P.ImportDialog ctx={ctx} run={runImport} close={close}/>}
    {panel?.k==='settings'&&<P.SettingsDialog ctx={ctx} close={close}/>}{panel?.k==='share'&&<Share id={id} title={doc.title} close={close}/>}
    {panel?.k==='shortcuts'&&<P.Dialog title="Keyboard shortcuts" close={close}><table className="kv"><tbody>{P.SHORTCUTS.map(([k,v])=><tr key={k}><td><kbd>{k}</kbd></td><td>{v}</td></tr>)}</tbody></table></P.Dialog>}
    {panel?.k==='functions'&&<P.Dialog title={`Function list (${FUNCTION_NAMES.length})`} close={close}><div className="fnlist">{FUNCTION_NAMES.map(n=><p key={n}><b>{n}</b> {HINTS[n]}</p>)}</div></P.Dialog>}
    {panel?.k==='details'&&sheet&&<P.Dialog title="Details" close={close}><table className="kv"><tbody>{[['Name',doc.title],['Your role',role],['Sheets',sheets.length],['This sheet',`${rows.toLocaleString()} rows × ${cols} columns`],['Cells in use',calc.info(sheet).cells.length.toLocaleString()],['Filtered rows',filtered.size]].map(([k,v])=><tr key={k}><td>{k}</td><td>{v}</td></tr>)}</tbody></table></P.Dialog>}
    {panel?.k==='search'&&<P.Dialog title="Search the menus" close={close}><input autoFocus aria-label="Menu search" value={search} onChange={e=>setSearch(e.target.value)} onKeyDown={e=>{if(e.key==='Enter'&&found[0]){close();found[0].run()}}}/><div className="fnlist">{found.map(x=><button key={x.label} className="link" onClick={()=>{close();x.run()}}>{x.label}</button>)}</div></P.Dialog>}
  </div>;
}
