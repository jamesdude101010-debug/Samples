export const ROW_BLOCK=1000,ROW_LIMIT=500000;
/**
 * Rows a sheet shows: at least 1,000, anything added by hand, and enough whole blocks for the last used row.
 * Once rows have been deleted (`trimmed`), the count is exact, so deleted empty rows do not come back.
 */
export const capacity=(added:number|undefined,highest:number,total:number,trimmed?:boolean)=>
  Math.min(total,trimmed?Math.max(1,added??1,highest+1):Math.max(ROW_BLOCK,added??0,Math.ceil((highest+1)/ROW_BLOCK)*ROW_BLOCK));
