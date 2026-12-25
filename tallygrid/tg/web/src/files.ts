import {CUSTOM,isPattern,isDatePattern,parseDate,fromSerial} from '../../shared/format';
import type {Sheet,Cell} from './sync';
import {writeRules,readRules,ValidRule,CondRule} from './xlsxRules';
/** RFC 4180 parser. */
export function parseDelimited(text:string,sep:string):string[][]{
  const out:string[][]=[];let row:string[]=[],f='',quoted=false;
  text=text.replace(/^\uFEFF/,'');
  for(let i=0;i<text.length;i++){
    const ch=text[i];
    if(quoted){if(ch==='"'){if(text[i+1]==='"'){f+='"';i++}else quoted=false}else f+=ch}
    else if(ch==='"'&&f==='')quoted=true;
    else if(ch===sep){row.push(f);f=''}
    else if(ch==='\n'||ch==='\r'){if(ch==='\r'&&text[i+1]==='\n')i++;row.push(f);out.push(row);row=[];f=''}
    else f+=ch;
  }
  if(f!==''||row.length){row.push(f);out.push(row)}
  return out;
}
export const detectSeparator=(text:string)=>{const line=text.slice(0,2000).split('\n')[0];return[',','\t',';'].map(s=>[s,line.split(s).length] as const).sort((a,b)=>b[1]-a[1])[0][0]};
/** Cells that would be read as a formula by another spreadsheet are prefixed with an apostrophe. */
export const safeText=(v:string)=>/^[=+\-@\t\r]/.test(v)&&Number.isNaN(Number(v))?"'"+v:v;
export const toDelimited=(rows:string[][],sep:string)=>rows.map(r=>r.map(safeText).map(v=>sep===','?/[",\r\n]/.test(v)?`"${v.replace(/"/g,'""')}"`:v:v.replace(/[\t\r\n]+/g,' ')).join(sep)).join('\r\n');
export const escapeHtml=(s:string)=>s.replace(/[&<>"]/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;'}[c]!));
export function download(name:string,data:BlobPart,type:string){
  const a=document.createElement('a');a.href=URL.createObjectURL(new Blob([data],{type}));a.download=name.replace(/[\\/:*?"<>|]+/g,'_');a.click();
  setTimeout(()=>URL.revokeObjectURL(a.href),1000);
}
export type Layout={colW:Record<number,number>,rowH:Record<number,number>,hiddenR:number[],hiddenC:number[],freeze?:[number,number],valid?:ValidRule[],cond?:CondRule[]};
export type Table={layout?:Layout,images?:{src:string,x:number,y:number,w:number,h:number}[],rowH?:Record<number,number>,moreColW?:Record<number,number>,name:string,rows:{input:string,value:string,text:string,style:any}[][],merges:number[][],colW:(number|undefined)[]};
const argb=(c?:string)=>c?{argb:'FF'+c.slice(1).toUpperCase()}:undefined;
const hex=(c:any)=>typeof c?.argb==='string'?'#'+c.argb.slice(-6).toLowerCase():undefined;
const NUMFMT:Record<string,string>={number:'#,##0.00',percent:'0.00%',scientific:'0.00E+00',currency:'$#,##0.00',currencyRounded:'$#,##0',accounting:'$#,##0.00;($#,##0.00)',financial:'#,##0.00;(#,##0.00)',date:'yyyy-mm-dd',time:'hh:mm:ss',datetime:'yyyy-mm-dd hh:mm:ss',duration:'[h]:mm:ss',plain:'@'};
export async function toXlsx(tables:Table[]){
  const{default:Excel}=await import('exceljs');const book=new Excel.Workbook();
  for(const t of tables){
    const ws=book.addWorksheet(t.name.replace(/[\\/?*[\]:]/g,'_').slice(0,31));
    t.rows.forEach((row,r)=>row.forEach((x,c)=>{
      const s=x.style,cell=ws.getCell(r+1,c+1);
      if(x.input==='')void 0;
      else if(x.input.startsWith('='))cell.value={formula:x.input.slice(1),result:x.value!==''&&!Number.isNaN(Number(x.value))?Number(x.value):x.value};
      else cell.value=x.value!==''&&!Number.isNaN(Number(x.value))&&!/^0\d/.test(x.input)?Number(x.value):x.input;
      // Excel only applies a date format to a real date, not to date text.
      if(!x.input.startsWith('=')&&(s.format==='date'||(s.format?.startsWith(CUSTOM)&&isDatePattern(s.format.slice(CUSTOM.length))))){const day=parseDate(x.input);if(day!==null)cell.value=fromSerial(day)}
      if(s.bold||s.italic||s.underline||s.strike||s.color||s.size||s.font)cell.font={bold:s.bold,italic:s.italic,underline:s.underline,strike:s.strike,color:argb(s.color),size:s.size,name:s.font};
      if(s.bg)cell.fill={type:'pattern',pattern:'solid',fgColor:argb(s.bg)};
      if(s.align||s.valign||s.wrap)cell.alignment={horizontal:s.align,vertical:s.valign,wrapText:s.wrap==='wrap'};
      if(s.format?.startsWith(CUSTOM))cell.numFmt=s.format.slice(CUSTOM.length);else if(s.format&&NUMFMT[s.format])cell.numFmt=NUMFMT[s.format];
      if(s.border){const line={style:'thin' as const};cell.border={top:s.border.t?line:undefined,right:s.border.r?line:undefined,bottom:s.border.b?line:undefined,left:s.border.l?line:undefined}}
      if(s.note)cell.note=s.note;
    }));
    if(t.layout)writeRules(ws,t.layout.valid??[],t.layout.cond??[]);
    for(const[a,b,c,d]of t.merges)ws.mergeCells(a+1,b+1,c+1,d+1);
    t.colW.forEach((w,i)=>{ws.getColumn(i+1).width=(w??100)/7});
    const l=t.layout;
    if(l){
      for(const[i,h]of Object.entries(l.rowH))ws.getRow(+i+1).height=h*.75;
      for(const i of l.hiddenR)ws.getRow(i+1).hidden=true;
      for(const i of l.hiddenC)ws.getColumn(i+1).hidden=true;
      if(l.freeze)ws.views=[{state:'frozen',ySplit:l.freeze[0],xSplit:l.freeze[1]}];
    }
    for(const p of t.images??[]){
      // Screen positions include the 50px row header and 24px column header.
      const find=(px:number,size:(i:number)=>number)=>{let i=0;while(px>=size(i)&&i<5000)px-=size(i++);return[i,px]as const};
      const wide=(i:number)=>t.colW[i]??t.moreColW?.[i]??100,tall=(i:number)=>t.rowH?.[i]??24;
      const[col,dx]=find(Math.max(0,p.x-50),wide),[row,dy]=find(Math.max(0,p.y-24),tall);
      for(let i=0;i<=col;i++)ws.getColumn(i+1).width=wide(i)/7;
      for(let i=0;i<=row;i++)ws.getRow(i+1).height=tall(i)*.75;
      const image=book.addImage({base64:p.src,extension:p.src.startsWith('data:image/jpeg')?'jpeg':'png'});
      ws.addImage(image,{tl:{nativeCol:col,nativeColOff:Math.round(dx*9525),nativeRow:row,nativeRowOff:Math.round(dy*9525)} as any,ext:{width:p.w,height:p.h}});
    }
  }
  return book.xlsx.writeBuffer();
}
export type Imported={name:string,cells:{r:number,c:number,input:string,style?:any}[],merges:number[][],layout?:Layout};
const FONTS=['IBM Plex Sans','Arial','Georgia','Courier New','Times New Roman','Verdana'];
export async function fromXlsx(data:ArrayBuffer):Promise<Imported[]>{
  const{default:Excel}=await import('exceljs');const book=new Excel.Workbook();await book.xlsx.load(data);
  return book.worksheets.map(ws=>{
    const cells:Imported['cells']=[];
    ws.eachRow((row,r)=>row.eachCell((cell,c)=>{
      if(r>100000||c>702||cells.length>=200000||(cell.isMerged&&cell.master.address!==cell.address))return;
      const v:any=cell.value,style:any={};
      let input=v===null?'':cell.formula?'='+cell.formula:v instanceof Date?v.toISOString().slice(0,10):typeof v==='object'?v.richText?v.richText.map((x:any)=>x.text).join(''):v.text??'':String(v);
      const f=cell.font??{};if(f.bold)style.bold=true;if(f.italic)style.italic=true;if(f.underline)style.underline=true;if(f.strike)style.strike=true;
      if(hex(f.color))style.color=hex(f.color);
      const fill:any=cell.fill;if(fill?.pattern==='solid'&&hex(fill.fgColor))style.bg=hex(fill.fgColor);
      const h=cell.alignment?.horizontal;if(h==='left'||h==='center'||h==='right')style.align=h;if(cell.alignment?.wrapText)style.wrap='wrap';
      const va:any=cell.alignment?.vertical;if(va==='top'||va==='middle'||va==='bottom')style.valign=va;
      if(f.size&&f.size!==11)style.size=Math.max(6,Math.min(96,Math.round(f.size)));
      if(f.name&&FONTS.includes(f.name))style.font=f.name;
      const b:any=cell.border;if(b){const on:any={};for(const[k,side]of[['t','top'],['r','right'],['b','bottom'],['l','left']])if(b[side]?.style)on[k]=true;if(Object.keys(on).length)style.border=on}
      const fmt=Object.entries(NUMFMT).find(([,x])=>x===cell.numFmt)?.[0];if(fmt)style.format=fmt;else if(typeof cell.numFmt==='string'&&isPattern(cell.numFmt))style.format=CUSTOM+cell.numFmt;else if(cell.numFmt?.includes('%'))style.format='percent';
      if(input!==''||Object.keys(style).length)cells.push({r:r-1,c:c-1,input:input.slice(0,5000),style});
    }));
    const merges=((ws.model as any).merges as string[]??[]).map(m=>{const[a,b]=m.split(':').map(x=>ws.getCell(x));return[+a.row-1,+a.col-1,+b.row-1,+b.col-1]});
    const layout:Layout={colW:{},rowH:{},hiddenR:[],hiddenC:[]},px=(n:number,lo:number,hi:number)=>Math.max(lo,Math.min(hi,Math.round(n)));
    for(let i=0;i<Math.min(ws.columnCount,702);i++){const col=ws.getColumn(i+1);if(col.width)layout.colW[i]=px(col.width*7,20,1000);if(col.hidden)layout.hiddenC.push(i)}
    // Only heights that differ from the sheet's default are kept, and both lists are capped, so a big file stays quick to open.
    const usual=ws.properties?.defaultRowHeight??15;let sized=0;
    ws.eachRow({includeEmpty:true},(row,n)=>{if(n>100000)return;if(row.height&&Math.abs(row.height-usual)>.5&&sized<2000){sized++;layout.rowH[n-1]=px(row.height/.75,16,600)}if(row.hidden&&layout.hiddenR.length<5000)layout.hiddenR.push(n-1)});
    const view:any=ws.views?.[0];if(view?.state==='frozen')layout.freeze=[px(view.ySplit??0,0,20),px(view.xSplit??0,0,10)];
    Object.assign(layout,readRules(ws));
    return{name:ws.name,cells,merges,layout};
  });
}
export const tableCell=(c:Cell,value:string,text:string)=>({input:c.input,value,text,style:c.style});
export type {Sheet};
