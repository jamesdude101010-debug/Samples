import {useEffect,useRef,useState,ReactNode} from 'react';
import {Check,ChevronRight} from 'lucide-react';
export type Item='-'|{label:string,run?:()=>void,off?:boolean,sub?:Item[],check?:boolean,hint?:string,icon?:ReactNode};
/** The clicked item disappears with its menu. Give the grid the keyboard unless the action focused something else. */
const refocus=()=>setTimeout(()=>{if(document.activeElement===document.body)document.querySelector<HTMLElement>('.gridview')?.focus({preventScroll:true})});
export function List({items,close}:{items:Item[],close:()=>void}){
  const[open,setOpen]=useState(-1);
  return <div className="menu" role="menu">{items.map((it,i)=>it==='-'?<hr key={i}/>:
    <div key={it.label} className="mi" onMouseEnter={()=>setOpen(i)}>
      <button role="menuitem" disabled={it.off} aria-haspopup={!!it.sub} aria-checked={it.check} onClick={()=>{if(it.sub){setOpen(i);return}close();it.run?.();refocus()}}>
        <span className="ic">{it.check?<Check size={14}/>:it.icon}</span><span>{it.label}</span>{it.hint&&<kbd>{it.hint}</kbd>}{it.sub&&<ChevronRight size={14}/>}</button>
      {it.sub&&open===i&&!it.off&&<List items={it.sub} close={close}/>}
    </div>)}</div>;
}
/** A menu fixed at a point, closed by Escape or any click elsewhere. */
export function Popup({x,y,close,children}:{x:number,y:number,close:()=>void,children:ReactNode}){
  const ref=useRef<HTMLDivElement>(null);const[at,setAt]=useState({left:x,top:y});
  useEffect(()=>{
    const b=ref.current!.getBoundingClientRect();
    setAt({left:Math.max(4,Math.min(x,innerWidth-b.width-4)),top:Math.max(4,Math.min(y,innerHeight-b.height-4))});
    const down=(e:MouseEvent)=>{if(!ref.current?.contains(e.target as Node))close()},key=(e:KeyboardEvent)=>{if(e.key==='Escape')close()};
    addEventListener('mousedown',down,true);addEventListener('keydown',key);
    return()=>{removeEventListener('mousedown',down,true);removeEventListener('keydown',key)};
  },[x,y]);
  return <div className="popup" ref={ref} style={at} onContextMenu={e=>e.preventDefault()}>{children}</div>;
}
/** Toolbar or menu-bar button that opens a list underneath itself. */
export function Drop({label,items,children,disabled,className}:{label:string,items:Item[],children:ReactNode,disabled?:boolean,className?:string}){
  const[at,setAt]=useState<{x:number,y:number}|null>(null),btn=useRef<HTMLButtonElement>(null);
  return <><button ref={btn} type="button" className={className} aria-label={label} title={label} aria-expanded={!!at} disabled={disabled}
    onClick={()=>{const b=btn.current!.getBoundingClientRect();setAt(at?null:{x:b.left,y:b.bottom+2})}}>{children}</button>
    {at&&<Popup {...at} close={()=>setAt(null)}><List items={items} close={()=>setAt(null)}/></Popup>}</>;
}
export const flatten=(items:Item[],path=''):{label:string,run:()=>void}[]=>items.flatMap(it=>it==='-'||it.off?[]:it.sub?flatten(it.sub,path+it.label+' › '):[{label:path+it.label,run:it.run!}]);
