import {describe,it,expect} from 'vitest';
import {toXlsx,fromXlsx} from './files';

describe('XLSX import/export',()=>{
  it('round-trips values, formulas and merges',async()=>{
    const data=await toXlsx([{
      name:'Sheet 1',
      rows:[
        [{input:'Name',value:'Name',text:'Name',style:{bold:true,bg:'#ffff00'}},{input:'42',value:'42',text:'42',style:{format:'number'}}],
        [{input:'=A1&B1',value:'Name42',text:'Name42',style:{}},{input:'',value:'',text:'',style:{}}]
      ],
      merges:[[0,0,0,1]],
      colW:[100,120]
    }]);
    const imported=await fromXlsx(data as ArrayBuffer);
    expect(imported).toHaveLength(1);
    expect(imported[0].name).toBe('Sheet 1');
    expect(imported[0].merges).toEqual([[0,0,0,1]]);
    expect(imported[0].cells).toContainEqual(expect.objectContaining({r:0,c:0,input:'Name',style:expect.objectContaining({bg:'#ffff00'})}));
    expect(imported[0].cells).toContainEqual(expect.objectContaining({r:1,c:0,input:'=A1&B1'}));
  });
  it('round-trips custom number formats',async()=>{
    const data=await toXlsx([{
      name:'Formats',
      rows:[[
        {input:'1234.5',value:'1234.5',text:'1,234.500',style:{format:'custom:#,##0.000'}},
        {input:'-1234',value:'-1234',text:'(Rs 1,234)',style:{format:'custom:"Rs "#,##0;("Rs "#,##0)'}}
      ]],
      merges:[],
      colW:[100,100]
    }]);
    const imported=await fromXlsx(data as ArrayBuffer);
    expect(imported[0].cells).toContainEqual(expect.objectContaining({r:0,c:0,style:expect.objectContaining({format:'custom:#,##0.000'})}));
    expect(imported[0].cells).toContainEqual(expect.objectContaining({r:0,c:1,style:expect.objectContaining({format:'custom:"Rs "#,##0;("Rs "#,##0)'})}));
  });
});
