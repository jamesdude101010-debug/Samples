import {it,expect} from 'vitest';
import {capacity} from './capacity';
import {OrderDim} from './dim';
it('shows rows in blocks of 1,000 and never less than was added',()=>{
  for(const[used,rows]of[[350,1000],[1250,2000],[2700,3000],[4100,5000]])expect(capacity(undefined,used-1,100000)).toBe(rows);
  expect(capacity(undefined,-1,100000)).toBe(1000);
  expect(capacity(3000,10,100000)).toBe(3000);
});
it('draws rows in a view order without renumbering them',()=>{
  const d=new OrderDim(4,10,new Map([[1,0]]),[0,3,2,1]);
  expect([d.pos(3),d.pos(2),d.at(10),d.step(3,1),d.pos(4)]).toEqual([10,20,3,2,30]);
});
