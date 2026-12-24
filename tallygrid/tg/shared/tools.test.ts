import {it,expect} from 'vitest';
import {fill,changeCase,toNumbers,arrange,reversed,shuffled,stats,wordCount} from './tools';
const grid=(rows:string[][])=>(r:number,c:number)=>({input:rows[r]?.[c]??'',style:{}});
const inputs=(x:{input:string}[])=>x.map(v=>v.input);
it('fills, changes case, converts and rearranges',()=>{
  expect(inputs(fill(grid([['=B1*2'],[''],['']]),[0,0,2,0],true))).toEqual(['=B2*2','=B3*2']);
  expect(inputs(fill(grid([['=A2','']]),[0,1,0,1],false))).toEqual(['=B2']);
  expect(inputs(changeCase(grid([['aLI khan','=a1']]),[0,0,0,1],'title'))).toEqual(['Ali Khan']);
  expect(inputs(toNumbers(grid([['Rs 1,200','007','-$3.50','12,34','abc']]),[0,0,0,4]))).toEqual(['1200','-3.50']);
  expect(inputs(arrange(grid([['a'],['b'],['c']]),[0,0,2,0],reversed(3)))).toEqual(['c','b','a']);
  expect([...shuffled(5)].sort()).toEqual([0,1,2,3,4]);
});
it('summarises values',()=>{
  expect(stats(['4','1','','x','4'])).toMatchObject({filled:4,blank:1,unique:3,numbers:3,sum:9,median:4,min:1,max:4});
  expect(wordCount(['two words','one'])).toEqual({words:3,characters:12});
});
