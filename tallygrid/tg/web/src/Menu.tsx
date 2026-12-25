import {useEffect,useRef,useState,ReactNode} from 'react';
import {Check,ChevronRight} from 'lucide-react';
export type Item='-'|{label:string,run?:()=>void,off?:boolean,sub?:Item[],check?:boolean,hint?:string,icon?:ReactNode};
/** The clicked item disappears with its menu. Give the grid the keyboard unless the action focused something else. */
const refocus=()=>setTimeout(()=>{if(document.activeElement===document.body)document.querySelector<HTMLElement>('.gridview')?.focus({preventScroll:true})});
export function List({items,close,focus=true,back}:{items:Item[],close:()=>void,focus?:boolean,back?:()=>void}){
  const[open,setOpen]=useState(-1),[keyed,setKeyed]=useState(false),ref=useRef<HTMLDivElement>(null);
  const buttons=()=>[...ref.current!.querySelectorAll<HTMLButtonElement>(':scope>.mi>button:not(:disabled)')];
  useEffect(()=>{if(focus)buttons()[0]?.focus({preventScroll:true})},[]);
  /** Arrows move, Right opens a submenu, Left returns from it. */
  const keys=(e:React.KeyboardEvent)=>{
    const list=buttons(),at=list.indexOf(document.activeElement as HTMLButtonElement);
    const go=(i:number)=>list[(i+list.length)%list.length]?.focus();
    if(e.key==='ArrowDown')go(at+1);else if(e.key==='ArrowUp')go(at<0?-1:at-1);else if(e.key==='Home')go(0);else if(e.key==='End')go(-1);
    else if(e.key==='ArrowRight'&&at>=0&&list[at].getAttribute('aria-haspopup')==='true'){setKeyed(true);setOpen(Number(list[at].dataset.i))}
    else if(e.key==='ArrowLeft'&&back)back();
    else if(e.key!=='Enter'&&e.key!==' ')return;
    else{e.stopPropagation();return}
    e.preventDefault();e.stopPropagation();
  };
  return <div className="menu" role="menu" ref={ref} onKeyDown={keys}>{items.map((it,i)=>it==='-'?<hr key={i}/>:
    <div key={it.label} className="mi" onMouseEnter={()=>{setKeyed(false);setOpen(i)}}>
      <button role="menuitem" data-i={i} disabled={it.off} aria-haspopup={!!it.sub} aria-checked={it.check} onClick={()=>{if(it.sub){setKeyed(true);setOpen(i);return}close();it.run?.();refocus()}}>
        <span className="ic">{it.check?<Check size={14}/>:it.icon}</span><span>{it.label}</span>{it.hint&&<kbd>{it.hint}</kbd>}{it.sub&&<ChevronRight size={14}/>}</button>
      {it.sub&&open===i&&!it.off&&<List items={it.sub} close={close} focus={keyed} back={()=>{setOpen(-1);ref.current?.querySelector<HTMLButtonElement>(`:scope>.mi>button[data-i="${i}"]`)?.focus()}}/>}
    </div>)}</div>;
}
/** A menu fixed at a point, closed by Escape or any click elsewhere. */
export function Popup({x,y,close,children}:{x:number,y:number,close:()=>void,children:ReactNode}){
  const ref=useRef<HTMLDivElement>(null);const[at,setAt]=useState({left:x,top:y});
  // Closing with the keyboard returns focus to whatever opened the menu.
  const opener=useRef(document.activeElement as HTMLElement|null);
  useEffect(()=>()=>{setTimeout(()=>{if(document.activeElement===document.body&&opener.current?.isConnected)opener.current.focus({preventScroll:true})})},[]);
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
