/** Shrinks a chosen picture so it is small enough to be stored inside the sheet. */
export async function smallImage(file:File,limit=200000){
  const bmp=await createImageBitmap(file);
  for(let side=1000;side>=200;side=Math.round(side*.75)){
    const k=Math.min(1,side/Math.max(bmp.width,bmp.height)),c=document.createElement('canvas');
    c.width=Math.max(1,Math.round(bmp.width*k));c.height=Math.max(1,Math.round(bmp.height*k));
    c.getContext('2d')!.drawImage(bmp,0,0,c.width,c.height);
    const src=c.toDataURL('image/webp',.85);
    if(src.length<=limit)return{src,width:c.width,height:c.height};
  }
  throw new Error('That picture is too detailed to add. Try a smaller one.');
}
