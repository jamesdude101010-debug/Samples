import {useState} from 'react';
import type {Agg,Pivot} from '../../shared/pivot';
export function PivotDialog({headers,create,close}:{headers:string[],create:(p:Pick<Pivot,'row'|'row2'|'col'|'val'|'agg'|'filter'>,columns:number)=>string|null,close:()=>void}){
  const[row,setRow]=useState(0),[col,setCol]=useState(-1),[row2,setRow2]=useState(-1),[val,setVal]=useState(headers.length-1),[agg,setAgg]=useState<Agg>('Sum'),[by,setBy]=useState(-1),[is,setIs]=useState(''),[err,setErr]=useState('');
  const pick=(label:string,v:number,set:(n:number)=>void,none?:string)=><label style={{display:'block',margin:'8px 0'}}>{label} <select value={v} onChange={e=>set(+e.target.value)}>{none&&<option value={-1}>{none}</option>}{headers.map((h,i)=><option key={i} value={i}>{h}</option>)}</select></label>;
  return <dialog open aria-label="Pivot table" style={{position:'fixed',top:'20%',zIndex:30}} onKeyDown={e=>{e.stopPropagation();if(e.key==='Escape')close()}}>
    <h2>Pivot table</h2>{pick('Rows',row,setRow)}{pick('Then rows by',row2,setRow2,'None')}{pick('Columns',col,setCol,'None')}{pick('Values',val,setVal)}
    <label style={{display:'block',margin:'8px 0'}}>Summarise by <select value={agg} onChange={e=>setAgg(e.target.value as Agg)}>{['Sum','Count','Average','Min','Max'].map(a=><option key={a}>{a}</option>)}</select></label>
    {pick('Only rows where',by,setBy,'No filter')}{by>=0&&<label>equals <input value={is} onChange={e=>setIs(e.target.value)}/></label>}
    <p role="alert">{err}</p>
    <button className="primary" onClick={()=>{const m=create({row,row2:row2<0||row2===row?undefined:row2,col:col<0?undefined:col,val,agg,filter:by<0?undefined:{col:by,value:is}},headers.length);if(m)setErr(m);else close()}}>Create on new sheet</button> <button onClick={close}>Cancel</button>
  </dialog>;
}
