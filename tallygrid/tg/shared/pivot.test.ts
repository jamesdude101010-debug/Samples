import {it,expect} from 'vitest';
import {pivotCells,Agg} from './pivot';
import {evaluator} from './formula';
const data=[['Fruit','Shop','Qty'],['Pear','A','3'],['a*','A','10'],['Pear','B',''],['pear','B','5'],['','A','99']];
const run=(agg:Agg,col?:number)=>{
  const out=pivotCells({sheet:'Data',range:[0,0,5,2],row:0,col,val:2,agg},(r,c)=>data[r][c]);
  const at=new Map(out.map(x=>[x.r+','+x.c,x.input]));
  const value=evaluator({input:(r:number,c:number,n?:string)=>n==='Data'?data[r]?.[c]??'':at.get(r+','+c)??'',names:{},current:'Pivot',regex:false,used:()=>[9,9]});
  return Array.from({length:Math.max(...out.map(x=>x.r))+1},(_,r)=>Array.from({length:Math.max(...out.map(x=>x.c))+1},(_,c)=>value.value(r,c)));
};
it('sums by row and column, ignoring blank groups and treating wildcards literally',()=>{
  expect(run('Sum',1)).toEqual([['Fruit','A','B','Total'],['a*',10,0,10],['Pear',3,5,8],['Total',13,5,18]]);
});
it('counts, averages and takes extremes without counting blank values',()=>{
  expect(run('Count').map(r=>r[1]).slice(1)).toEqual([1,2,3]);
  expect(run('Average')[2][1]).toBe(4);
  expect([run('Min')[2][1],run('Max')[2][1]]).toEqual([3,5]);
});
