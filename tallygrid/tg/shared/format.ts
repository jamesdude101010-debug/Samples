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
export const TIME_ZONES=['UTC','Asia/Karachi','Asia/Kolkata','Asia/Dubai','Asia/Riyadh','Asia/Dhaka','Asia/Singapore','Asia/Shanghai','Asia/Tokyo','Australia/Sydney','Europe/London','Europe/Berlin','Europe/Paris','Europe/Moscow','Africa/Cairo','America/New_York','America/Chicago','America/Denver','America/Los_Angeles','America/Sao_Paulo'] as const;
let zone:string|undefined;
/** The spreadsheet's time zone for TODAY, NOW and inserted dates; unset means this computer's. */
export const setClock=(z?:string)=>{try{if(z)new Intl.DateTimeFormat('en-US',{timeZone:z});zone=z||undefined}catch{zone=undefined}};
/** The current wall-clock time in that zone, held as if it were UTC. */
export function wallClock(at=new Date()){
  const p=Object.fromEntries(new Intl.DateTimeFormat('en-US',{timeZone:zone,hourCycle:'h23',year:'numeric',month:'2-digit',day:'2-digit',hour:'2-digit',minute:'2-digit',second:'2-digit'}).formatToParts(at).map(x=>[x.type,+x.value]));
  return Date.UTC(p.year,p.month-1,p.day,p.hour,p.minute,p.second);
}
const two=(n:number)=>String(n).padStart(2,'0');
export const isoDate=(n:number)=>{const d=fromSerial(n);return`${d.getUTCFullYear()}-${two(d.getUTCMonth()+1)}-${two(d.getUTCDate())}`};
export const isoTime=(n:number)=>{const d=fromSerial(n);return`${two(d.getUTCHours())}:${two(d.getUTCMinutes())}:${two(d.getUTCSeconds())}`};
export const FORMATS=['auto','plain','number','percent','scientific','accounting','financial','currency','currencyRounded','date','time','datetime','duration'] as const;
export type Format=typeof FORMATS[number];
const LIT=String.raw`(?:"[^";]*"|[$€£¥₹ \-+():/%])*`;
const SECTION=new RegExp(`^(${LIT})((?:[#0](?:[#0,]*[#0])?)?(?:\\.0*#*)?)(${LIT})$`);
export const CUSTOM='custom:';
const TOKEN=/yyyy|yy|mmmm|mmm|mm|m|dddd|ddd|dd|d|hh|h|ss|s|AM\/PM|"[^"]*"|[\/\-. ,:]/;
/** Splits a date or time pattern into tokens; null when it is not one. */
function dateTokens(p:string){
  const out=p.match(new RegExp(TOKEN.source,'gi'));
  return out&&out.join('').length===p.length&&out.some(t=>/^[ymdhs]/i.test(t))?out:null;
}
const MONTHS=['January','February','March','April','May','June','July','August','September','October','November','December'];
const DAYS=['Sunday','Monday','Tuesday','Wednesday','Thursday','Friday','Saturday'];
function dated(n:number,tokens:string[]){
  const d=fromSerial(n),h=d.getUTCHours(),half=tokens.some(t=>t.toUpperCase()==='AM/PM'),hour=half?h%12||12:h;
  const letters=tokens.filter(t=>/^[ymdhs]/i.test(t));
  return tokens.map(t=>{
    const k=t.toLowerCase(),at=letters.indexOf(t);
    // "m" means minutes when it follows hours or comes before seconds, as in Excel.
    if((k==='m'||k==='mm')&&(/^h/i.test(letters[at-1]??'')||/^s/i.test(letters[at+1]??'')))return k==='mm'?two(d.getUTCMinutes()):String(d.getUTCMinutes());
    switch(k){
      case'yyyy':return String(d.getUTCFullYear());case'yy':return two(d.getUTCFullYear()%100);
      case'mmmm':return MONTHS[d.getUTCMonth()];case'mmm':return MONTHS[d.getUTCMonth()].slice(0,3);
      case'mm':return two(d.getUTCMonth()+1);case'm':return String(d.getUTCMonth()+1);
      case'dddd':return DAYS[d.getUTCDay()];case'ddd':return DAYS[d.getUTCDay()].slice(0,3);
      case'dd':return two(d.getUTCDate());case'd':return String(d.getUTCDate());
      case'hh':return two(hour);case'h':return String(hour);
      case'ss':return two(d.getUTCSeconds());case's':return String(d.getUTCSeconds());
      case'am/pm':return h<12?'AM':'PM';
      default:return t.replace(/"/g,'');
    }
  }).join('');
}
export const isDatePattern=(p:string)=>p.length<=60&&dateTokens(p)!==null;
/** A date or time pattern, or a number pattern (up to positive;negative;zero). */
export function isPattern(p:string){
  if(isDatePattern(p))return true;
  const parts=p.split(';');
  return p.length<=60&&parts.length<=3&&parts.every(x=>{const m=SECTION.exec(x);return!!m&&/[#0]/.test(m[2])&&(m[2].split('.')[1]?.length??0)<=10&&m[2].split('.')[0].length<=20});
}
export function setCustomDecimals(p:string,decimals:number){
  if(!isPattern(p)||decimals<0||decimals>10)return p;
  return p.split(';').map(section=>{
    const m=SECTION.exec(section);
    if(!m)return section;
    const[,pre,body,post]=m;
    const[int]=body.split('.');
    return pre+int+(decimals?'.'+'0'.repeat(decimals):'')+post;
  }).join(';');
}
function custom(n:number,p:string,locale:string){
  const parts=p.split(';'),i=n<0&&parts.length>1?1:n===0&&parts.length>2?2:0;
  const[,pre,body,post]=SECTION.exec(parts[i])!,[int,dec='']=body.split('.');
  const pct=(pre+post).replace(/"[^"]*"/g,'').includes('%');
  const num=(Math.abs(n)*(pct?100:1)).toLocaleString(locale,{useGrouping:int.includes(','),minimumIntegerDigits:Math.max(1,int.split('0').length-1),minimumFractionDigits:dec.split('0').length-1,maximumFractionDigits:dec.length});
  const sign=n<0&&i===0&&/[1-9]/.test(num)?'-':'';
  const lit=(s:string)=>s.replace(/"/g,'');
  return sign+lit(pre)+num+lit(post);
}
/** Display text for an evaluated value under a number format. */
export function formatValue(v:string,format?:string,decimals?:number,locale='en-US',currency='USD'){
  if(v===''||v.trim()===''||format==='plain')return v;
  const n=Number(v);if(!Number.isFinite(n))return v;
  const fixed=(x:number,d:number,o:Intl.NumberFormatOptions={})=>x.toLocaleString(locale,{minimumFractionDigits:d,maximumFractionDigits:d,...o});
  if(format?.startsWith(CUSTOM)){const p=format.slice(CUSTOM.length);const t=isDatePattern(p)?dateTokens(p):null;return t?dated(n,t):isPattern(p)?custom(n,p,locale):v}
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
