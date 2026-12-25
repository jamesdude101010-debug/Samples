/** One definition of the data validation rules, used by the browser and enforced by the server. */
export function isValid(x:{kind:string,values?:string[],min?:number,max?:number},input:string){
  if(input===''||input.startsWith('='))return true;
  if(x.kind==='list')return(x.values??[]).includes(input);
  if(x.kind==='checkbox')return/^(true|false)$/i.test(input);
  const n=Number(input),isNum=input.trim()!==''&&!Number.isNaN(n);
  if(x.kind==='number')return isNum&&(x.min===undefined||n>=x.min)&&(x.max===undefined||n<=x.max);
  if(x.kind==='date')return/^\d{4}-\d\d?-\d\d?|^\d\d?\/\d\d?\/\d{4}$/.test(input);
  return!isNum;
}
