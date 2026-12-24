export const EPOCH=Date.UTC(1899,11,30);
export const toSerial=(ms:number)=>(ms-EPOCH)/864e5;
export const fromSerial=(n:number)=>new Date(EPOCH+Math.round(n*864e5));
/** Recognises ISO and month/day/year dates. Returns null for anything else. */
export function parseDate(s:string):number|null{
  let m=/^\s*(\d{4})-(\d\d?)-(\d\d?)(?:[ T](\d\d?):(\d\d)(?::(\d\d))?)?\s*$/.exec(s),y:number,mo:number,d:number,rest:(string|undefined)[];
  if(m){[y,mo,d]=[+m[1],+m[2],+m[3]];rest=m.slice(4)}
  else{m=/^\s*(\d\d?)\/(\d\d?)\/(\d{4})\s*$/.exec(s);if(!m)return null;[mo,d,y]=[+m[1],+m[2],+m[3]];rest=[]}
  const ms=Date.UTC(y,mo-1,d,+(rest[0]??0),+(rest[1]??0),+(rest[2]??0));
  return new Date(ms).getUTCDate()===d&&mo>=1&&mo<=12?toSerial(ms):null;
}
const two=(n:number)=>String(n).padStart(2,'0');
export const isoDate=(n:number)=>{const d=fromSerial(n);return`${d.getUTCFullYear()}-${two(d.getUTCMonth()+1)}-${two(d.getUTCDate())}`};
export const isoTime=(n:number)=>{const d=fromSerial(n);return`${two(d.getUTCHours())}:${two(d.getUTCMinutes())}:${two(d.getUTCSeconds())}`};
export const FORMATS=['auto','plain','number','percent','scientific','accounting','financial','currency','currencyRounded','date','time','datetime','duration'] as const;
export type Format=typeof FORMATS[number];
/** Display text for an evaluated value under a number format. */
export function formatValue(v:string,format?:string,decimals?:number,locale='en-US',currency='USD'){
  if(v===''||v.trim()===''||format==='plain')return v;
  const n=Number(v);if(!Number.isFinite(n))return v;
  const fixed=(x:number,d:number,o:Intl.NumberFormatOptions={})=>x.toLocaleString(locale,{minimumFractionDigits:d,maximumFractionDigits:d,...o});
  const d=decimals,cur={style:'currency' as const,currency};
  switch(format){
    case'number':return fixed(n,d??2);
    case'percent':return fixed(n,d??2,{style:'percent'});
    case'scientific':return n.toExponential(d??2).replace('e','E').replace(/E([+-])(\d)$/,'E$10$2');
    case'currency':return fixed(n,d??2,cur);
    case'currencyRounded':return fixed(n,d??0,cur);
    case'accounting':return n<0?`(${fixed(-n,d??2,cur)})`:fixed(n,d??2,cur);
    case'financial':return n<0?`(${fixed(-n,d??2)})`:fixed(n,d??2);
    case'date':return isoDate(n);
    case'time':return isoTime(n);
    case'datetime':return isoDate(n)+' '+isoTime(n);
    case'duration':{const s=Math.round(Math.abs(n)*86400);return`${n<0?'-':''}${Math.floor(s/3600)}:${two(Math.floor(s/60)%60)}:${two(s%60)}`}
    default:return d===undefined?v:n.toFixed(d);
  }
}
