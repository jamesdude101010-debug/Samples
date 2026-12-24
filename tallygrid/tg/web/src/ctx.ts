import type {Sheet,Cell} from './sync';
import type {Range} from '../../shared/meta';
import type {Val} from '../../shared/formula';
/** What panels and dialogs may use. Ranges here are positions [r1,c1,r2,c2]; settings store stable ids. */
export type Ctx={
  id:string,title:string,role:string,can:boolean,sheet:Sheet,sheets:Sheet[],docMeta:any,
  box:Range,cursor:[number,number],rows:number,cols:number,
  get:(r:number,c:number)=>Cell,text:(r:number,c:number)=>string,value:(r:number,c:number)=>Val|{code:string},
  extent:()=>[number,number],
  a1:(x:Range)=>string,parseA1:(s:string)=>Range|null,toIds:(x:Range)=>Range,fromIds:(x:Range)=>Range|null,
  write:(list:{r:number,c:number,input?:string,style?:object,clear?:boolean}[])=>boolean,
  patch:(p:object)=>void,send:(body:object)=>void,select:(x:Range)=>void,setNote:(s:string)=>void,
};
