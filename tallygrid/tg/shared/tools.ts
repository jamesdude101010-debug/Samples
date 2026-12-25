import {offset} from './refs';
export type In={input:string,style:any};
export type Put={r:number,c:number,input:string,style?:any,clear?:boolean};
type Box=number[];
type Get=(r:number,c:number)=>In;
/** Copy the first row (or column) of the selection onto the rest; a one-line selection copies from the line before it. */
export function fill(get:Get,[r1,c1,r2,c2]:Box,down:boolean):Put[]{
  const from=down?(r1===r2?r1-1:r1):(c1===c2?c1-1:c1),out:Put[]=[];
  if(from<0)return out;
  for(let r=r1;r<=r2;r++)for(let c=c1;c<=c2;c++){
    if((down?r:c)===from)continue;
    const s=down?get(from,c):get(r,from);
    out.push({r,c,input:s.input.startsWith('=')?offset(s.input,down?r-from:0,down?0:c-from):s.input,style:{...s.style}});
  }
  return out;
}
export type Case='upper'|'lower'|'title';
/** Formulas are left alone. */
export function changeCase(get:Get,[r1,c1,r2,c2]:Box,to:Case):Put[]{
  const out:Put[]=[];
  for(let r=r1;r<=r2;r++)for(let c=c1;c<=c2;c++){
    const v=get(r,c).input;if(!v||v.startsWith('='))continue;
    const next=to==='upper'?v.toUpperCase():to==='lower'?v.toLowerCase():v.toLowerCase().replace(/(^|[\s\-(])(\p{L})/gu,(_,a,b)=>a+b.toUpperCase());
    if(next!==v)out.push({r,c,input:next});
  }
  return out;
}
/** "Rs 1,200" or "$ 3,400.50" to plain numbers. Codes with leading zeros are kept. */
export function toNumbers(get:Get,[r1,c1,r2,c2]:Box):Put[]{
  const out:Put[]=[];
  for(let r=r1;r<=r2;r++)for(let c=c1;c<=c2;c++){
    const v=get(r,c).input,m=/^\s*(-)?\s*(?:Rs\.?|PKR|\$|€|£|₹)?\s*(-)?(\d{1,3}(?:,\d{3})+|\d+)(\.\d+)?\s*$/i.exec(v);
    if(!m||(m[1]&&m[2])||/^0\d/.test(m[3]))continue;
    const next=(m[1]||m[2]||'')+m[3].replace(/,/g,'')+(m[4]??'');
    if(next!==v)out.push({r,c,input:next});
  }
  return out;
}
export const numberRows=([r1,c1,r2]:Box):Put[]=>Array.from({length:r2-r1+1},(_,i)=>({r:r1+i,c:c1,input:String(i+1)}));
/** Rearrange whole rows of the selection: order[i] is the row that moves to position i. */
export function arrange(get:Get,[r1,c1,r2,c2]:Box,order:number[]):Put[]{
  return arrangeRows(get,Array.from({length:r2-r1+1},(_,i)=>r1+i),c1,c2,order);
}
/** The same for a list of rows that need not be next to each other, such as the visible rows of a filtered range. */
export function arrangeRows(get:Get,rows:number[],c1:number,c2:number,order:number[]):Put[]{
  return order.flatMap((from,i)=>Array.from({length:c2-c1+1},(_,j)=>{
    const s=get(rows[from],c1+j);
    return{r:rows[i],c:c1+j,input:s.input.startsWith('=')?offset(s.input,rows[i]-rows[from],0):s.input,style:{...s.style},clear:true};
  }));
}
export const reversed=(n:number)=>Array.from({length:n},(_,i)=>n-1-i);
export function shuffled(n:number,random=Math.random){const a=Array.from({length:n},(_,i)=>i);for(let i=n-1;i>0;i--){const j=Math.floor(random()*(i+1));[a[i],a[j]]=[a[j],a[i]]}return a}
export function stats(values:string[]){
  const filled=values.filter(v=>v!==''),n=filled.filter(v=>v.trim()!==''&&Number.isFinite(Number(v))).map(Number).sort((a,b)=>a-b);
  const sum=n.reduce((a,b)=>a+b,0),mean=n.length?sum/n.length:0,mid=n.length>>1;
  return{filled:filled.length,blank:values.length-filled.length,unique:new Set(filled).size,numbers:n.length,sum,mean,
    median:n.length?(n.length%2?n[mid]:(n[mid-1]+n[mid])/2):0,min:n[0]??0,max:n.at(-1)??0,
    deviation:n.length>1?Math.sqrt(n.reduce((a,b)=>a+(b-mean)**2,0)/(n.length-1)):0};
}
export const wordCount=(values:string[])=>({words:values.join(' ').split(/\s+/).filter(Boolean).length,characters:values.reduce((a,v)=>a+[...v].length,0)});
