/** Row/column order as runs of stable numeric IDs, so inserting never renumbers cells. */
export type Axis={runs:[number,number][],next:number};
export const size=(a:Axis)=>a.runs.reduce((n,r)=>n+r[1],0);
export function idAt(a:Axis,i:number){for(const[s,n]of a.runs){if(i<n)return s+i;i-=n}return -1}
export function indexOf(a:Axis,id:number){let at=0;for(const[s,n]of a.runs){if(id>=s&&id<s+n)return at+id-s;at+=n}return -1}
function split(a:Axis,i:number){let k=0;for(;k<a.runs.length;k++){const[s,n]=a.runs[k];if(i===0)return k;if(i<n){a.runs.splice(k,1,[s,i],[s+i,n-i]);return k+1}i-=n}return k}
export function insert(a:Axis,i:number,n:number){a.runs.splice(split(a,i),0,[a.next,n]);a.next+=n}
export function remove(a:Axis,i:number){const k=split(a,i),[s,n]=a.runs[k];if(n===1)a.runs.splice(k,1);else a.runs[k]=[s+1,n-1]}
/** Move `len` entries starting at index `at` so that the first of them ends up at index `to`. IDs are kept. */
export function move(a:Axis,at:number,len:number,to:number){const k=split(a,at),end=split(a,at+len),moved=a.runs.splice(k,end-k);a.runs.splice(split(a,to),0,...moved)}
