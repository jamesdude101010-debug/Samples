import {useEffect,useState} from 'react';
import {api} from './api';
export type View={id:string,sheet:string,name:string,filter:any};
/** The signed-in person's own filter views; the open one is remembered in this browser. */
export function useViews(doc:string,sheet:string|undefined,fail:(m:string)=>void){
  const[views,setViews]=useState<View[]>([]),[open,setOpen]=useState<Record<string,string>>(()=>{try{return JSON.parse(localStorage.getItem('tg-view:'+doc)??'{}')}catch{return{}}}),base=`/documents/${doc}/filter-views`;
  // Fetched again on a sheet change so that views copied with a duplicated sheet appear.
  useEffect(()=>{api(base).then(setViews).catch(e=>fail(e.message))},[doc,sheet]);
  useEffect(()=>{try{localStorage.setItem('tg-view:'+doc,JSON.stringify(open))}catch{/* private window */}},[doc,open]);
  const mine=views.filter(v=>v.sheet===sheet),active=mine.find(v=>v.id===open[sheet??'']);
  const show=(id:string)=>setOpen(o=>({...o,[sheet!]:id}));
  return{mine,active,show,
    create:(name:string,filter:any)=>api(base,'POST',{sheet,name,filter}).then((v:View)=>{setViews(x=>[...x,v]);setOpen(o=>({...o,[v.sheet]:v.id}))}).catch(e=>fail(e.message)),
    update:(id:string,change:Partial<View>)=>{setViews(x=>x.map(v=>v.id===id?{...v,...change}:v));api(base+'/'+id,'PATCH',change).catch(e=>fail(e.message))},
    remove:(id:string)=>api(base+'/'+id,'DELETE').then(()=>setViews(x=>x.filter(v=>v.id!==id))).catch(e=>fail(e.message))};
}
