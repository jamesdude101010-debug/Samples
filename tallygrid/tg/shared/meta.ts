/** Sheet and document settings: merge patches and range helpers shared by server and client. */
import {indexOf,Axis} from './axis';
export type Range=[number,number,number,number];
/** Keys holding id->value maps are patched entry by entry, so two people resizing different columns both win. */
export const MAP_KEYS=['colW','rowH','hiddenR','hiddenC','merges','names'];
export function patchMeta(meta:Record<string,any>,patch:Record<string,any>){
  const next:Record<string,any>={...meta},before:Record<string,any>={},after:Record<string,any>={};
  for(const[k,v]of Object.entries(patch)){
    if(MAP_KEYS.includes(k)){
      const m={...next[k]};before[k]={};after[k]={};
      for(const[id,x]of Object.entries<any>(v??{})){before[k][id]=m[id]??null;after[k][id]=x??null;if(x===null||x===false)delete m[id];else m[id]=x;if(x===false)after[k][id]=null}
      next[k]=m;
    }else{before[k]=next[k]??null;after[k]=v??null;if(v===null)delete next[k];else next[k]=v}
  }
  return{next,before,after};
}
/** Is the cell with these stable ids inside a range stored as ids? */
export function covers(layout:{rows:Axis,cols:Axis},[a,b,c,d]:Range,row:number,col:number){
  const r=indexOf(layout.rows,row),k=indexOf(layout.cols,col);
  return r>=0&&k>=0&&r>=indexOf(layout.rows,a)&&r<=indexOf(layout.rows,c)&&k>=indexOf(layout.cols,b)&&k<=indexOf(layout.cols,d);
}
/** Both ranges as [r1,c1,r2,c2] positions. */
export const overlaps=(a:Range,b:Range)=>a[0]<=b[2]&&a[2]>=b[0]&&a[1]<=b[3]&&a[3]>=b[1];
