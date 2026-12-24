export const colName=(c:number):string=>(c>=26?colName(Math.floor(c/26)-1):'')+String.fromCharCode(65+c%26);
export const colIndex=(s:string)=>[...s.toUpperCase()].reduce((n,ch)=>n*26+ch.charCodeAt(0)-64,0)-1;
/** One end of a reference. r or c is null for whole-column (A:C) or whole-row (2:5) references. */
type P={r:number|null,c:number|null,ar:string,ac:string};
type Ref={sheet?:string,a:P,b?:P};
// Strings first so nothing inside quotes is ever rewritten.
const RE=/"(?:[^"]|"")*"|(?<![A-Za-z0-9_.$'])((?:'(?:[^']|'')+'|[A-Za-z_][A-Za-z0-9_.]*)!)?(?:(\$?)([A-Za-z]{1,2})(\$?)(\d+)(?::(\$?)([A-Za-z]{1,2})(\$?)(\d+))?|(\$?)([A-Za-z]{1,2}):(\$?)([A-Za-z]{1,2})|(\$?)(\d+):(\$?)(\d+))(?![A-Za-z0-9_(!])/g;
export const sheetName=(prefix:string)=>prefix.slice(0,-1).replace(/^'(.*)'$/,'$1').replace(/''/g,"'");
export const quoteSheet=(n:string)=>/^[A-Za-z_][A-Za-z0-9_]*$/.test(n)&&!/^[A-Za-z]{1,2}\d+$/.test(n)?n:`'${n.replace(/'/g,"''")}'`;
const show=(p:P)=>(p.r!==null&&p.r<0)||(p.c!==null&&p.c<0)?'#REF!':(p.c===null?'':p.ac+colName(p.c))+(p.r===null?'':p.ar+(p.r+1));
const join=(x:Ref)=>{const a=show(x.a),b=x.b?show(x.b):undefined;if(a==='#REF!'||b==='#REF!')return'#REF!';return(x.sheet??'')+a+(b===undefined?'':':'+b)};
function map(input:string,f:(x:Ref)=>string){
  if(!input.startsWith('='))return input;
  return input.replace(RE,(m,sheet,ac,c,ar,r,bc,c2,br,r2,cac,ca,cbc,cb,rar,ra,rbr,rb)=>{
    const P=(ac:string,c:number|null,ar:string,r:number|null):P=>({ac,c,ar,r});
    if(c!==undefined)return f({sheet,a:P(ac,colIndex(c),ar,+r-1),b:c2===undefined?undefined:P(bc,colIndex(c2),br,+r2-1)});
    if(ca!==undefined)return f({sheet,a:P(cac,colIndex(ca),'',null),b:P(cbc,colIndex(cb),'',null)});
    if(ra!==undefined)return f({sheet,a:P('',null,rar,+ra-1),b:P('',null,rbr,+rb-1)});
    return m;
  });
}
/** Run a structure change on a reference with its ends in order, then restore the direction it was written in (C3:C1). */
const ordered=(x:Ref,f:(x:Ref)=>string):string=>{
  if(!x.b)return f(x);
  const a={...x.a},b={...x.b},flipped:('r'|'c')[]=[];
  const swap=(p:P,q:P,d:'r'|'c')=>{const flag=d==='r'?'ar':'ac';[p[d],q[d]]=[q[d],p[d]];[p[flag],q[flag]]=[q[flag],p[flag]]};
  for(const d of['r','c']as const)if(a[d]!==null&&a[d]!>b[d]!){swap(a,b,d);flipped.push(d)}
  const out=f({...x,a,b});
  if(!flipped.length||out.includes('#REF!'))return out;
  return map('='+out,y=>{for(const d of flipped)swap(y.a,y.b!,d);return join(y)}).slice(1);
};
/** Paste and fill: move relative references by an offset. */
export const offset=(input:string,dr:number,dc:number)=>map(input,x=>{
  const o=(p:P):P=>({...p,r:p.r===null||p.ar?p.r:p.r+dr,c:p.c===null||p.ac?p.c:p.c+dc});
  return join({sheet:x.sheet,a:o(x.a),b:x.b&&o(x.b)});
});
export type Move={at:number,len:number,to:number};
export type Shift={dim:'r'|'c'}&({at:number,n:1|-1}|Move);
/** Where an index lands after a move. */
export const moved=(i:number,{at,len,to}:Move)=>{if(i>=at&&i<at+len)return to+i-at;const j=i<at?i:i-len;return j>=to?j+len:j};
/** A range keeps the entries it held. Reordering inside it leaves it alone; moving part of it out shrinks it. */
export const movedSpan=(s:number,e:number,m:Move):[number,number]=>{
  const{at,len,to}=m,end=at+len-1;
  if(at>=s&&end<=e&&to>=s&&to+len-1<=e)return[s,e];
  if(s>=at&&e<=end)return[moved(s,m),moved(e,m)];
  return[moved(s>=at&&s<=end?end+1:s,m),moved(e>=at&&e<=end?at-1:e,m)];
};
/** Structure change: keep references pointing at the same cells. `affects` says which sheet prefixes point at the changed sheet. */
export const shift=(input:string,h:Shift,affects:(sheet:string|undefined)=>boolean=s=>s===undefined)=>map(input,ref=>ordered(ref,x=>{
  const{a,b}=x,{dim}=h;
  if(!affects(x.sheet===undefined?undefined:sheetName(x.sheet)))return join(x);
  if(a[dim]===null)return join(x);
  const move=(p:P,v:number):P=>({...p,[dim]:v});
  if('len' in h){
    if(!b)return join({sheet:x.sheet,a:move(a,moved(a[dim]!,h))});
    const[s,e]=movedSpan(a[dim]!,b[dim]!,h);return join({sheet:x.sheet,a:move(a,s),b:move(b,e)});
  }
  const{at,n}=h;
  if(!b){const v=a[dim]!;return n<0&&v===at?'#REF!':join({sheet:x.sheet,a:move(a,v>=at?v+n:v)})}
  let s=a[dim]!,e=b[dim]!;
  if(n>0){if(s>=at)s++;if(e>=at)e++}else{if(s>at)s--;if(e>=at)e--;if(s>e)return'#REF!'}
  return join({sheet:x.sheet,a:move(a,s),b:move(b,e)});
}));
export const renameSheet=(input:string,from:string,to:string)=>map(input,x=>
  x.sheet!==undefined&&sheetName(x.sheet).toLowerCase()===from.toLowerCase()?join({...x,sheet:quoteSheet(to)+'!'}):join(x));

/** A block of cells inserted (sign 1) or removed (sign -1) at rows/cols r1..r2, c1..c2, pushing along `dim`. */
export type Block={dim:'r'|'c',r1:number,c1:number,r2:number,c2:number,sign:1|-1};
export const shiftCells=(input:string,k:Block,affects:(sheet:string|undefined)=>boolean)=>map(input,ref=>ordered(ref,x=>{
  const{a,b}=x,d=k.dim,o=d==='r'?'c':'r';
  if(!affects(x.sheet===undefined?undefined:sheetName(x.sheet)))return join(x);
  const[lo,hi,start,last]=d==='r'?[k.c1,k.c2,k.r1,k.r2]:[k.r1,k.r2,k.c1,k.c2],n=last-start+1,end=b??a;
  // Whole rows/columns, and ranges only partly inside the band, stay as they are.
  if(a[d]===null||a[o]===null||a[o]!<lo||end[o]!>hi)return join(x);
  const move=(p:P,v:number):P=>({...p,[d]:v});
  if(!b){const v=a[d]!;return v<start?join(x):k.sign<0&&v<start+n?'#REF!':join({sheet:x.sheet,a:move(a,v+k.sign*n)})}
  let s=a[d]!,e=b[d]!;
  if(k.sign>0){if(s>=start)s+=n;if(e>=start)e+=n}
  else{if(s>=start)s=Math.max(start,s-n);if(e>=start)e=e>=start+n?e-n:start-1;if(s>e)return'#REF!'}
  return join({sheet:x.sheet,a:move(a,s),b:move(b,e)});
}));

/** Re-point references that lie wholly inside a moved block (0-based r1,c1,r2,c2). */
export const moveBlock=(input:string,[r1,c1,r2,c2]:number[],dr:number,dc:number,affects:(sheet:string|undefined)=>boolean)=>map(input,x=>{
  const inside=(p:P)=>p.r!==null&&p.c!==null&&p.r>=r1&&p.r<=r2&&p.c>=c1&&p.c<=c2,to=(p:P)=>({...p,r:p.r!+dr,c:p.c!+dc});
  const hit=affects(x.sheet===undefined?undefined:sheetName(x.sheet))&&inside(x.a)&&(!x.b||inside(x.b));
  return join(hit?{...x,a:to(x.a),b:x.b&&to(x.b)}:x);
});
