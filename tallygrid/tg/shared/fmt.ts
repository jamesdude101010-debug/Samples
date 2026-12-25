/** Range formatting: ordered layers kept in the sheet settings, so blank cells need no record of their own. */
import {indexOf,Axis} from './axis';
import {overlaps,Range} from './meta';
/** `range` holds stable ids, like every other stored range. A `clear` layer removes what earlier layers set. */
export type Layer={range:Range,style?:Record<string,any>,clear?:boolean};
type Layout={rows:Axis,cols:Axis};
const at=(l:Layout,[a,b,c,d]:Range):Range=>[indexOf(l.rows,a),indexOf(l.cols,b),indexOf(l.rows,c),indexOf(l.cols,d)];
const inside=(outer:Range,x:Range)=>x[0]>=outer[0]&&x[1]>=outer[1]&&x[2]<=outer[2]&&x[3]<=outer[3];
const canon=(v:any):string=>v&&typeof v==='object'?'{'+Object.keys(v).sort().map(k=>k+':'+canon(v[k])).join()+'}':JSON.stringify(v??null);
/** A border naming some sides adds them to what is there; an empty one removes all borders. */
export const addsSides=(patch:Record<string,any>)=>!!patch.border&&Object.keys(patch.border).length>0;
export const combine=(base:Record<string,any>,patch:Record<string,any>)=>({...base,...patch,...(addsSides(patch)&&{border:{...base.border,...patch.border}})});
/** Looks up styles by position. A cell marked `own` ignores the layers. */
export function styler(layout:Layout,fmt:Layer[]|undefined){
  const list=(fmt??[]).flatMap(l=>{const p=at(layout,l.range);return p.every(v=>v>=0)?[{...l,p}]:[]});
  const under=(r:number,c:number)=>{
    let out:Record<string,any>={};
    for(const{p,style,clear}of list)if(r>=p[0]&&r<=p[2]&&c>=p[1]&&c<=p[3])out=clear?{}:combine(out,style??{});
    return out;
  };
  return{
    under,
    layered:list.length>0,
    /** Some layer can make rows taller. */
    tall:list.some(l=>l.style?.wrap==='wrap'||l.style?.size>10),
    /** What the cell at this position looks like. Returns the same object when the layers change nothing. */
    style:(r:number,c:number,cell:Record<string,any>):Record<string,any>=>{
      if(cell.own){const{own:_,...rest}=cell;return rest}
      if(!list.length)return cell;
      const base=under(r,c);return Object.keys(base).length?{...base,...cell}:cell;
    },
  };
}
/** The style to store on a cell that must look like `want` at a place where the layers give `base`. */
export const settle=(want:Record<string,any>,base:Record<string,any>)=>canon(want)===canon(base)?{}:{...want,own:true};
/** Add one formatting action on top of the layers, dropping whatever it completely replaces. */
export function compose(layout:Layout,fmt:Layer[],range:Range,change:{set?:Record<string,any>,clear?:boolean}){
  const area=at(layout,range),out:Layer[]=[];
  for(const l of fmt){
    const p=at(layout,l.range);
    if(!inside(area,p)){out.push(l);continue}
    if(change.clear)continue;
    if(l.clear){out.push(l);continue}
    const style=Object.fromEntries(Object.entries(l.style??{}).filter(([k])=>!(k in change.set!)||(k==='border'&&addsSides(change.set!))));
    if(Object.keys(style).length)out.push({...l,style});
  }
  if(change.clear){if(out.some(l=>!l.clear&&overlaps(area,at(layout,l.range))))out.push({range,clear:true})}
  else{
    const last=out[out.length-1];
    if(last&&!last.clear&&canon(last.range)===canon(range))out[out.length-1]={range,style:combine(last.style??{},change.set!)};
    else out.push({range,style:change.set});
  }
  return out;
}
