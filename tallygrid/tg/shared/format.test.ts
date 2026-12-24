import {describe,expect,it} from 'vitest';
import {formatValue,isPattern} from './format';
describe('custom number formats',()=>{
  const f=(v:string,p:string)=>formatValue(v,'custom:'+p);
  it('formats sections, literals and percent',()=>{
    expect(f('1234.5','#,##0.000')).toBe('1,234.500');
    expect(f('-1234','"Rs "#,##0;("Rs "#,##0)')).toBe('(Rs 1,234)');
    expect(f('0.256','0.0%')).toBe('25.6%');
    expect(f('7','000')).toBe('007');
    expect(f('0','0;-0;"-"0')).toBe('-0');
    expect(f('-0.001','0.00')).toBe('0.00');
    expect(f('abc','0.00')).toBe('abc');
  });
  it('rejects unsupported patterns',()=>{
    for(const p of ['','yyyy-mm-dd','abc','0,','0;0;0;0','0.00000000000'])expect(isPattern(p)).toBe(false);
  });
});
