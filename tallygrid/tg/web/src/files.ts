import {isPattern} from '../../shared/format';
import type {Sheet,Cell} from './sync';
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
export type Table={name:string,rows:{input:string,value:string,text:string,style:any}[][],merges:number[][],colW:(number|undefined)[]};
const argb=(c?:string)=>c?{argb:'FF'+c.slice(1).toUpperCase()}:undefined;
const hex=(c:any)=>typeof c?.argb==='string'?'#'+c.argb.slice(-6).toLowerCase():undefined;
const NUMFMT:Record<string,string>={number:'#,##0.00',percent:'0.00%',scientific:'0.00E+00',currency:'$#,##0.00',currencyRounded:'$#,##0',accounting:'$#,##0.00;($#,##0.00)',financial:'#,##0.00;(#,##0.00)',date:'yyyy-mm-dd',time:'hh:mm:ss',datetime:'yyyy-mm-dd hh:mm:ss',duration:'[h]:mm:ss',plain:'@'};
export async function toXlsx(tables:Table[]){
  const mod=await import('xlsx-js-style');const XLSX=(mod as any).default??mod;const book=XLSX.utils.book_new();
  for(const t of tables){
    const ws:any=XLSX.utils.aoa_to_sheet(t.rows.map(row=>row.map(x=>x.input===''?null:x.input)));
    ws['!cols']=t.colW.map(w=>({wch:(w??100)/7}));
    ws['!merges']=t.merges.map(([a,b,c,d])=>({s:{r:a,c:b},e:{r:c,c:d}}));
    t.rows.forEach((row,r)=>row.forEach((x,c)=>{
      if(x.input==='')return;
      const address=XLSX.utils.encode_cell({r,c});
      const s=x.style;
      ws[address]=x.input.startsWith('=')?{t:'n',f:x.input.slice(1),v:x.value!==''&&!Number.isNaN(Number(x.value))?Number(x.value):x.value}:{t:x.value!==''&&!Number.isNaN(Number(x.value))&&!/^0\d/.test(x.input)?'n':'s',v:x.value!==''&&!Number.isNaN(Number(x.value))&&!/^0\d/.test(x.input)?Number(x.value):x.input};
      ws[address].s={
        font:{bold:!!s.bold,italic:!!s.italic,underline:s.underline?{style:'single'}:undefined,strike:!!s.strike,color:s.color?{rgb:s.color.slice(1).toUpperCase().padStart(6,'0')}:undefined,sz:s.size,name:s.font},
        fill:s.bg?{patternType:'solid',fgColor:{rgb:s.bg.slice(1).toUpperCase().padStart(6,'0')}}:undefined,
        alignment:{horizontal:s.align,vertical:s.valign,wrapText:s.wrap==='wrap'},
        border:s.border?{top:s.border.t?{style:'thin',color:{rgb:'000000'}}:undefined,right:s.border.r?{style:'thin',color:{rgb:'000000'}}:undefined,bottom:s.border.b?{style:'thin',color:{rgb:'000000'}}:undefined,left:s.border.l?{style:'thin',color:{rgb:'000000'}}:undefined}:undefined,
        numFmt:s.format?.startsWith('custom:')?s.format.slice(7):s.format&&NUMFMT[s.format]?NUMFMT[s.format]:undefined
      };
    }));
    XLSX.utils.book_append_sheet(book,ws,t.name.replace(/[\\/?*[\]:]/g,'_').slice(0,31));
  }
  return XLSX.write(book,{bookType:'xlsx',type:'array',compression:true,cellStyles:true});
}
export type Imported={name:string,cells:{r:number,c:number,input:string,style?:any}[],merges:number[][]};
export async function fromXlsx(data:ArrayBuffer):Promise<Imported[]>{
  const mod=await import('xlsx-js-style');const XLSX=(mod as any).default??mod;const book=XLSX.read(data,{type:'array',cellDates:true,cellStyles:true});
  return book.SheetNames.map((name:string)=>{
    const ws:any=book.Sheets[name];
    if(!ws)return{name,cells:[],merges:[]};
    const cells:Imported['cells']=[];
    const range=ws['!ref']?XLSX.utils.decode_range(ws['!ref']):{s:{r:0,c:0},e:{r:-1,c:-1}};
    for(let r=range.s.r;r<=range.e.r;r++)for(let c=range.s.c;c<=range.e.c;c++){
      if(r>100000||c>702||cells.length>=200000)continue;
      const address=XLSX.utils.encode_cell({r,c}),v=ws[address];
      if(!v)continue;
      const style:any={},s=v.s??{};
      if(s.font?.bold)style.bold=true;if(s.font?.italic)style.italic=true;if(s.font?.underline)style.underline=true;if(s.font?.strike)style.strike=true;
      if(s.font?.color?.rgb)style.color='#'+String(s.font.color.rgb).slice(-6).toLowerCase();
      if(s.patternType==='solid'&&s.fgColor?.rgb)style.bg='#'+String(s.fgColor.rgb).slice(-6).toLowerCase();
      if(['left','center','right'].includes(s.alignment?.horizontal))style.align=s.alignment.horizontal;
      if(s.alignment?.wrapText)style.wrap='wrap';
      const fmt=Object.entries(NUMFMT).find(([,x])=>x===s.numFmt)?.[0];if(fmt)style.format=fmt;else if(typeof s.numFmt==='string'&&isPattern(s.numFmt))style.format='custom:'+s.numFmt;else if(s.numFmt?.includes('%'))style.format='percent';
      let input=v.f?'='+v.f:v.t==='d'&&v.v instanceof Date?v.v.toISOString().slice(0,10):typeof v.v==='object'?v.w??'':v.v===undefined?'':String(v.v);
      if(input!==''||Object.keys(style).length)cells.push({r,c,input:input.slice(0,5000),style});
    }
    const merges=(ws['!merges']??[]).map((m:any)=>[m.s.r,m.s.c,m.e.r,m.e.c]);
    return{name,cells,merges};
  });
}
export const tableCell=(c:Cell,value:string,text:string)=>({input:c.input,value,text,style:c.style});
export type {Sheet};
