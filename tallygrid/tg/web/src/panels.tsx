import {styler} from '../../shared/fmt';
import {TIME_ZONES} from '../../shared/format';
import {importXlsx} from './safeXlsx';
import {useEffect,useState,ReactNode,useRef} from 'react';
import {X,Trash2,Check,RotateCcw} from 'lucide-react';
import type {Ctx} from './ctx';
import {api} from './api';
import {CONDITIONS,matches,mix} from './rules';
import {parseDelimited,detectSeparator,Imported} from './files';
import {FUNCTION_NAMES,colName} from '../../shared/formula';
import {overlaps,Range} from '../../shared/meta';

export function Side({title,close,children}:{title:string,close:()=>void,children:ReactNode}){
  return <aside className="side" aria-label={title}><header><h3>{title}</h3><button aria-label="Close panel" onClick={close}><X size={16}/></button></header><div>{children}</div></aside>;
}
export function Dialog({title,close,children,wide}:{title:string,close:()=>void,children:ReactNode,wide?:boolean}){
  useEffect(()=>{const k=(e:KeyboardEvent)=>{if(e.key==='Escape')close()};addEventListener('keydown',k);return()=>removeEventListener('keydown',k)},[]);
  const box=useRef<HTMLDialogElement>(null),opener=useRef(document.activeElement as HTMLElement|null);
  useEffect(()=>{
    if(!box.current!.contains(document.activeElement))box.current!.querySelector<HTMLElement>('input,select,textarea,button:not([aria-label="Close"])')?.focus();
    return()=>{setTimeout(()=>{if(document.activeElement===document.body&&opener.current?.isConnected)opener.current.focus({preventScroll:true})})};
  },[]);
  return <dialog ref={box} open aria-label={title} className={wide?'wide':''}><header><h2>{title}</h2><button aria-label="Close" onClick={close}><X size={16}/></button></header>{children}</dialog>;
}
function RangeInput({ctx,value,set}:{ctx:Ctx,value:string,set:(s:string)=>void}){
  return <label>Apply to range<input aria-label="Range" value={value} onChange={e=>set(e.target.value)} placeholder={ctx.a1(ctx.box)}/></label>;
}
const need=(ctx:Ctx,text:string)=>{const r=ctx.parseA1(text);if(!r)ctx.setNote('Enter a range such as A1:C10.');return r};

export function FindReplace({ctx,close}:{ctx:Ctx,close:()=>void}){
  const[find,setFind]=useState(''),[rep,setRep]=useState(''),[matchCase,setCase]=useState(false),[whole,setWhole]=useState(false),[re,setRe]=useState(false),[inFormulas,setF]=useState(false),[msg,setMsg]=useState('');
  const pattern=()=>{if(!find)return null;try{const src=re?find:find.replace(/[.*+?^${}()|[\]\\]/g,'\\$&');return new RegExp(whole?`^(?:${src})$`:src,matchCase?'g':'gi')}catch{setMsg('That is not a valid expression.');return null}};
  const hits=()=>{const p=pattern(),out:[number,number,string][]=[];if(!p)return out;const[mr,mc]=ctx.extent();
    for(let r=0;r<=mr;r++)for(let c=0;c<=mc;c++){const x=ctx.get(r,c).input,shown=inFormulas||!x.startsWith('=')?x:ctx.text(r,c);p.lastIndex=0;if(shown!==''&&p.test(shown))out.push([r,c,x])}return out};
  const next=()=>{const h=hits();if(!h.length){setMsg('No matches on this sheet.');return}const[r,c]=ctx.cursor,n=h.find(([a,b])=>a>r||(a===r&&b>c))??h[0];ctx.select([n[0],n[1],n[0],n[1]]);setMsg(`${h.indexOf(n)+1} of ${h.length}`)};
  const replace=(all:boolean)=>{const p=pattern();if(!p)return;const[r,c]=ctx.cursor;
    const list=hits().filter(([a,b,x])=>(all||(a===r&&b===c))&&(inFormulas||!x.startsWith('='))).map(([a,b,x])=>({r:a,c:b,input:re?x.replace(p,rep):x.replace(p,()=>rep)}));
    if(list.length&&ctx.write(list))setMsg(`Replaced in ${list.length} cell${list.length>1?'s':''}.`);else setMsg('Nothing to replace here.');if(!all)next()};
  return <Dialog title="Find and replace" close={close}>
    <label>Find<input autoFocus aria-label="Find" value={find} onChange={e=>setFind(e.target.value)} onKeyDown={e=>{if(e.key==='Enter')next()}}/></label>
    <label>Replace with<input aria-label="Replace with" value={rep} onChange={e=>setRep(e.target.value)}/></label>
    {([['Match case',matchCase,setCase],['Match entire cell contents',whole,setWhole],['Search using regular expressions',re,setRe],['Also search within formulas',inFormulas,setF]] as const).map(([l,v,s])=><label key={l} className="check"><input type="checkbox" checked={v} onChange={e=>s(e.target.checked)}/>{l}</label>)}
    <p role="status">{msg}</p>
    <footer><button onClick={next}>Find</button><button disabled={!ctx.can} onClick={()=>replace(false)}>Replace</button><button disabled={!ctx.can} onClick={()=>replace(true)}>Replace all</button><button className="primary" onClick={close}>Done</button></footer></Dialog>;
}
export function SortDialog({ctx,close}:{ctx:Ctx,close:()=>void}){
  const x=ctx.box,[header,setHeader]=useState(false),[keys,setKeys]=useState<{c:number,asc:boolean,by?:'bg'|'color',want?:string}[]>([{c:x[1],asc:true}]);
  const colours=(c:number,by:'bg'|'color')=>[...new Set(Array.from({length:x[2]-x[0]+1-(header?1:0)},(_,i)=>ctx.get(x[0]+(header?1:0)+i,c).style[by]).filter(Boolean))] as string[];
  const cols=Array.from({length:x[3]-x[1]+1},(_,i)=>x[1]+i);
  return <Dialog title={'Sort range '+ctx.a1(x)} close={close}>
    <label className="check"><input type="checkbox" checked={header} onChange={e=>setHeader(e.target.checked)}/>Data has a header row</label>
    {keys.map((k,i)=><p key={i}>{i?'then by ':'Sort by '}<select aria-label={'Sort column '+(i+1)} value={k.c} onChange={e=>setKeys(keys.map((o,j)=>j===i?{c:+e.target.value,asc:o.asc}:o))}>{cols.map(c=><option key={c} value={c}>{header?ctx.text(x[0],c)||'Column '+colName(c):'Column '+colName(c)}</option>)}</select>{' '}
      <select aria-label={'Sort order '+(i+1)} value={k.asc?'a':'z'} onChange={e=>setKeys(keys.map((o,j)=>j===i?{...o,asc:e.target.value==='a'}:o))}><option value="a">{k.by?'Colour on top':'A → Z'}</option><option value="z">{k.by?'Colour at bottom':'Z → A'}</option></select>{' '}
      <select aria-label={'Sort on '+(i+1)} value={k.by??''} onChange={e=>{const by=e.target.value as ''|'bg'|'color';setKeys(keys.map((o,j)=>j===i?{c:o.c,asc:o.asc,...(by&&{by,want:colours(o.c,by)[0]})}:o))}}><option value="">Values</option><option value="bg" disabled={!colours(k.c,'bg').length}>Fill colour</option><option value="color" disabled={!colours(k.c,'color').length}>Text colour</option></select>
      {k.by&&colours(k.c,k.by).map(v=><button key={v} className="swatch" style={{background:v}} aria-label={'Colour '+v} aria-pressed={k.want===v} onClick={()=>setKeys(keys.map((o,j)=>j===i?{...o,want:v}:o))}>{k.want===v?'✓':''}</button>)}
      {i>0&&<button aria-label="Remove sort column" onClick={()=>setKeys(keys.filter((_,j)=>j!==i))}><Trash2 size={14}/></button>}</p>)}
    <footer><button disabled={keys.length>=10} onClick={()=>setKeys([...keys,{c:cols[Math.min(keys.length,cols.length-1)],asc:true}])}>Add another sort column</button>
      <button className="primary" onClick={()=>{const b:Range=[x[0]+(header?1:0),x[1],x[2],x[3]];const ids=ctx.toIds(b);ctx.send({type:'sort',sheet:ctx.sheet.id,range:ids,keys:keys.map(k=>({c:ctx.toIds([b[0],k.c,b[0],k.c])[1],asc:k.asc,...(k.by&&k.want&&{[k.by]:k.want})}))});close()}}>Sort</button></footer></Dialog>;
}
/** Contents of the drop-down on a filtered column header. */
export function FilterMenu({ctx,col,close}:{ctx:Ctx,col:number,close:()=>void}){
  const f=ctx.sheet.meta.filter,at=ctx.fromIds(f.range)!;
  // Rows added under the filter belong to it, as they do when the filter is applied.
  const x:Range=[at[0],at[1],Math.max(at[2],ctx.extent()[0]),at[3]],colId=String(ctx.toIds([x[0],col,x[0],col])[1]),cur=f.cols[colId]??{};
  const values=[...new Set(Array.from({length:x[2]-x[0]},(_,i)=>ctx.text(x[0]+1+i,col)))].sort((a,b)=>a.localeCompare(b,undefined,{numeric:true})).slice(0,2000);
  const colors=(k:'bg'|'color')=>[...new Set(Array.from({length:x[2]-x[0]},(_,i)=>ctx.get(x[0]+1+i,col).style[k]).filter(Boolean))] as string[];
  const[hidden,setHidden]=useState(new Set<string>(cur.hide??[])),[search,setSearch]=useState(''),[op,setOp]=useState<string>(cur.op??''),[v,setV]=useState(cur.v??''),[v2,setV2]=useState(cur.v2??'');
  const[join,setJoin]=useState<'and'|'or'>(cur.join??'and'),[op2,setOp2]=useState<string>(cur.op2??''),[w,setW]=useState(cur.w??''),[w2,setW2]=useState(cur.w2??'');
  const arity2=CONDITIONS.find(c=>c[0]===op2)?.[2]??0;
  const apply=(c:object|null)=>{const cols={...f.cols};if(c)cols[colId]=c;else delete cols[colId];ctx.patch({filter:{...f,cols}});close()};
  const sort=(asc:boolean)=>{const b:Range=[x[0]+1,x[1],x[2],x[3]];ctx.send({type:'sort',sheet:ctx.sheet.id,range:ctx.toIds(b),keys:[{c:+colId,asc}]});close()};
  const sortColor=(k:'bg'|'color',v:string)=>{ctx.send({type:'sort',sheet:ctx.sheet.id,range:ctx.toIds([x[0]+1,x[1],x[2],x[3]]),keys:[{c:+colId,asc:true,[k]:v}]});close()};
  const arity=CONDITIONS.find(c=>c[0]===op)?.[2]??0,shown=values.filter(s=>s.toLowerCase().includes(search.toLowerCase()));
  return <div className="filtermenu">
    <button disabled={!ctx.can} onClick={()=>sort(true)}>Sort A to Z</button><button disabled={!ctx.can} onClick={()=>sort(false)}>Sort Z to A</button>
    {(['bg','color'] as const).map(k=>colors(k).length>0&&<p key={'s'+k}>Sort by {k==='bg'?'fill':'text'} colour {colors(k).map(c=><button key={c} className="swatch" style={{background:c}} aria-label={'Sort '+c+' to top'} disabled={!ctx.can} onClick={()=>sortColor(k,c)}/>)}</p>)}
    {(['bg','color'] as const).map(k=>colors(k).length>0&&<p key={k}>Filter by {k==='bg'?'fill':'text'} colour {colors(k).map(c=><button key={c} className="swatch" style={{background:c}} aria-label={c} disabled={!ctx.can} onClick={()=>apply({[k]:c})}/>)}</p>)}
    <details><summary>Filter by condition</summary>
      <select aria-label="Condition" value={op} onChange={e=>setOp(e.target.value)}><option value="">None</option>{CONDITIONS.map(c=><option key={c[0]} value={c[0]}>{c[1]}</option>)}</select>
      {arity>0&&<input aria-label="Condition value" placeholder={op==='formula'?'=C2>B2 (first data row)':undefined} value={v} onChange={e=>setV(e.target.value)}/>}{arity>1&&<input aria-label="Second value" value={v2} onChange={e=>setV2(e.target.value)}/>}
      {op&&<p><select aria-label="Combine conditions" value={join} onChange={e=>setJoin(e.target.value as 'and'|'or')}><option value="and">And</option><option value="or">Or</option></select>
        <select aria-label="Second condition" value={op2} onChange={e=>setOp2(e.target.value)}><option value="">No second condition</option>{CONDITIONS.map(c=><option key={c[0]} value={c[0]}>{c[1]}</option>)}</select>
        {arity2>0&&<input aria-label="Second condition value" value={w} onChange={e=>setW(e.target.value)}/>}{arity2>1&&<input aria-label="Second condition upper value" value={w2} onChange={e=>setW2(e.target.value)}/>}</p>}</details>
    <details open><summary>Filter by values</summary>
      <p><button className="link" onClick={()=>setHidden(new Set())}>Select all</button> <button className="link" onClick={()=>setHidden(new Set(values))}>Clear</button></p>
      <input aria-label="Search values" placeholder="Search" value={search} onChange={e=>setSearch(e.target.value)}/>
      <div className="values">{shown.slice(0,500).map(s=><label key={s} className="check"><input type="checkbox" checked={!hidden.has(s)} onChange={()=>{const n=new Set(hidden);n.has(s)?n.delete(s):n.add(s);setHidden(n)}}/>{s||'(Blanks)'}</label>)}</div></details>
    <footer><button onClick={close}>Cancel</button><button className="primary" disabled={!ctx.can} onClick={()=>apply(op?{op,v,v2,...(op2&&{join,op2,w,w2})}:hidden.size?{hide:[...hidden]}:null)}>OK</button></footer></div>;
}
const rulesOverlapping=(ctx:Ctx,list:any[])=>list.map((x,i)=>({x,i,at:ctx.fromIds(x.range)})).filter(o=>o.at);
export function CondPanel({ctx,close}:{ctx:Ctx,close:()=>void}){
  const list:any[]=ctx.sheet.meta.cond??[];
  const[tab,setTab]=useState<'single'|'scale'>('single'),[range,setRange]=useState(ctx.a1(ctx.box)),[op,setOp]=useState('notEmpty'),[v,setV]=useState(''),[v2,setV2]=useState('');
  const[st,setSt]=useState<any>({bg:'#b7e1cd'}),[lo,setLo]=useState('#ffffff'),[hi,setHi]=useState('#57bb8a');
  const arity=CONDITIONS.find(c=>c[0]===op)![2];
  return <Side title="Conditional format rules" close={close}>
    {rulesOverlapping(ctx,list).map(({x,i,at})=><p key={i} className="rule"><span className="chip" style={x.scale?{background:`linear-gradient(90deg,${x.scale[0]},${x.scale[1]})`}:{background:x.style?.bg,color:x.style?.color}}>{x.scale?'Colour scale':CONDITIONS.find(c=>c[0]===x.kind)?.[1]} {x.v}</span> {ctx.a1(at!)}
      <button aria-label="Remove rule" disabled={!ctx.can} onClick={()=>ctx.patch({cond:list.filter((_,j)=>j!==i)})}><Trash2 size={14}/></button></p>)}
    <nav className="seg"><button aria-current={tab==='single'} onClick={()=>setTab('single')}>Single colour</button><button aria-current={tab==='scale'} onClick={()=>setTab('scale')}>Colour scale</button></nav>
    <RangeInput ctx={ctx} value={range} set={setRange}/>
    {tab==='single'?<><label>Format cells if…<select aria-label="Format rule" value={op} onChange={e=>setOp(e.target.value)}>{CONDITIONS.map(c=><option key={c[0]} value={c[0]}>{c[1]}</option>)}</select></label>
      {arity>0&&<input aria-label="Rule value" placeholder={op==='formula'?'=A1>10':'Value'} value={v} onChange={e=>setV(e.target.value)}/>}{arity>1&&<input aria-label="Rule second value" placeholder="and" value={v2} onChange={e=>setV2(e.target.value)}/>}
      <p>{(['bold','italic','underline','strike'] as const).map(k=><button key={k} aria-pressed={!!st[k]} onClick={()=>setSt({...st,[k]:!st[k]})}>{k[0].toUpperCase()}</button>)}
        <label>Text<input type="color" aria-label="Rule text colour" value={st.color??'#1e1b24'} onChange={e=>setSt({...st,color:e.target.value})}/></label><label>Fill<input type="color" aria-label="Rule fill colour" value={st.bg??'#ffffff'} onChange={e=>setSt({...st,bg:e.target.value})}/></label></p></>
    :<p><label>Lowest<input type="color" aria-label="Lowest colour" value={lo} onChange={e=>setLo(e.target.value)}/></label><label>Highest<input type="color" aria-label="Highest colour" value={hi} onChange={e=>setHi(e.target.value)}/></label><span className="chip" style={{background:`linear-gradient(90deg,${lo},${mix(lo,hi,.5)},${hi})`,width:120}}>&nbsp;</span></p>}
    <footer><button onClick={close}>Cancel</button><button className="primary" disabled={!ctx.can} onClick={()=>{const r=need(ctx,range);if(!r)return;
      ctx.patch({cond:[...list,tab==='scale'?{range:ctx.toIds(r),kind:'scale',scale:[lo,hi]}:{range:ctx.toIds(r),kind:op,v,v2,style:st}]})}}>Done</button></footer></Side>;
}
const BANDS:[string,string,string][]=[['#bdbdbd','#ffffff','#f3f3f3'],['#d6c6e8','#ffffff','#f2ecf8'],['#a8d8d5','#ffffff','#e6f4f3'],['#f6d58e','#ffffff','#fdf3dc'],['#f4b39a','#ffffff','#fdeae3'],['#a9c4eb','#ffffff','#e8f0fb']];
export function BandsPanel({ctx,close}:{ctx:Ctx,close:()=>void}){
  const b=ctx.sheet.meta.bands,[range,setRange]=useState(ctx.a1(ctx.box)),[c,setC]=useState<[string,string,string]>(b?[b.header,b.a,b.b]:BANDS[0]);
  return <Side title="Alternating colours" close={close}><RangeInput ctx={ctx} value={range} set={setRange}/>
    <p className="swatches">{BANDS.map(x=><button key={x[0]} aria-label={'Style '+x[0]} aria-pressed={x[0]===c[0]} onClick={()=>setC(x)} style={{background:`linear-gradient(${x[0]} 33%,${x[1]} 33% 66%,${x[2]} 66%)`}}/>)}</p>
    {['Header','Colour 1','Colour 2'].map((l,i)=><label key={l} className="row">{l}<input type="color" aria-label={l} value={c[i]} onChange={e=>setC(c.map((v,j)=>i===j?e.target.value:v) as any)}/></label>)}
    <footer><button disabled={!ctx.can||!b} onClick={()=>{ctx.patch({bands:null});close()}}>Remove alternating colours</button><button className="primary" disabled={!ctx.can} onClick={()=>{const r=need(ctx,range);if(r){ctx.patch({bands:{range:ctx.toIds(r),header:c[0],a:c[1],b:c[2]}});close()}}}>Done</button></footer></Side>;
}
export function ValidationPanel({ctx,close}:{ctx:Ctx,close:()=>void}){
  const list:any[]=ctx.sheet.meta.valid??[];
  const[range,setRange]=useState(ctx.a1(ctx.box)),[kind,setKind]=useState('list'),[values,setValues]=useState(''),[min,setMin]=useState(''),[max,setMax]=useState(''),[strict,setStrict]=useState(true);
  return <Side title="Data validation" close={close}>
    {rulesOverlapping(ctx,list).map(({x,i,at})=><p key={i} className="rule">{ctx.a1(at!)}: {x.kind}{x.values?' ('+x.values.join(', ').slice(0,40)+')':''}<button aria-label="Remove rule" disabled={!ctx.can} onClick={()=>ctx.patch({valid:list.filter((_,j)=>j!==i)})}><Trash2 size={14}/></button></p>)}
    <RangeInput ctx={ctx} value={range} set={setRange}/>
    <label>Criteria<select aria-label="Criteria" value={kind} onChange={e=>setKind(e.target.value)}><option value="list">Drop-down</option><option value="checkbox">Tick box</option><option value="number">Number between</option><option value="date">Is a valid date</option><option value="text">Is text</option></select></label>
    {kind==='list'&&<label>Options, one per line<textarea aria-label="Options" rows={5} value={values} onChange={e=>setValues(e.target.value)}/></label>}
    {kind==='number'&&<p><input aria-label="Minimum" placeholder="Minimum" value={min} onChange={e=>setMin(e.target.value)}/> <input aria-label="Maximum" placeholder="Maximum" value={max} onChange={e=>setMax(e.target.value)}/></p>}
    <label className="check"><input type="checkbox" checked={strict} onChange={e=>setStrict(e.target.checked)}/>Reject invalid input</label>
    <footer><button onClick={close}>Cancel</button><button className="primary" disabled={!ctx.can} onClick={()=>{const r=need(ctx,range);if(!r)return;const ids=ctx.toIds(r);
      const rest=list.filter(x=>{const at=ctx.fromIds(x.range);return at&&!overlaps(at,r)});
      const options=[...new Set(values.split('\n').map(s=>s.trim()).filter(Boolean))];if(kind==='list'&&!options.length){ctx.setNote('Add at least one option.');return}
      ctx.patch({valid:[...rest,{range:ids,kind,strict,...(kind==='list'?{values:options}:{}),...(kind==='number'?{...(min!==''?{min:+min}:{}),...(max!==''?{max:+max}:{})}:{})}]});close()}}>Done</button></footer></Side>;
}
export function NamesPanel({ctx,close}:{ctx:Ctx,close:()=>void}){
  const names:Record<string,any>=ctx.docMeta.names??{},[name,setName]=useState(''),[range,setRange]=useState(ctx.a1(ctx.box)),[err,setErr]=useState('');
  return <Side title="Named ranges" close={close}>
    {Object.entries(names).map(([n,v])=>{const s=ctx.sheets.find(x=>x.id===v.sheet),at=s?.id===ctx.sheet.id?ctx.fromIds(v.range):null;return <p key={n} className="rule"><b>{n}</b> {s?.name}{at?'!'+ctx.a1(at):''}<button aria-label={'Remove '+n} disabled={!ctx.can} onClick={()=>ctx.send({type:'doc.meta',patch:{names:{[n]:null}}})}><Trash2 size={14}/></button></p>})}
    <label>Name<input aria-label="Range name" value={name} onChange={e=>setName(e.target.value)}/></label><RangeInput ctx={ctx} value={range} set={setRange}/><p role="alert">{err}</p>
    <footer><button className="primary" disabled={!ctx.can} onClick={()=>{const n=name.trim().toUpperCase(),r=ctx.parseA1(range);
      if(!/^[A-Z_][A-Z0-9_.]{0,59}$/.test(n)||/^[A-Z]{1,2}\d+$/.test(n)||['TRUE','FALSE'].includes(n)||FUNCTION_NAMES.includes(n)){setErr('Use letters, numbers and underscores; not a cell address or function name.');return}
      if(!r){setErr('Enter a valid range.');return}ctx.send({type:'doc.meta',patch:{names:{[n]:{sheet:ctx.sheet.id,range:ctx.toIds(r)}}}});setName('');setErr('')}}>Add range</button></footer></Side>;
}
export function ProtectPanel({ctx,close}:{ctx:Ctx,close:()=>void}){
  const list:any[]=ctx.sheet.meta.protect??[],owner=ctx.role==='owner',[range,setRange]=useState(ctx.a1(ctx.box)),[label,setLabel]=useState('');
  return <Side title="Protected ranges" close={close}><p>Only the owner can edit protected cells. The server enforces this.</p>
    {rulesOverlapping(ctx,list).map(({x,i,at})=><p key={i} className="rule">{ctx.a1(at!)} {x.label}<button aria-label="Remove protection" disabled={!owner} onClick={()=>ctx.patch({protect:list.filter((_,j)=>j!==i)})}><Trash2 size={14}/></button></p>)}
    {owner?<><RangeInput ctx={ctx} value={range} set={setRange}/><label>Description<input aria-label="Description" value={label} onChange={e=>setLabel(e.target.value)}/></label>
      <footer><button className="primary" onClick={()=>{const r=need(ctx,range);if(r)ctx.patch({protect:[...list,{range:ctx.toIds(r),label}]})}}>Protect</button></footer></>:<p>Only the owner can add or remove protection.</p>}</Side>;
}
export function ChartPanel({ctx,chart,close}:{ctx:Ctx,chart:string,close:()=>void}){
  const list:any[]=ctx.sheet.meta.charts??[],x=list.find(c=>c.id===chart);
  const at=x&&ctx.fromIds(x.range),[range,setRange]=useState(at?ctx.a1(at):''),[title,setTitle]=useState(x?.title??''),[axis,setAxis]=useState({xTitle:x?.xTitle??'',yTitle:x?.yTitle??''});
  if(!x)return null;
  const set=(p:object)=>ctx.patch({charts:list.map(c=>c.id===chart?{...c,...p}:c)});
  return <Side title="Chart editor" close={close}>
    <label>Chart type<select aria-label="Chart type" disabled={!ctx.can} value={x.type} onChange={e=>set({type:e.target.value})}><option value="column">Column chart</option><option value="stacked">Stacked column chart</option><option value="area">Area chart</option><option value="donut">Donut chart</option><option value="bar">Bar chart</option><option value="line">Line chart</option><option value="pie">Pie chart</option></select></label>
    <label>Data range<input aria-label="Data range" value={range} onChange={e=>setRange(e.target.value)} onBlur={()=>{const r=ctx.parseA1(range);if(r)set({range:ctx.toIds(r)})}}/></label>
    <label>Title<input aria-label="Chart title" value={title} onChange={e=>setTitle(e.target.value)} onBlur={()=>title!==x.title&&set({title})}/></label>
    {x.type!=='pie'&&x.type!=='donut'&&([['xTitle','Horizontal axis title'],['yTitle','Vertical axis title']] as const).map(([k,l])=><label key={k}>{l}<input aria-label={l} maxLength={60} disabled={!ctx.can} value={axis[k]} onChange={e=>setAxis({...axis,[k]:e.target.value})} onBlur={()=>axis[k]!==(x[k]??'')&&set({[k]:axis[k]})}/></label>)}
    <label className="check"><input type="checkbox" disabled={!ctx.can} checked={x.legend} onChange={e=>set({legend:e.target.checked})}/>Show legend</label>
    <footer><button disabled={!ctx.can} onClick={()=>{ctx.patch({charts:list.filter(c=>c.id!==chart)});close()}}>Delete chart</button><button className="primary" onClick={close}>Done</button></footer></Side>;
}
export function CommentsPanel({ctx,tick,close}:{ctx:Ctx,tick:number,close:()=>void}){
  const[list,setList]=useState<any[]>([]),[body,setBody]=useState(''),[err,setErr]=useState(''),[reply,setReply]=useState<Record<string,string>>({}),[editing,setEditing]=useState<{id:string,body:string}|null>(null),[done,setDone]=useState(false);
  const url=`/documents/${ctx.id}/comments`,may=ctx.role!=='viewer';
  useEffect(()=>{api(url).then(setList).catch(e=>setErr(e.message))},[tick]);
  const call=(path:string,method:string,b?:object)=>api(url+path,method,b).then(()=>api(url)).then(x=>{setList(x);setErr('')}).catch(e=>setErr(e.message));
  const where=(c:any)=>{const s=ctx.sheets.find(x=>x.id===c.sheet_id);if(!s)return{label:'Deleted sheet',go:()=>{}};
    const at=s.id===ctx.sheet.id?ctx.fromIds([+c.row_id,+c.col_id,+c.row_id,+c.col_id]):null;return{label:s.name+(at?'!'+ctx.a1(at):''),go:()=>{if(at)ctx.select(at)}}};
  const[r,c]=ctx.cursor;
  const message=(m:any,root:boolean)=><div className="msg" key={m.id}><b>{m.author}</b> <time>{new Date(m.created_at).toLocaleString()}</time>
    {editing?.id===m.id?<p><textarea aria-label="Edit comment" value={editing!.body} onChange={e=>setEditing({id:m.id,body:e.target.value})}/><button onClick={()=>call('/'+m.id,'PATCH',{body:editing!.body}).then(()=>setEditing(null))}>Save</button></p>:<p>{m.body}</p>}
    {m.mine&&may&&<button className="link" onClick={()=>setEditing({id:m.id,body:m.body})}>Edit</button>}
    {may&&(m.mine||ctx.role==='owner')&&<button className="link" onClick={()=>{if(confirm(root?'Delete this thread?':'Delete this reply?'))call('/'+m.id,'DELETE')}}>Delete</button>}</div>;
  return <Side title="Comments" close={close}><p role="alert">{err}</p>
    {may&&<><label>Comment on {ctx.a1([r,c,r,c])}<textarea aria-label="New comment" value={body} onChange={e=>setBody(e.target.value)} placeholder="Add a comment. Mention with @email"/></label>
      <footer><button className="primary" disabled={!body.trim()} onClick={()=>{const ids=ctx.toIds([r,c,r,c]);call('','POST',{sheet:ctx.sheet.id,row:ids[0],col:ids[1],body}).then(()=>setBody(''))}}>Comment</button></footer></>}
    <label className="check"><input type="checkbox" checked={done} onChange={e=>setDone(e.target.checked)}/>Show resolved</label>
    {list.filter(x=>!x.parent_id&&(done||!x.resolved)).map(t=><article key={t.id} className={t.resolved?'thread resolved':'thread'}>
      <header><button className="link" onClick={where(t).go}>{where(t).label}</button>{may&&<button aria-label={t.resolved?'Reopen':'Resolve'} title={t.resolved?'Reopen':'Resolve'} onClick={()=>call('/'+t.id,'PATCH',{resolved:!t.resolved})}>{t.resolved?<RotateCcw size={14}/>:<Check size={14}/>}</button>}</header>
      {message(t,true)}{list.filter(x=>x.parent_id===t.id).map(x=>message(x,false))}
      {may&&!t.resolved&&<input aria-label="Reply" placeholder="Reply" value={reply[t.id]??''} onChange={e=>setReply({...reply,[t.id]:e.target.value})} onKeyDown={e=>{if(e.key==='Enter'&&reply[t.id]?.trim())call('','POST',{sheet:t.sheet_id,row:+t.row_id,col:+t.col_id,parent:t.id,body:reply[t.id]}).then(()=>setReply({...reply,[t.id]:''}))}}/>}</article>)}
    {!list.length&&<p>No comments yet.</p>}</Side>;
}
export function VersionsPanel({ctx,preview,setPreview,close}:{ctx:Ctx,preview:any,setPreview:(v:any)=>void,close:()=>void}){
  const[list,setList]=useState<any[]>([]),[err,setErr]=useState(''),[named,setNamed]=useState(false);
  const url=`/documents/${ctx.id}/versions`,load=()=>api(url).then(setList).catch(e=>setErr(e.message));
  useEffect(()=>{load()},[]);
  return <Side title="Version history" close={()=>{setPreview(null);close()}}><p role="alert">{err}</p>
    <footer><button onClick={()=>{const name=prompt('Name the current version')?.trim();if(name)api(url,'POST',{name}).then(load).catch(e=>setErr(e.message))}}>Name current version</button></footer>
    <label className="check"><input type="checkbox" checked={named} onChange={e=>setNamed(e.target.checked)}/>Only named versions</label>
    {list.filter(v=>!named||v.name).map(v=><article key={v.id} className="thread" aria-current={preview?.id===v.id}>
      <button className="link" onClick={()=>api(url+'/'+v.id).then(data=>setPreview({...v,data})).catch(e=>setErr(e.message))}>{v.name??new Date(v.created_at).toLocaleString()}</button>
      <small>{v.name?new Date(v.created_at).toLocaleString()+' · ':''}{v.author}</small>
      {preview?.id===v.id&&<button className="primary" onClick={()=>{if(confirm('Restore this version? The current state is saved to history first.')){ctx.send({type:'restore',version:v.id});setPreview(null);close()}}}>Restore this version</button>}</article>)}
    {!list.length&&<p>No versions yet. One is saved automatically as you edit.</p>}</Side>;
}
export function VersionPreview({ctx,version,close}:{ctx:Ctx,version:any,close:()=>void}){
  const data=version.data,[sid,setSid]=useState<string>(data.sheets.some((s:any)=>s.id===ctx.sheet.id)?ctx.sheet.id:data.sheets[0]?.id),[mark,setMark]=useState(true);
  const s=data.sheets.find((x:any)=>x.id===sid);
  const index=(axis:any)=>{const m=new Map<number,number>();let i=0;for(const[start,n]of axis.runs){for(let k=0;k<Math.min(n,3000-i);k++)m.set(start+k,i+k);i+=n;if(i>=3000)break}return m};
  const look=styler(s.layout,s.meta.fmt),ri=index(s.layout.rows),ci=index(s.layout.cols),cells=new Map<string,any>();let mr=0,mc=0;
  for(const c of data.cells)if(c.sheet_id===sid){const r=ri.get(+c.row_id),k=ci.get(+c.col_id);if(r===undefined||k===undefined||(c.input===''&&!Object.keys(c.style).length))continue;cells.set(r+','+k,c);mr=Math.max(mr,r);mc=Math.max(mc,k)}
  // Cells that differ from the sheet as it is now, including ones added since.
  const now=sid===ctx.sheet.id?ctx.extent():[0,0];mr=Math.min(499,Math.max(mr,now[0]));mc=Math.min(51,Math.max(mc,now[1],5));
  return <div className="preview" aria-label="Version preview"><header><b>{version.name??new Date(version.created_at).toLocaleString()}</b>
    <select aria-label="Version sheet" value={sid} onChange={e=>setSid(e.target.value)}>{data.sheets.map((x:any)=><option key={x.id} value={x.id}>{x.name}</option>)}</select>
    <label className="check"><input type="checkbox" checked={mark} onChange={e=>setMark(e.target.checked)}/>Highlight changes since this version</label><button onClick={close}>Back to sheet</button></header>
    <div><table><thead><tr><th/>{Array.from({length:mc+1},(_,c)=><th key={c}>{colName(c)}</th>)}</tr></thead>
      <tbody>{Array.from({length:mr+1},(_,r)=><tr key={r}><th>{r+1}</th>{Array.from({length:mc+1},(_,c)=>{const x=cells.get(r+','+c),changed=mark&&sid===ctx.sheet.id&&(x?.input??'')!==ctx.get(r,c).input;
        return <td key={c} className={changed?'changed':''} title={changed?'Now: '+(ctx.get(r,c).input||'(empty)'):undefined} style={{background:changed?undefined:look.style(r,c,x?.style??{}).bg}}>{x?.input}</td>})}</tr>)}</tbody></table></div></div>;
}
export type ImportWhere='sheets'|'replaceSheet'|'append'|'cell';
export function ImportDialog({ctx,run,close}:{ctx:Ctx,run:(data:Imported[],where:ImportWhere)=>Promise<void>,close:()=>void}){
  const[file,setFile]=useState<File>(),[where,setWhere]=useState<ImportWhere>('sheets'),[sep,setSep]=useState('auto'),[custom,setCustom]=useState(';'),[convert,setConvert]=useState(true),[busy,setBusy]=useState(false),[err,setErr]=useState('');
  const xlsx=/\.xlsx$/i.test(file?.name??'');
  const go=async()=>{if(!file)return;setBusy(true);setErr('');
    try{
      if(file.size>15e6)throw new Error('Files up to 15 MB can be imported.');
      let data:Imported[];
      if(xlsx)data=await importXlsx(await file.arrayBuffer());
      else{const text=await file.text(),s=sep==='auto'?/\.tsv$/i.test(file.name)?'\t':detectSeparator(text):sep==='custom'?custom[0]??',':sep;
        const rows=parseDelimited(text,s);if(rows.length>100000||rows.some(r=>r.length>702))throw new Error('The file has more than 100,000 rows or 702 columns.');
        data=[{name:file.name.replace(/\.[^.]+$/,'').slice(0,50)||'Imported',merges:[],cells:rows.flatMap((row,r)=>row.map((v,c)=>({r,c,input:(convert?v:v===''?'':"'"+v).slice(0,5000)})).filter(x=>x.input!==''))}]}
      await run(data,where);close();
    }catch(e:any){setErr(e.message||'The file could not be read.')}finally{setBusy(false)}};
  return <Dialog title="Import file" close={close}>
    <label className="drop" onDragOver={e=>e.preventDefault()} onDrop={e=>{e.preventDefault();setFile(e.dataTransfer.files[0])}}>Choose a .csv, .tsv, .txt or .xlsx file, or drop it here
      <input type="file" aria-label="File" accept=".csv,.tsv,.txt,.xlsx" onChange={e=>setFile(e.target.files?.[0])}/>{file&&<b>{file.name} ({Math.ceil(file.size/1024)} KB)</b>}</label>
    <label>Import location<select aria-label="Import location" value={where} onChange={e=>setWhere(e.target.value as ImportWhere)}><option value="sheets">Insert new sheet(s)</option><option value="replaceSheet">Replace current sheet</option><option value="append">Append to current sheet</option><option value="cell">Replace data at selected cell</option></select></label>
    {!xlsx&&<><label>Separator type<select aria-label="Separator type" value={sep} onChange={e=>setSep(e.target.value)}><option value="auto">Detect automatically</option><option value={'\t'}>Tab</option><option value=",">Comma</option><option value="custom">Custom</option></select></label>
      {sep==='custom'&&<input aria-label="Custom separator" maxLength={1} value={custom} onChange={e=>setCustom(e.target.value)}/>}
      <label className="check"><input type="checkbox" checked={convert} onChange={e=>setConvert(e.target.checked)}/>Convert text to numbers, dates and formulas</label></>}
    <p role="alert">{err}</p>{busy&&<progress aria-label="Importing"/>}
    <footer><button onClick={close}>Cancel</button><button className="primary" disabled={!file||busy||!ctx.can} onClick={go}>Import data</button></footer></Dialog>;
}
export function SettingsDialog({ctx,close}:{ctx:Ctx,close:()=>void}){
  const m=ctx.docMeta,[locale,setL]=useState(m.locale??'en-US'),[cur,setC]=useState(m.currency??'USD'),[zone,setZone]=useState(m.timeZone??'');
  return <Dialog title="Settings for this spreadsheet" close={close}>
    <label>Locale<select aria-label="Locale" value={locale} onChange={e=>setL(e.target.value)}>{[['en-US','United States'],['en-GB','United Kingdom'],['de-DE','Germany'],['fr-FR','France'],['en-IN','India'],['en-PK','Pakistan']].map(([v,l])=><option key={v} value={v}>{l}</option>)}</select></label>
    <p>Affects how numbers are grouped and which decimal mark is shown.</p>
    <label>Time zone<select aria-label="Time zone" value={zone} onChange={e=>setZone(e.target.value)}><option value="">Each computer’s own</option>{TIME_ZONES.map(v=><option key={v}>{v}</option>)}</select></label>
    <label>Currency<select aria-label="Currency" value={cur} onChange={e=>setC(e.target.value)}>{['USD','GBP','EUR','INR','PKR','JPY'].map(v=><option key={v}>{v}</option>)}</select></label>
    <footer><button onClick={close}>Cancel</button><button className="primary" disabled={!ctx.can} onClick={()=>{ctx.send({type:'doc.meta',patch:{locale,currency:cur,timeZone:zone||null}});close()}}>Save settings</button></footer></Dialog>;
}
export {matches};
export const SHORTCUTS:[string,string][]=[['Ctrl+Shift+L / E / R','Align left, centre, right'],['Ctrl+Shift+1 to 6','Number, time, date, currency, percent, scientific'],['Ctrl+Alt+= / -','Insert rows above, delete rows'],['Alt+↑ / ↓','Previous or next sheet'],['Ctrl+Enter (while editing)','Enter the value in every selected cell'],['Space','Tick or untick a tick box'],['Ctrl+D','Fill down'],['Ctrl+R','Fill right'],['Ctrl+;','Insert date'],['Ctrl+Shift+;','Insert time'],['Ctrl+Z / Ctrl+Y','Undo / redo'],['Ctrl+X, C, V','Cut, copy, paste'],['Ctrl+Shift+V','Paste values only'],['Ctrl+B, I, U','Bold, italic, underline'],['Alt+Shift+5','Strikethrough'],['Ctrl+\\','Clear formatting'],['Ctrl+A','Select all'],['Ctrl+Space / Shift+Space','Select column / row'],['Ctrl+Arrow','Jump to edge of data'],['Home / Ctrl+Home','Start of row / sheet'],['F2 or Enter after typing','Edit / confirm cell'],['Delete','Clear contents'],['Ctrl+H or Ctrl+F','Find and replace'],['Ctrl+K','Insert link'],['Ctrl+Alt+M','Comment'],['Shift+F2','Note'],['Shift+F11','New sheet'],['Ctrl+`','Show formulae'],['Ctrl+P','Print'],['Alt+/','Search the menus'],['Ctrl+/','This list']];
