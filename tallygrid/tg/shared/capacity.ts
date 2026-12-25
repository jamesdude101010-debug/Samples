export const ROW_BLOCK=1000,ROW_LIMIT=500000;
/** Rows a sheet shows: at least 1,000, anything added by hand, and enough whole blocks for the last used row. */
export const capacity=(added:number|undefined,highest:number,total:number)=>
  Math.min(total,Math.max(ROW_BLOCK,added??0,Math.ceil((highest+1)/ROW_BLOCK)*ROW_BLOCK));
