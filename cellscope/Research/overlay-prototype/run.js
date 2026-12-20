const { chromium } = require('playwright');
const fs = require('fs');
const path = require('path');
const code = fs.readFileSync(process.argv[2], 'utf8');
(async () => {
  const b = await chromium.launch();
  const out = {};
  for (const scale of [1, 2]) {
    const p = await b.newPage({ viewport: { width: 1000, height: 420 }, deviceScaleFactor: scale });
    await p.goto('file://' + path.resolve('page.html'));
    await p.addScriptTag({ content: '(function(){' + code + '\nwindow.CS={buildMatcher_,findMatches,prefixPhrases_,sourceWords_};})();' });
    const res = await p.evaluate(async ({ scale }) => {
      const {buildMatcher_, findMatches, prefixPhrases_, sourceWords_} = window.CS;
      const settings = {caseInsensitive:true, wholeWord:true};
      const cv = document.getElementById('c'), ctx = cv.getContext('2d'), ov = document.getElementById('ov');
      const FONT = '13px Arial', LH = 16, PAD = 3;
      const cols = {D:{x:200,w:260}, E:{x:460,w:520}};
      ctx.font = FONT;
      const wcache = new Map();
      const wid = s => { let v = wcache.get(s); if (v===undefined){v=ctx.measureText(s).width;wcache.set(s,v);} return v; };
      const SPACE = () => wid(' ');
      // layout: greedy word wrap, returns lines [{y, words:[{s,e,x,w}]}]
      function layout(text, width) {
        const lines = []; let line = {words:[],x:0}; lines.push(line);
        const re = /\S+/g; let m; const sp = SPACE();
        while ((m = re.exec(text))) {
          const w = wid(m[0]);
          if (line.words.length && line.x + w > width - 2*PAD) { line = {words:[],x:0}; lines.push(line); }
          line.words.push({s:m.index,e:m.index+m[0].length,x:line.x,w});
          line.x += w + sp;
        }
        return lines;
      }
      function draw(text, col, y0) {
        const lines = layout(text, col.w); ctx.fillStyle='#000'; ctx.font=FONT; ctx.textBaseline='top';
        lines.forEach((l,i)=>l.words.forEach(w=>ctx.fillText(text.slice(w.s,w.e), col.x+PAD+w.x, y0+PAD+i*LH)));
        return lines;
      }
      // geometry for a match [a,b) inside layout: per-line rect
      function rects(lines, a, b, col, y0) {
        const r=[];
        lines.forEach((l,i)=>{
          let x0=null,x1=null;
          l.words.forEach(w=>{ if (w.e<=a||w.s>=b) return;
            const sa=Math.max(a,w.s), sb=Math.min(b,w.e);
            const xa = w.x + wid(text_(w.s,sa)), xb = w.x + wid(text_(w.s,sb));
            if (x0===null||xa<x0)x0=xa; if(x1===null||xb>x1)x1=xb; });
          if (x0!==null) r.push({x:col.x+PAD+x0,y:y0+PAD+i*LH,w:x1-x0,h:LH});
        }); return r;
      }
      let curText=''; const text_=(s,e)=>curText.slice(s,e);
      const words=['Walmart','Inc','announced','a','new','strategic','partnership','with','another','company','to','expand','retail','operations','across','markets','and','improve','supply','chain','efficiency','WMT','shares','rose','ticker:WMT'];
      let seed=1; const rnd=()=>(seed=(seed*1664525+1013904223)>>>0)/4294967296;
      function summary(n){const o=[];let len=0;while(len<n){const w=words[(rnd()*words.length)|0];o.push(w);len+=w.length+1;}return o.join(' ');}
      const rowData = (i,n)=>({B:'Walmart Inc.',C:'WMT',D:'Walmart '+summary(60),E:summary(n)});
      const frame = () => new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)));
      const pct=(a,p)=>a.slice().sort((x,y)=>x-y)[Math.floor(a.length*p)];
      const results={};
      async function bench(label, rows, summaryLen, reps){
        const T={match:[],geom:[],dom:[],frame:[],total:[],proc:[]};
        for(let k=0;k<reps;k++){
          const i=(rnd()*rows)|0; const d=rowData(i,summaryLen);
          ctx.clearRect(0,0,1000,420); ov.innerHTML='';
          const y0=20; const lD=(curText=d.D, draw(d.D,cols.D,y0)); const dText=d.D;
          const eText=d.E; const lE=(curText=eText, draw(eText,cols.E,y0));
          const t0=performance.now();
          // stage: matching (row words -> phrases -> regex)
          const comp=prefixPhrases_(sourceWords_(d.B),3), tick=prefixPhrases_(sourceWords_(d.C),1);
          const ms=[]; const tm=buildMatcher_(tick,settings), cm=buildMatcher_(comp,settings);
          if(tm)ms.push({re:tm,color:'#2563EB',priority:0}); if(cm)ms.push({re:cm,color:'#16803C',priority:1});
          const mD=findMatches(dText,ms), mE=findMatches(eText,ms);
          const t1=performance.now();
          // stage: geometry
          const boxes=[];
          curText=dText; const lD2=layout(dText,cols.D.w); mD.forEach(m=>rects(lD2,m.start,m.end,cols.D,y0).forEach(r=>boxes.push([r,m.color])));
          curText=eText; const lE2=layout(eText,cols.E.w); mE.forEach(m=>rects(lE2,m.start,m.end,cols.E,y0).forEach(r=>boxes.push([r,m.color])));
          const t2=performance.now();
          // stage: DOM
          const fr=document.createDocumentFragment();
          boxes.forEach(([r,c])=>{const e=document.createElement('div');e.className='hl';e.style.cssText=`left:${r.x-1}px;top:${r.y}px;width:${r.w+2}px;height:${r.h}px;background:${c}`;fr.appendChild(e);});
          ov.appendChild(fr);
          const t3=performance.now();
          await frame(); const t4=performance.now();
          T.match.push(t1-t0);T.geom.push(t2-t1);T.dom.push(t3-t2);T.frame.push(t4-t3);T.total.push(t4-t0);T.proc.push(t3-t0);
        }
        const s=a=>`${pct(a,.5).toFixed(2)} / ${pct(a,.95).toFixed(2)}`;
        results[label]={rows,summaryLen,reps,boxes:'n/a',match:s(T.match),geom:s(T.geom),dom:s(T.dom),frameWait:s(T.frame),proc_to_DOM:s(T.proc),total_to_frame:s(T.total)};
      }
      for (const [rows,len] of [[1000,300],[10000,300],[50000,300],[100000,300],[200000,300],[200000,2000],[200000,20000]])
        await bench(`${rows} rows, summary ${len} chars`, rows, len, 60);
      // visual: exact vs 3px off
      ctx.clearRect(0,0,1000,420);ov.innerHTML='';
      const demoTxt='Walmart Inc. announced a new strategic partnership with another company. Shares of WMT rose after Walmart reported results; ticker:WMT and (Walmart) and company=WMT appear too.';
      const ms2=[{re:buildMatcher_(prefixPhrases_(sourceWords_('Walmart Inc.'),3),settings),color:'#16803C',priority:1},{re:buildMatcher_(prefixPhrases_(sourceWords_('WMT'),1),settings),color:'#2563EB',priority:0}];
      function demo(off,y0){curText=demoTxt;const l=draw(demoTxt,cols.E,y0);findMatches(demoTxt,ms2).forEach(m=>rects(l,m.start,m.end,cols.E,y0).forEach(r=>{const e=document.createElement('div');e.className='hl';e.style.cssText=`left:${r.x-1+off}px;top:${r.y+off}px;width:${r.w+2}px;height:${r.h}px;background:${m.color}`;ov.appendChild(e);}));}
      demo(0,20); demo(3,120);
      ctx.fillStyle='#888';ctx.fillText('^ exact geometry (blend: lighten)   v same, overlay shifted 3px',cols.E.x,100);
      await frame();
      return results;
    }, { scale });
    out['dpr'+scale] = res;
    await p.screenshot({ path: `demo_dpr${scale}.png` });
    await p.close();
  }
  console.log(JSON.stringify(out, null, 1));
  await b.close();
})();
