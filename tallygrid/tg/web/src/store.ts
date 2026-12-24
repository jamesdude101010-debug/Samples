/**
 * Cells of one sheet by stable id, with the facts the editor needs on every change kept up to date
 * incrementally, so that an edit does not cost a pass over every cell of a large sheet.
 */
import {mayspill} from '../../shared/formula';
import type {Cell} from './sync';
export type Entry=[number,number,Cell];
/** Cells that affect layout or evaluation even when off screen: array formulas, tall or wrapped text. */
export const isSpecial=(c:Cell)=>mayspill(c.input)||c.style.size>10||c.style.wrap==='wrap';
export class Store{
  cells=new Map<string,Entry>();
  /** Number of non-empty cells in each row and column id. */
  rows=new Map<number,number>();cols=new Map<number,number>();
  special=new Set<string>();
  set(r:number,c:number,v:Cell){
    const k=r+','+c,old=this.cells.get(k),had=!!old&&old[2].input!=='',has=v.input!=='';
    if(had!==has)for(const[map,id]of[[this.rows,r],[this.cols,c]]as const){const n=(map.get(id)??0)+(has?1:-1);if(n)map.set(id,n);else map.delete(id)}
    if(has||Object.keys(v.style).length)this.cells.set(k,[r,c,v]);else this.cells.delete(k);
    if(isSpecial(v))this.special.add(k);else this.special.delete(k);
  }
}
