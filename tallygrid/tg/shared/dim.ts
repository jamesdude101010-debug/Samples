/** Pixel positions for rows or columns with a default size and sparse overrides (0 = hidden). */
export class Dim{
  private idx:number[];private cum:number[]=[0];
  constructor(public n:number,public def:number,private over=new Map<number,number>()){
    this.idx=[...over.keys()].filter(i=>i>=0&&i<n).sort((a,b)=>a-b);
    for(const i of this.idx)this.cum.push(this.cum[this.cum.length-1]+over.get(i)!-def);
  }
  /** Display slot of an index and the index shown in a slot; the same unless rows are reordered. */
  slot(i:number){return i}
  index(s:number){return s}
  size(i:number){return this.over.get(i)??this.def}
  /** Offset of the start of index i; pos(n) is the total length. */
  pos(i:number){let lo=0,hi=this.idx.length;while(lo<hi){const m=(lo+hi)>>1;if(this.idx[m]<i)lo=m+1;else hi=m}return i*this.def+this.cum[lo]}
  /** Index containing pixel px. */
  at(px:number){let lo=0,hi=this.n-1;while(lo<hi){const m=(lo+hi+1)>>1;if(this.pos(m)<=px)lo=m;else hi=m-1}return lo}
  /** Next visible index in a direction, or the current one at an edge. */
  step(i:number,d:number){let j=i+d;while(j>=0&&j<this.n&&this.size(j)===0)j+=d;return j<0||j>=this.n?i:j}
}

/** A dimension drawn in another order: order[slot] is the index shown there. Stored data is untouched. */
export class OrderDim extends Dim{
  private back:number[]=[];private base:Dim;
  constructor(n:number,def:number,private sizes:Map<number,number>,private order:number[]){
    super(n,def,sizes);
    for(let s=0;s<n;s++)this.back[order[s]??s]=s;
    this.base=new Dim(n,def,new Map([...sizes].map(([i,v])=>[this.back[i],v])));
  }
  slot(i:number){return i>=this.n?i:this.back[i]}
  index(s:number){return this.order[s]??s}
  pos(i:number){return this.base.pos(this.slot(i))}
  at(px:number){return this.index(this.base.at(px))}
  step(i:number,d:number){return this.index(this.base.step(this.slot(i),d))}
}
