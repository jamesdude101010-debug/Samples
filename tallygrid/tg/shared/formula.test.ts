import {test,expect} from 'vitest';
import {evaluator,Area} from './formula';
import {offset,shift,renameSheet} from './refs';
import {Dim} from './dim';
import {formatValue} from './format';

const sheets:Record<string,string[][]>={
  '':[['apple','3','1.5','2026-01-31'],['banana','5','0.25','2026-03-01'],['cherry','2','4','2025-12-31'],['apple','7','2','']],
  data:[['10','20'],['30','=A1+B1']],
};
const names:Record<string,Area>={QTY:{r1:0,c1:1,r2:3,c2:1}};
const run=(f:string)=>{
  const cells:Record<string,string>={'10,0':f};
  const get=(r:number,c:number,s?:string)=>(s===undefined?cells[r+','+c]??sheets[''][r]?.[c]:sheets[s.toLowerCase()]?.[r]?.[c])??'';
  return evaluator({input:get,names,used:s=>s===undefined?[10,5]:sheets[s.toLowerCase()]?[1,1]:null,anchors:[[10,0]]});
};
const calc=(f:string)=>run(f)(10,0);
test.each<[string,string]>([
  ['=SUM(B1:B4)*2','34'],['=SUM(B:B)','17'],['=SUM(QTY)','17'],['=AVERAGE(B1:B4)','4.25'],['=MEDIAN(B1:B4)','4'],['=0.1+0.2','0.3'],['=50%*8','4'],['=-2^2','4'],
  ['=COUNTIF(A1:A4,"apple")','2'],['=COUNTIF(B1:B4,">=3")','3'],['=COUNTIF(A1:A4,"*an*")','1'],['=COUNTIFS(A1:A4,"apple",B1:B4,">5")','1'],
  ['=SUMIF(A1:A4,"apple",B1:B4)','10'],['=SUMIFS(B1:B4,A1:A4,"<>apple")','7'],['=AVERAGEIF(B1:B4,"<4")','2.5'],
  ['=VLOOKUP("banana",A1:C4,2,FALSE)','5'],['=VLOOKUP("kiwi",A1:C4,2,FALSE)','#N/A'],['=IFNA(VLOOKUP("kiwi",A1:C4,2,0),"none")','none'],
  ['=HLOOKUP("apple",A1:C4,3,FALSE)','cherry'],['=XLOOKUP("cherry",A1:A4,C1:C4)','4'],['=XLOOKUP("kiwi",A1:A4,C1:C4,"?")','?'],['=XLOOKUP("apple",A1:A4,B1:B4,,0,-1)','7'],
  ['=INDEX(A1:C4,2,3)','0.25'],['=MATCH("cherry",A1:A4,0)','3'],['=MATCH(6,{1,3,5,9},1)','3'],
  ['=IFERROR(1/0,"x")','x'],['=1/0','#DIV/0!'],['=NOPE(1)','#NAME?'],['=IF(B1>1,"big",1/0)','big'],['=IFS(B1>9,1,B1>2,2)','2'],['=SWITCH("b","a",1,"b",2,3)','2'],
  ['=TEXTJOIN(", ",TRUE,A1:A3)','apple, banana, cherry'],['=UPPER(LEFT(A1,3))&LEN(A2)','APP6'],['=SUBSTITUTE("a-b-c","-","+",2)','a-b+c'],['=PROPER("hELLO wORLD")','Hello World'],
  ['=REGEXMATCH(A2,"^ban")','TRUE'],['=REGEXEXTRACT("id-42","\\d+")','42'],['=REGEXREPLACE("a1b2","\\d","")','ab'],['=REGEXMATCH("aaaa","(a+)+$")','#VALUE!'],
  ['=YEAR(D1)*100+MONTH(D1)','202601'],['=DAY(EOMONTH(D1,1))','28'],['=D2-D1','29'],['=DATE(2026,12,23)-DATE(2026,1,1)','356'],['=TEXT(DATE(2026,3,5),"yyyy/mm/dd")','2026/03/05'],
  ['=SUMPRODUCT(B1:B4,C1:C4)','27.75'],['=ROUND(1.005,2)','1.01'],['=ROUNDDOWN(-2.7)','-2'],['=MOD(-7,3)','2'],
  ['=Data!A1+data!B2','40'],["=SUM('Data'!A1:B2)",'90'],['=Missing!A1','#REF!'],
  ['=A11','#CIRC!'],['=ARRAYFORMULA(SUM(B1:B4*C1:C4))','27.75'],['=SUM(FILTER(B1:B4,A1:A4="apple"))','10'],['=B1:B2+1','#VALUE!'],
])('%s → %s',(f,want)=>expect(calc(f)).toBe(want));
test('arrays spill into empty cells and report blocked ranges',()=>{
  const v=run('=SORT(UNIQUE(A1:A4),1,FALSE)');
  expect([v(10,0),v(11,0),v(12,0),v(13,0)]).toEqual(['cherry','banana','apple','']);
  const grid=['=TRANSPOSE({1,2,3})','','x'];
  expect(evaluator({input:(r,c)=>c===0?grid[r]??'':'',anchors:[[0,0]]})(0,0)).toBe('#REF!');
  const split=evaluator({input:(r,c)=>r===0&&c===0?'=SPLIT("a,b",",")':'',anchors:[[0,0]]});
  expect([split(0,1),split(0,0)]).toEqual(['b','a']);
});
test('long dependency chains do not overflow',()=>{
  const v=evaluator({input:(r,c)=>c?'':r===0?'1':`=A${r}+1`,used:()=>[49999,0]});
  expect(v(49999,0)).toBe('50000');
});
test('date and percent inputs imply a format',()=>{
  const v=evaluator((r,c)=>['2026-12-23','25%','=TODAY()'][c]??'');
  expect([v.kind(0,0),v.kind(0,1),v.kind(0,2)]).toEqual(['date','percent','date']);
  expect(formatValue(v(0,0),'date')).toBe('2026-12-23');
});
test('reference rewriting',()=>{
  expect(offset('=A1+$B$2+Data!C3+SUM(D:D)&"A1"',1,1)).toBe('=B2+$B$2+Data!D4+SUM(E:E)&"A1"');
  expect(shift('=SUM(A1:A3)+Data!A2',{dim:'r',at:1,n:1})).toBe('=SUM(A1:A4)+Data!A2');
  expect(shift('=A2+Data!A2',{dim:'r',at:0,n:1},s=>s==='Data')).toBe('=A2+Data!A3');
  expect(renameSheet("=Data!A1+'Data'!B2+Other!C1",'data','My data')).toBe("='My data'!A1+'My data'!B2+Other!C1");
  expect(shift('=LOG10(A1)',{dim:'r',at:0,n:1})).toBe('=LOG10(A2)');
});
test('sparse row sizes',()=>{
  const d=new Dim(100000,24,new Map([[0,48],[2,0],[500,100]]));
  expect([d.pos(1),d.pos(3),d.at(47),d.at(48),d.step(1,1),d.step(0,-1)]).toEqual([48,72,0,1,3,0]);
  expect(d.pos(100000)).toBe(2400000+24-24+76);
});
