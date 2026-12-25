/** Virtualised grid. Every cell is positioned absolutely; frozen panes are sticky layers sharing the same coordinates. */
import {memo,useLayoutEffect,useState,ReactNode,CSSProperties,RefObject} from 'react';
import {Dim} from '../../shared/dim';
import {colName} from '../../shared/refs';
import type {Range} from '../../shared/meta';
export const HW=50,HH=24;
export type CellView={text:string,style:any,cls:string,title?:string,extra?:ReactNode};
type Props={
  scroller:RefObject<HTMLDivElement|null>,rows:Dim,cols:Dim,freeze:[number,number],zoom:number,gridlines:boolean,
  merges:Range[],sel:number[],view:(r:number,c:number)=>CellView,editor:ReactNode,editable:boolean,
  down:(r:number,c:number,e:React.MouseEvent)=>void,enter:(r:number,c:number,e:React.MouseEvent)=>void,double:(r:number,c:number)=>void,
  header:(dim:'r'|'c',i:number,e:React.MouseEvent)=>void,headerEnter:(dim:'r'|'c',i:number,e:React.MouseEvent)=>void,
  context:(e:React.MouseEvent,r:number,c:number,head?:'r'|'c')=>void,
  resize:(dim:'r'|'c',i:number,px:number)=>void,autofit:(dim:'r'|'c',i:number)=>void,fill:()=>void,fillDown:()=>void,move:()=>void,
  overlay?:ReactNode,addRows?:()=>void,
} & Omit<React.HTMLAttributes<HTMLDivElement>,'onContextMenu'>;

function visible(d:Dim,frozen:number,from:number,length:number){
  const out:number[]=[];
  for(let s=Math.max(frozen,d.slot(d.at(from+d.pos(frozen)))-3);s<d.n&&d.pos(d.index(s))<=from+length+100;s++){const i=d.index(s);if(d.size(i))out.push(i)}
  return out;
}
export const cellStyle=(s:any):CSSProperties=>({
  fontWeight:s.bold?700:400,fontStyle:s.italic?'italic':undefined,
  textDecoration:[s.underline||s.link?'underline':'',s.strike?'line-through':''].join(' ').trim()||undefined,
  color:s.color??(s.link?'#5B2A86':undefined),background:s.bg,textAlign:s.align,fontFamily:s.font?`'${s.font}',sans-serif`:undefined,fontSize:s.size?s.size*1.333:undefined,
  justifyContent:s.align==='center'?'center':s.align==='right'?'flex-end':undefined,
  alignItems:s.valign==='top'?'flex-start':s.valign==='middle'?'center':'flex-end',
  whiteSpace:s.wrap==='wrap'?'pre-wrap':'pre',overflow:s.wrap==='wrap'||s.wrap==='clip'?'hidden':undefined,
});
export function Grid(p:Props){
  const{scroller,rows,cols,freeze:[fr,fc],zoom,sel}=p;
  const[scroll,setScroll]=useState({x:0,y:0,w:1600,h:900});
  const[drag,setDrag]=useState<{dim:'r'|'c',i:number,size:number}|null>(null);
  const measure=()=>{const g=scroller.current!;setScroll({x:g.scrollLeft/zoom,y:g.scrollTop/zoom,w:g.clientWidth/zoom,h:g.clientHeight/zoom})};
  useLayoutEffect(()=>{measure();const o=new ResizeObserver(measure);o.observe(scroller.current!);return()=>o.disconnect()},[zoom]);
  const fRows=Array.from({length:Math.min(fr,rows.n)},(_,i)=>i).filter(i=>rows.size(i)),fCols=Array.from({length:Math.min(fc,cols.n)},(_,i)=>i).filter(i=>cols.size(i));
  const vRows=visible(rows,fr,scroll.y,scroll.h),vCols=visible(cols,fc,scroll.x,scroll.w);
  const r1=Math.min(sel[0],sel[2]),r2=Math.max(sel[0],sel[2]),c1=Math.min(sel[1],sel[3]),c2=Math.max(sel[1],sel[3]);
  const merged=new Map<string,Range|null>();
  for(const m of p.merges)for(let r=m[0];r<=m[2];r++)for(let c=m[1];c<=m[3];c++)merged.set(r+','+c,r===m[0]&&c===m[1]?m:null);

  const cell=(r:number,c:number,w=cols.size(c),h=rows.size(r))=>{
    const v=p.view(r,c),on=sel[0]===r&&sel[1]===c,inside=r>=r1&&r<=r2&&c>=c1&&c<=c2,s=v.style,b=s.border??{};
    const spillText=!s.wrap&&!v.cls.includes('num')&&v.text.length*7>w&&c+1<cols.n&&!p.view(r,c+1).text;
    return <div key={r+':'+c} data-cell={colName(c)+(r+1)} title={v.title}
      className={'cell '+v.cls+(on?' on':'')+(inside&&!on?' in':'')+(spillText?' spill':'')}
      style={{left:HW+cols.pos(c),top:HH+rows.pos(r),width:w,height:h,zIndex:spillText||on?1:undefined,...cellStyle(s)}}
      onMouseDown={e=>p.down(r,c,e)} onMouseEnter={e=>p.enter(r,c,e)} onDoubleClick={()=>p.double(r,c)} onContextMenu={e=>p.context(e,r,c)}>
      {on&&p.editor?p.editor:<span style={s.rotate?s.rotate==='stack'?{writingMode:'vertical-rl',textOrientation:'upright'}:{display:'inline-block',transform:`rotate(${-s.rotate}deg)`}:undefined}>{v.text}</span>}
      {b.t&&<u className="bt"/>}{b.r&&<u className="br"/>}{b.b&&<u className="bb"/>}{b.l&&<u className="bl"/>}
      {v.extra}
      {p.editable&&r===r1&&c===c1&&!p.editor&&<u className="mover" aria-label="Move range" title="Drag to move" onMouseDown={e=>{e.stopPropagation();e.preventDefault();p.move()}}/>}
      {p.editable&&r===r2&&c===c2&&!p.editor&&<u className="handle" aria-label="Fill handle" title="Drag to fill, or double-click to fill down" onDoubleClick={e=>{e.stopPropagation();p.fillDown()}} onMouseDown={e=>{e.stopPropagation();e.preventDefault();p.fill()}}/>}
    </div>;
  };
  const block=(rs:number[],cs:number[])=>{
    const out:ReactNode[]=[],done=new Set<Range>();
    for(const r of rs)for(const c of cs){
      const m=merged.get(r+','+c);
      if(m===undefined){out.push(cell(r,c));continue}
      const owner=m??p.merges.find(x=>r>=x[0]&&r<=x[2]&&c>=x[1]&&c<=x[3])!;
      // A merged cell is drawn once in each pane that shows any part of it.
      if(!done.has(owner)){done.add(owner);out.push(cell(owner[0],owner[1],cols.pos(owner[3]+1)-cols.pos(owner[1]),rows.pos(owner[2]+1)-rows.pos(owner[0])))}
    }
    return out;
  };
  const sizer=(dim:'r'|'c',i:number,d:Dim)=><u className={'sizer '+dim} aria-label={'Resize '+(dim==='c'?'column '+colName(i):'row '+(i+1))}
    onDoubleClick={e=>{e.stopPropagation();p.autofit(dim,i)}}
    onPointerDown={e=>{
      e.stopPropagation();e.preventDefault();
      const start=dim==='c'?e.clientX:e.clientY,orig=d.size(i);let next=orig;
      const move=(ev:PointerEvent)=>{next=Math.round(Math.max(dim==='c'?20:16,Math.min(dim==='c'?1000:600,orig+((dim==='c'?ev.clientX:ev.clientY)-start)/zoom)));setDrag({dim,i,size:next})};
      const up=()=>{removeEventListener('pointermove',move);removeEventListener('pointerup',up);setDrag(null);if(next!==orig)p.resize(dim,i,next)};
      addEventListener('pointermove',move);addEventListener('pointerup',up);
    }}/>;
  const colHead=(c:number)=><b key={'h'+c} className={'ch'+(c>=c1&&c<=c2?' hi':'')} style={{left:HW+cols.pos(c),width:cols.size(c)}}
    onMouseDown={e=>p.header('c',c,e)} onMouseEnter={e=>p.headerEnter('c',c,e)} onContextMenu={e=>p.context(e,0,c,'c')}>{colName(c)}{sizer('c',c,cols)}</b>;
  const rowHead=(r:number)=><b key={'h'+r} className={'rh'+(r>=r1&&r<=r2?' hi':'')} style={{top:HH+rows.pos(r),height:rows.size(r)}}
    onMouseDown={e=>p.header('r',r,e)} onMouseEnter={e=>p.headerEnter('r',r,e)} onContextMenu={e=>p.context(e,r,0,'r')}>{r+1}{sizer('r',r,rows)}</b>;
  const{scroller:_s,rows:_r,cols:_c,freeze:_f,zoom:_z,gridlines,merges:_m,sel:_l,view:_v,editor:_e,editable:_d,down:_a,enter:_b,double:_g,header:_h,headerEnter:_i,context:_j,resize:_k,autofit:_o,fill:_q,fillDown:_fd,move:_w,overlay,addRows,...rest}=p;
  return <div {...rest} className={'gridview'+(gridlines?'':' nolines')} ref={scroller} tabIndex={0} onScroll={measure}>
    <div className="sheet" style={{zoom,width:HW+cols.pos(cols.n),height:HH+rows.pos(rows.n)+(addRows?44:0)}}>
      {addRows&&<button className="addrows" style={{top:HH+rows.pos(rows.n)+8,left:HW+8}} onMouseDown={e=>e.stopPropagation()} onClick={addRows}>+ Add 1,000 more rows</button>}
      <div className="layer corner"><b className="all" onMouseDown={e=>p.header('c',-1,e)}/>{block(fRows,fCols)}{fCols.map(colHead)}{fRows.map(rowHead)}</div>
      <div className="layer top">{block(fRows,vCols)}{vCols.map(colHead)}</div>
      <div className="layer left">{block(vRows,fCols)}{vRows.map(rowHead)}</div>
      {block(vRows,vCols)}
      {fr>0&&<div className="layer top"><i className="freeze-r" style={{top:HH+rows.pos(fr)-1,width:HW+cols.pos(cols.n)}}/></div>}
      {fc>0&&<div className="layer left"><i className="freeze-c" style={{left:HW+cols.pos(fc)-1,height:HH+rows.pos(rows.n)}}/></div>}
      {drag&&(drag.dim==='c'?<i className="guide-c" style={{left:HW+cols.pos(drag.i)+drag.size,height:HH+rows.pos(rows.n)}}/>:<i className="guide-r" style={{top:HH+rows.pos(drag.i)+drag.size,width:HW+cols.pos(cols.n)}}/>)}
      {overlay}
    </div>
  </div>;
}
