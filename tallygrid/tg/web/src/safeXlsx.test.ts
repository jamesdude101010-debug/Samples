import {describe,it,expect,vi} from 'vitest';
import {importXlsx,workbookError} from './safeXlsx';
const fake=(reply?:unknown)=>{const w:any={terminate:vi.fn(),postMessage(){if(reply)setTimeout(()=>w.onmessage({data:reply}))}};return w};
describe('isolated XLSX import',()=>{
  it('returns data and terminates the worker',async()=>{
    const w=fake({data:[]});
    await expect(importXlsx(new ArrayBuffer(1),()=>w)).resolves.toEqual([]);
    expect(w.terminate).toHaveBeenCalled();
  });
  it('stops a parse that hangs',async()=>{
    const w=fake();
    await expect(importXlsx(new ArrayBuffer(1),()=>w,10)).rejects.toThrow('too long');
    expect(w.terminate).toHaveBeenCalled();
  });
  it('returns worker errors and terminates once',async()=>{
    const w=fake({error:'bad workbook'});
    await expect(importXlsx(new ArrayBuffer(1),()=>w)).rejects.toThrow('not a readable XLSX workbook');
    expect(w.terminate).toHaveBeenCalledTimes(1);
  });
  it('handles message delivery errors',async()=>{
    const w=fake();
    const pending=importXlsx(new ArrayBuffer(1),()=>w);
    w.onmessageerror();
    await expect(pending).rejects.toThrow('could not be read');
    expect(w.terminate).toHaveBeenCalledTimes(1);
  });
  it('handles synchronous transfer failures',async()=>{
    const w:any={terminate:vi.fn(),postMessage(){throw new Error('transfer failed')}};
    await expect(importXlsx(new ArrayBuffer(1),()=>w)).rejects.toThrow('transfer failed');
    expect(w.terminate).toHaveBeenCalledTimes(1);
  });
  it('does not expose parser implementation details',()=>{
    expect(workbookError("Can't find end of central directory").message).toBe('This file is not a readable XLSX workbook.');
  });
});
