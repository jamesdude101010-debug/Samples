/** Conditions shared by filters and conditional formatting. */
import {parseDate} from '../../shared/format';
import {compare,Val} from '../../shared/formula';
export const CONDITIONS:[string,string,number][]=[
  ['empty','Is empty',0],['notEmpty','Is not empty',0],['contains','Text contains',1],['notContains','Text does not contain',1],['starts','Text starts with',1],['ends','Text ends with',1],['exactly','Text is exactly',1],
  ['dateIs','Date is',1],['dateBefore','Date is before',1],['dateAfter','Date is after',1],
  ['gt','Greater than',1],['gte','Greater than or equal to',1],['lt','Less than',1],['lte','Less than or equal to',1],['eq','Is equal to',1],['neq','Is not equal to',1],['between','Is between',2],['notBetween','Is not between',2],
  ['formula','Custom formula is',1],
];
export function matches(op:string,value:Val,text:string,v='',v2=''):boolean{
  const t=text.toLowerCase(),q=v.toLowerCase();
  if(op==='empty')return text==='';if(op==='notEmpty')return text!=='';
  if(op==='contains')return t.includes(q);if(op==='notContains')return !t.includes(q);
  if(op==='starts')return t.startsWith(q);if(op==='ends')return t.endsWith(q);if(op==='exactly')return t===q;
  if(value==='')return false;
  const num=(s:string)=>{const n=Number(s);return s.trim()!==''&&!Number.isNaN(n)?n:parseDate(s)??s};
  if(op.startsWith('date')){const d=parseDate(v);if(d===null||typeof value!=='number')return false;const x=Math.floor(value);return op==='dateIs'?x===d:op==='dateBefore'?x<d:x>d}
  const a=num(v);
  if(op==='eq')return compare(value,a)===0;if(op==='neq')return compare(value,a)!==0;
  if(typeof value!==typeof a)return false;
  const d=compare(value,a);
  if(op==='gt')return d>0;if(op==='gte')return d>=0;if(op==='lt')return d<0;if(op==='lte')return d<=0;
  const inside=d>=0&&compare(value,num(v2))<=0;
  return op==='between'?inside:op==='notBetween'?!inside:false;
}
export function mix(a:string,b:string,t:number){
  const p=(h:string)=>[1,3,5].map(i=>parseInt(h.slice(i,i+2),16)),x=p(a),y=p(b);
  return'#'+x.map((v,i)=>Math.round(v+(y[i]-v)*t).toString(16).padStart(2,'0')).join('');
}
