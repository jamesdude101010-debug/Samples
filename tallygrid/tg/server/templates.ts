/** Starter spreadsheets. Each row is cells split by "|". The first row is the header. */
type T={name:string,checkbox?:number[],formats?:Record<number,'currency'|'date'|'percent'>,rows:string[]};
export const TEMPLATES:Record<string,T>={
  budget:{name:'Budget',formats:{1:'currency',2:'currency',3:'currency'},rows:['Category|Planned|Actual|Difference','Housing|||=B2-C2','Food|||=B3-C3','Transport|||=B4-C4','Savings|||=B5-C5','Total|=SUM(B2:B5)|=SUM(C2:C5)|=SUM(D2:D5)']},
  expenses:{name:'Monthly expense tracker',formats:{0:'date',3:'currency'},rows:['Date|Description|Category|Amount','|||','|||','|||','|||','||Total|=SUM(D2:D5)']},
  project:{name:'Project tracker',formats:{2:'date',3:'date',4:'percent'},rows:['Task|Owner|Start|Due|Progress|Status','Plan||||0|Not started','Build||||0|Not started','Review||||0|Not started']},
  tasks:{name:'Task list',checkbox:[1,0,3,0],formats:{2:'date'},rows:['Done|Task|Due','FALSE|First task|','FALSE||','FALSE||','Completed|=COUNTIF(A2:A4,TRUE)|']},
  invoice:{name:'Invoice',formats:{2:'currency',3:'currency'},rows:['Item|Quantity|Unit price|Amount','|1||=B2*C2','|1||=B3*C3','|1||=B4*C4','||Total|=SUM(D2:D4)']},
  inventory:{name:'Inventory',formats:{3:'currency',4:'currency'},rows:['Code|Item|In stock|Unit cost|Stock value','||0||=C2*D2','||0||=C3*D3','||0||=C4*D4','|Total|||=SUM(E2:E4)']},
  attendance:{name:'Attendance',rows:['Name|Mon|Tue|Wed|Thu|Fri|Days present','||||||=COUNTIF(B2:F2,"P")','||||||=COUNTIF(B3:F3,"P")','||||||=COUNTIF(B4:F4,"P")']},
  finance:{name:'Financial report',formats:{1:'currency',2:'currency',3:'currency'},rows:['Line|Q1|Q2|Total','Revenue|||=B2+C2','Costs|||=B3+C3','Profit|=B2-B3|=C2-C3|=D2-D3']},
};
export const templateCells=(t:T)=>t.rows.flatMap((row,r)=>row.split('|').flatMap((input,c)=>{
  const style=r===0?{bold:true,bg:'#e6f2f1'}:t.formats?.[c]?{format:t.formats[c]}:{};
  return input||Object.keys(style).length?[{r:String(r),c:String(c),input,style}]:[];
}));
