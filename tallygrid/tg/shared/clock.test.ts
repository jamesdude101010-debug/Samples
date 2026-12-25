import {it,expect,afterEach} from 'vitest';
import {setClock,wallClock} from './format';
afterEach(()=>setClock(undefined));
it('reads the clock in the chosen time zone, across a date line',()=>{
  const at=new Date('2026-12-25T20:30:00Z'),read=(z:string)=>{setClock(z);return new Date(wallClock(at)).toISOString().slice(0,16)};
  expect(read('Asia/Karachi')).toBe('2026-12-26T01:30');
  expect(read('America/New_York')).toBe('2026-12-25T15:30');
  expect(read('UTC')).toBe('2026-12-25T20:30');
});
