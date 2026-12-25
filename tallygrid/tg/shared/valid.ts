import {parseDate} from './format';
/** One definition of the data validation rules, used by the browser and enforced by the server. */
export function isValid(x:{kind:string,values?:string[],min?:number,max?:number},input:string){
  if(input===''||input.startsWith('='))return true;
  if(x.kind==='list')return(x.values??[]).includes(input);
  if(x.kind==='checkbox')return/^(true|false)$/i.test(input);
  const n=Number(input),isNum=input.trim()!==''&&!Number.isNaN(n);
  if(x.kind==='number')return isNum&&(x.min===undefined||n>=x.min)&&(x.max===undefined||n<=x.max);
  // ISO dates must exist; slash dates may be written day first or month first.
  if(x.kind==='date'){const slash=/^\s*(\d\d?)\/(\d\d?)\/(\d{4})\s*$/.exec(input);
    if(slash){const[a,b,y]=[+slash[1],+slash[2],+slash[3]];return parseDate(`${y}-${a}-${b}`)!==null||parseDate(`${y}-${b}-${a}`)!==null}
    return parseDate(input)!==null}
  return!isNum;
}
