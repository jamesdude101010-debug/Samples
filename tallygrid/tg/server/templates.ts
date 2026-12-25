/** Starter spreadsheets. Each row is cells split by "|". The first row is the header. */
type T={name:string,cellFormats?:Record<string,'percent'>,checkbox?:number[],formats?:Record<number,'currency'|'date'|'percent'>,rows:string[]};
export const TEMPLATES:Record<string,T>={
  budget:{name:'Budget',formats:{1:'currency',2:'currency',3:'currency',4:'percent'},rows:['Category|Planned|Actual|Difference|Used',...['Housing','Food','Transport','Utilities','Health','Education','Savings','Other'].map((x,i)=>{const r=i+2;return`${x}|||=B${r}-C${r}|=IF(B${r}>0,C${r}/B${r},"")`}),'Total|=SUM(B2:B9)|=SUM(C2:C9)|=SUM(D2:D9)|=IF(B10>0,C10/B10,"")']},
  expenses:{name:'Monthly expense tracker',formats:{0:'date',3:'currency'},rows:['Date|Description|Category|Amount',...Array(20).fill('|||'),'||Total|=SUM(D2:D21)','||Entries|=COUNT(D2:D21)','||Average|=IFERROR(AVERAGE(D2:D21),0)']},
  project:{name:'Project tracker',formats:{2:'date',3:'date',4:'percent'},rows:['Task|Owner|Start|Due|Progress|Status|Days',...['Plan','Design','Build','Review','Release'].map((x,i)=>{const r=i+2;return`${x}||||0|=IF(E${r}>=1,"Done",IF(E${r}>0,"In progress","Not started"))|=IF(COUNT(C${r}:D${r})=2,D${r}-C${r},"")`}),'Overall||||=AVERAGE(E2:E6)||']},
  tasks:{name:'Task list',checkbox:[1,0,10,0],formats:{2:'date'},rows:['Done|Task|Due','FALSE|First task|',...Array(9).fill('FALSE||'),'Completed|=COUNTIF(A2:A11,TRUE)|','Remaining|=COUNTIF(A2:A11,FALSE)|']},
  invoice:{name:'Invoice',cellFormats:{'12,1':'percent'},formats:{2:'currency',3:'currency'},rows:['Item|Quantity|Unit price|Amount',...Array.from({length:10},(_,i)=>`|||=IF(B${i+2}="","",B${i+2}*C${i+2})`),'||Subtotal|=SUM(D2:D11)','Tax rate|0||=D12*B13','||Total|=D12+D13']},
  inventory:{name:'Inventory',formats:{3:'currency',4:'currency'},rows:['Code|Item|In stock|Unit cost|Stock value|Reorder at|Status',...Array.from({length:15},(_,i)=>{const r=i+2;return`||||=IF(C${r}="","",C${r}*D${r})||=IF(B${r}="","",IF(C${r}<=F${r},"Reorder","OK"))`}),'|Total|=SUM(C2:C16)||=SUM(E2:E16)||']},
  attendance:{name:'Attendance',rows:['Name|Mon|Tue|Wed|Thu|Fri|Days present',...Array.from({length:15},(_,i)=>`||||||=IF(A${i+2}="","",COUNTIF(B${i+2}:F${i+2},"P"))`)]},
  finance:{name:'Financial report',formats:{1:'currency',2:'currency',3:'currency',4:'currency',5:'currency'},rows:['Line|Q1|Q2|Q3|Q4|Total',...['Sales','Other income'].map((x,i)=>`${x}|||||=SUM(B${i+2}:E${i+2})`),'Revenue|=B2+B3|=C2+C3|=D2+D3|=E2+E3|=F2+F3',...['Salaries','Rent','Other costs'].map((x,i)=>`${x}|||||=SUM(B${i+5}:E${i+5})`),'Costs|=SUM(B5:B7)|=SUM(C5:C7)|=SUM(D5:D7)|=SUM(E5:E7)|=SUM(F5:F7)','Profit|=B4-B8|=C4-C8|=D4-D8|=E4-E8|=F4-F8']},
};
export const templateCells=(t:T)=>t.rows.flatMap((row,r)=>row.split('|').flatMap((input,c)=>{
  const style=r===0?{bold:true,bg:'#e6f2f1'}:t.cellFormats?.[r+','+c]?{format:t.cellFormats[r+','+c]}:t.formats?.[c]?{format:t.formats[c]}:{};
  return input||Object.keys(style).length?[{r:String(r),c:String(c),input,style}]:[];
}));
