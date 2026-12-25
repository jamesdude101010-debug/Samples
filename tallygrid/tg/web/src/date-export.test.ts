import {it,expect} from 'vitest';
import Excel from 'exceljs';
import {toXlsx} from './files';
import {parseDate,toSerial} from '../../shared/format';
it('exports a date with a custom pattern as a real Excel date',async()=>{
  const data=await toXlsx([{name:'S',merges:[],colW:[],rows:[[{input:'2026-03-05',value:String(toSerial(Date.UTC(2026,2,5))),text:'05/03/2026',style:{format:'custom:dd/mm/yyyy'}}]]}]);
  const book=new Excel.Workbook();await book.xlsx.load(data as any);
  const cell=book.getWorksheet('S')!.getCell('A1');
  expect(cell.numFmt).toBe('dd/mm/yyyy');expect(cell.value).toEqual(new Date(Date.UTC(2026,2,5)));
  expect(parseDate('2026-03-05')).not.toBeNull();
});
