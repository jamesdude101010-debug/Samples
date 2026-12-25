import type {Ctx} from './ctx';
import type {Range} from '../../shared/meta';
export type ChartSpec={id:string,type:'column'|'stacked'|'bar'|'line'|'area'|'pie'|'donut',range:Range,title:string,xTitle?:string,yTitle?:string,x:number,y:number,w:number,h:number,legend:boolean};
const COLORS=['#5B2A86','#0F7C78','#B4540A','#2F6FB0','#8A8F2C','#A8326B'];
export function chartData(ctx:Ctx,range:Range){
  const x=ctx.fromIds(range);if(!x)return null;
  const[r1,c1]=x,r2=Math.min(x[2],r1+500),c2=Math.min(x[3],c1+12);
  const isNum=(r:number,c:number)=>typeof ctx.value(r,c)==='number';
  const header=r2>r1&&Array.from({length:c2-c1+1},(_,i)=>c1+i).some(c=>ctx.text(r1,c)!==''&&!isNum(r1,c));
  const first=r1+(header?1:0);
  const labelled=c2>c1&&Array.from({length:r2-first+1},(_,i)=>first+i).some(r=>ctx.text(r,c1)!==''&&!isNum(r,c1));
  const cats:string[]=[],series:{name:string,data:number[]}[]=[];
  for(let c=c1+(labelled?1:0);c<=c2;c++)series.push({name:header?ctx.text(r1,c):'Series '+(series.length+1),data:[]});
  for(let r=first;r<=r2;r++){cats.push(labelled?ctx.text(r,c1):String(r+1));series.forEach((s,i)=>{const v=ctx.value(r,c1+(labelled?1:0)+i);s.data.push(typeof v==='number'?v:0)})}
  return{cats,series};
}
export function ChartView({spec,data}:{spec:ChartSpec,data:ReturnType<typeof chartData>}){
  const W=spec.w,H=spec.h-28;
  if(!data||!data.series.length||!data.cats.length)return <><h4>{spec.title}</h4><p>No data in the selected range.</p></>;
  const{cats,series}=data,round=spec.type==='pie'||spec.type==='donut';
  // A stacked column is as tall as the sum of its parts, positive and negative kept apart.
  const all=spec.type==='stacked'?cats.flatMap((_,i)=>[series.reduce((a,s)=>a+Math.max(0,s.data[i]),0),series.reduce((a,s)=>a+Math.min(0,s.data[i]),0)]):series.flatMap(s=>s.data),max=Math.max(0,...all),min=Math.min(0,...all),span=max-min||1;
  const axes=!round,L=44+(axes&&spec.yTitle?14:0),B=(spec.legend?40:22)+(axes&&spec.xTitle?14:0),pw=W-L-10,ph=H-B-8,n=cats.length;
  const y=(v:number)=>8+ph-(v-min)/span*ph,fmt=(v:number)=>Intl.NumberFormat('en',{notation:'compact'}).format(v);
  let body;
  if(round){
    const vals=series[0].data.map(v=>Math.max(0,v)),total=vals.reduce((a,b)=>a+b,0)||1,cx=W/2,cy=H/2,R=Math.min(W,H)/2-14;let a=-Math.PI/2;
    body=<>{vals.map((v,i)=>{const b=a+v/total*Math.PI*2,big=b-a>Math.PI?1:0,full=v===total;
      const path=`M${cx},${cy} L${cx+R*Math.cos(a)},${cy+R*Math.sin(a)} A${R},${R} 0 ${big} 1 ${cx+R*Math.cos(b)},${cy+R*Math.sin(b)}Z`;a=b;
      return full?<circle key={i} cx={cx} cy={cy} r={R} fill={COLORS[i%6]}/>:<path key={i} d={path} fill={COLORS[i%6]} stroke="#fff"><title>{cats[i]}: {v}</title></path>})}{spec.type==='donut'&&<circle cx={cx} cy={cy} r={R*.55} fill="#fff"/>}</>;
  }else if(spec.type==='bar'){
    const band=ph/n,x=(v:number)=>L+(v-min)/span*pw;
    body=<>{[0,.25,.5,.75,1].map(t=>{const v=min+span*t;return <g key={'t'+t}><line x1={x(v)} x2={x(v)} y1={8} y2={8+ph} stroke="#DDD9E3"/><text x={x(v)} y={8+ph+14} textAnchor="middle">{fmt(v)}</text></g>})}{cats.map((c,i)=><g key={i}><text x={L-4} y={8+band*i+band/2+4} textAnchor="end">{c.slice(0,7)}</text>{series.map((s,j)=><rect key={j} x={Math.min(x(0),x(s.data[i]))} y={8+band*i+2+j*(band-4)/series.length} width={Math.abs(x(s.data[i])-x(0))} height={Math.max(1,(band-4)/series.length)} fill={COLORS[j%6]}><title>{s.name}: {s.data[i]}</title></rect>)}</g>)}</>;
  }else{
    const band=pw/n;
    body=<>{[0,.25,.5,.75,1].map(t=>{const v=min+span*t;return <g key={t}><line x1={L} x2={W-10} y1={y(v)} y2={y(v)} stroke="#DDD9E3"/><text x={L-4} y={y(v)+4} textAnchor="end">{fmt(v)}</text></g>})}
      {cats.map((c,i)=>i%Math.ceil(n/Math.max(1,pw/56))===0&&<text key={i} x={L+band*(i+.5)} y={8+ph+14} textAnchor="middle">{c.slice(0,9)}</text>)}
      {spec.type==='stacked'?cats.map((_,i)=>{let up=0,under=0;return series.map((s,j)=>{const v=s.data[i],from=v<0?under:up,to=from+v;if(v<0)under=to;else up=to;
        return <rect key={j+':'+i} x={L+band*i+band*.1} y={Math.min(y(from),y(to))} width={Math.max(1,band*.8)} height={Math.abs(y(to)-y(from))} fill={COLORS[j%6]}><title>{s.name}: {v}</title></rect>})})
      :series.map((s,j)=>spec.type==='area'?<polygon key={j} fill={COLORS[j%6]} fillOpacity={.35} stroke={COLORS[j%6]} points={`${L+band*.5},${y(0)} ${s.data.map((v,i)=>`${L+band*(i+.5)},${y(v)}`).join(' ')} ${L+band*(n-.5)},${y(0)}`}/>
        :spec.type==='line'?<polyline key={j} fill="none" stroke={COLORS[j%6]} strokeWidth={2} points={s.data.map((v,i)=>`${L+band*(i+.5)},${y(v)}`).join(' ')}/>
        :s.data.map((v,i)=><rect key={j+':'+i} x={L+band*i+band*.1+j*band*.8/series.length} y={Math.min(y(v),y(0))} width={Math.max(1,band*.8/series.length)} height={Math.abs(y(v)-y(0))} fill={COLORS[j%6]}><title>{s.name}: {v}</title></rect>))}</>;
  }
  const keys=round?cats.slice(0,8):series.map(s=>s.name);
  return <><h4>{spec.title}</h4><svg width={W} height={H} role="img" aria-label={spec.title||'Chart'}>{body}
    {axes&&spec.xTitle&&<text x={L+pw/2} y={H-(spec.legend?24:6)} textAnchor="middle">{spec.xTitle}</text>}
    {axes&&spec.yTitle&&<text transform={`translate(11,${8+ph/2}) rotate(-90)`} textAnchor="middle">{spec.yTitle}</text>}
    {spec.legend&&keys.map((k,i)=><g key={i} transform={`translate(${L+i*Math.min(90,pw/keys.length)},${H-10})`}><rect width="9" height="9" y="-8" fill={COLORS[i%6]}/><text x="13">{k.slice(0,11)}</text></g>)}</svg></>;
}
