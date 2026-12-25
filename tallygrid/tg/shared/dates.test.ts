import {it,expect} from 'vitest';
import {formatValue,parseDate,isPattern} from './format';
it('formats dates and times with custom patterns',()=>{
  const n=String(parseDate('2026-03-05 14:07:09'));
  const f=(p:string)=>formatValue(n,'custom:'+p);
  expect(f('dd/mm/yyyy')).toBe('05/03/2026');
  expect(f('d mmm yy')).toBe('5 Mar 26');
  expect(f('dddd, mmmm d, yyyy')).toBe('Thursday, March 5, 2026');
  expect(f('h:mm:ss AM/PM')).toBe('2:07:09 PM');
  expect(f('hh:mm')).toBe('14:07');
  expect(f('"Due" d-m')).toBe('Due 5-3');
  expect(isPattern('#,##0.00')).toBe(true);
  expect(isPattern('-')).toBe(false);
});
