import {it,expect} from 'vitest';
import {TEMPLATES,templateCells} from './templates';
import {evaluator,Err} from '../shared/formula';
it('every template formula evaluates without an error',()=>{
  for(const[key,t]of Object.entries(TEMPLATES)){
    const cells=templateCells(t),at=new Map(cells.map(c=>[c.r+','+c.c,c.input]));
    const value=evaluator({input:(r:number,c:number)=>at.get(r+','+c)??'',names:{},current:'Sheet1',regex:false,used:()=>[t.rows.length-1,6]});
    for(const c of cells)if(c.input.startsWith('='))expect(value.value(+c.r,+c.c) instanceof Err,key+' '+c.input).toBe(false);
  }
});
