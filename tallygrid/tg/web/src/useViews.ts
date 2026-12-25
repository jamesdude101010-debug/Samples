import {useEffect,useState} from 'react';
import {api} from './api';
const read=(key:string):Record<string,string>|null=>{try{return JSON.parse(localStorage.getItem(key)??'null')}catch{return null}};
export type View={id:string,sheet:string,name:string,filter:any};
/** The signed-in person's own filter views; after a refresh the sheet shows normally and the last view is offered again. */
export function useViews(doc:string,sheet:string|undefined,fail:(m:string)=>void,user:string|undefined){
  const[views,setViews]=useState<View[]>([]),[open,setOpen]=useState<Record<string,string>>({}),[last,setLast]=useState<Record<string,string>>({}),base=`/documents/${doc}/filter-views`;
  // Fetched again on a sheet change so that views copied with a duplicated sheet appear.
  useEffect(()=>{api(base).then(setViews).catch(e=>fail(e.message))},[doc,sheet]);
  // Remembered per account, so people sharing a browser do not overwrite each other's last view.
  const key=user&&`tg-view:${user}:${doc}`;
  useEffect(()=>{if(key)setLast(read(key)??read('tg-view:'+doc)??{})},[key]);
  const remember=(on:string,id:string)=>setLast(o=>{const next={...o,[on]:id};try{if(key)localStorage.setItem(key,JSON.stringify(next))}catch{/* private window */}return next});
  const mine=views.filter(v=>v.sheet===sheet),active=mine.find(v=>v.id===open[sheet??'']);
  const show=(id:string)=>{setOpen(o=>({...o,[sheet!]:id}));remember(sheet!,id)};
  // Looked up among this person's own views, so another account on the same browser is never offered it.
  const resume=active?undefined:mine.find(v=>v.id===last[sheet??'']);
  return{mine,active,resume,show,dismiss:()=>remember(sheet!,''),
    create:(name:string,filter:any)=>api(base,'POST',{sheet,name,filter}).then((v:View)=>{setViews(x=>[...x,v]);setOpen(o=>({...o,[v.sheet]:v.id}));remember(v.sheet,v.id)}).catch(e=>fail(e.message)),
    update:(id:string,change:Partial<View>)=>{setViews(x=>x.map(v=>v.id===id?{...v,...change}:v));api(base+'/'+id,'PATCH',change).catch(e=>fail(e.message))},
    remove:(id:string)=>api(base+'/'+id,'DELETE').then(()=>setViews(x=>x.filter(v=>v.id!==id))).catch(e=>fail(e.message))};
}
