import {it,expect} from 'vitest';
import Excel from 'exceljs';
import {toXlsx} from './files';
it('places pictures in the exported workbook at their cell and size',async()=>{
  const src='data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==';
  const data=await toXlsx([{name:'S',merges:[],colW:[200],rows:[],images:[{src,x:260,y:72,w:120,h:80}]}]);
  const book=new Excel.Workbook();await book.xlsx.load(data as any);
  const [img]=book.getWorksheet('S')!.getImages();
  expect(img.range.tl.nativeCol).toBe(1);expect(img.range.tl.nativeRow).toBe(2);
  expect(img.range.tl.nativeColOff).toBe(10*9525);
});
