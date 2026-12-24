import {describe,it,expect,vi} from 'vitest';
import {importXlsx} from './safeXlsx';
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
});
