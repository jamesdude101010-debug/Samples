import {TEMPLATES} from '../../server/templates';
import {createRoot} from 'react-dom/client';
import {useEffect,useState,FormEvent} from 'react';
import {Star,Trash2,Pencil,RotateCcw,Bell} from 'lucide-react';
import '@fontsource/ibm-plex-sans/400.css';
import '@fontsource/ibm-plex-sans/600.css';
import '@fontsource/ibm-plex-sans/700.css';
import {Share} from './Share';
import {Admin} from './Admin';
import {api} from './api';
import './style.css';
import {Editor} from './Editor';
type Doc={folder_id?:string|null,id:string,title:string,owner:string,role:string,starred:boolean,trashed_at:string|null,updated_at:string};
function App(){
  const[me,setMe]=useState<any>(),[docs,setDocs]=useState<Doc[]>([]),[err,setErr]=useState(''),[view,setView]=useState('recent'),[find,setFind]=useState(''),[isNew,setNew]=useState(false),[folders,setFolders]=useState<{id:string,name:string}[]>([]),[sort,setSort]=useState('date'),[grid,setGrid]=useState(false),[sh,setSh]=useState<Doc|null>(null),[notes,setNotes]=useState<any[]>([]),[showNotes,setShow]=useState(false),[owner,setOwner]=useState(''),[canRegister,setCanRegister]=useState(false);
  useEffect(()=>{if(me===null)api('/registration').then(x=>setCanRegister(x.open)).catch(()=>{})},[me]);
  const reset=location.hash.startsWith('#reset=')?location.hash.slice(7):'';
  const load=async()=>{setMe(await api('/me'));setDocs(await api('/documents'));setFolders(await api('/folders'));setNotes(await api('/notifications'))};
  useEffect(()=>{load().catch(()=>setMe(null))},[]);
  const run=(p:Promise<unknown>)=>p.then(load).then(()=>setErr('')).catch(e=>setErr(e.message));
  if(me===undefined)return <main>Loading…</main>;
  if(reset)return <form onSubmit={e=>{e.preventDefault();api('/reset','POST',{token:reset,password:new FormData(e.currentTarget).get('p')}).then(()=>{location.href='/'}).catch(x=>setErr(x.message))}}>
    <h1>New password</h1><input name="p" type="password" aria-label="New password" minLength={10} required/><button className="primary">Save password</button><p role="alert">{err}</p></form>;
  if(!me)return <form onSubmit={(e:FormEvent<HTMLFormElement>)=>{e.preventDefault();run(api(isNew?'/register':'/login','POST',Object.fromEntries(new FormData(e.currentTarget))))}}>
    <h1>Tallygrid</h1>{isNew&&<input name="name" placeholder="Name" required/>}<input name="email" type="email" placeholder="Email" required/>
    <input name="password" type="password" placeholder="Password (10+ characters)" required/><button className="primary">{isNew?'Create account':'Sign in'}</button>
    {(canRegister||isNew)&&<button type="button" onClick={()=>setNew(!isNew)}>{isNew?'I have an account':'Create an account'}</button>}<button type="button" onClick={e=>{const v=new FormData(e.currentTarget.form!).get('email');api('/forgot','POST',{email:v}).then(()=>setErr('Ask your Tallygrid administrator for a password reset link.')).catch(x=>setErr(x.message))}}>Forgot password</button><p role="alert">{err}</p></form>;
  const shown=docs.filter(d=>(!view.startsWith('folder:')||d.folder_id===view.slice(7))&&(view==='trash'?d.trashed_at:!d.trashed_at)&&(view!=='owned'||d.role==='owner')&&(view!=='shared'||d.role!=='owner')&&(view!=='starred'||d.starred)&&(!owner||d.owner===owner)&&d.title.toLowerCase().includes(find.toLowerCase()));
  if(sort==='name')shown.sort((a,b)=>a.title.localeCompare(b.title));
  const patch=(d:Doc,b:object)=>run(api('/documents/'+d.id,'PATCH',b));
  const age=(d:Doc)=>{const n=Math.round((new Date().setHours(0,0,0,0)-new Date(d.updated_at).setHours(0,0,0,0))/864e5);return n<=0?'Today':n===1?'Yesterday':n<8?'Previous 7 days':'Earlier'};
  const groups=sort==='name'?['All']:['Today','Yesterday','Previous 7 days','Earlier'];
  return <><div className="home"><aside><h1>Tallygrid</h1><button className="primary" onClick={()=>run(api('/documents','POST'))}>New spreadsheet</button>
    <select aria-label="Start from a template" value="" onChange={e=>run(api('/documents','POST',{template:e.target.value}))}><option value="" disabled>From a template…</option>{Object.entries(TEMPLATES).map(([k,t])=><option key={k} value={k}>{t.name}</option>)}</select>
      <button className="bell" aria-label="Notifications" aria-expanded={showNotes} onClick={()=>{setShow(!showNotes);if(notes.some(n=>!n.read))api('/notifications/read','POST',{}).catch(()=>{})}}><Bell size={16}/> Notifications{notes.some(n=>!n.read)&&<b>{notes.filter(n=>!n.read).length}</b>}</button>
      <nav aria-label="Show">{[['recent','All'],['owned','Owned by me'],['shared','Shared with me'],['starred','Starred'],['trash','Trash']].map(([k,l])=><button key={k} aria-current={view===k} onClick={()=>setView(k)}>{l}</button>)}</nav>
      <nav aria-label="Folders">{folders.map(f=><button key={f.id} aria-current={view==='folder:'+f.id} onClick={()=>setView('folder:'+f.id)}>{f.name}</button>)}
        <button onClick={()=>{const n=prompt('Folder name');if(n)run(api('/folders','POST',{name:n}))}}>New folder</button>
        {folders.filter(f=>view==='folder:'+f.id).map(f=><p key={f.id}><button onClick={()=>{const n=prompt('Folder name',f.name);if(n)run(api('/folders/'+f.id,'PATCH',{name:n}))}}>Rename folder</button>
          <button onClick={()=>{if(confirm(`Delete the folder “${f.name}”? Its spreadsheets are kept under All.`)){setView('recent');run(api('/folders/'+f.id,'DELETE'))}}}>Delete folder</button></p>)}</nav>
      <footer>{me.role==='admin'&&<button onClick={()=>{location.hash='admin'}}>Administration</button>}<button onClick={()=>{const n=prompt('Display name',me.display_name);if(n)run(api('/me','PATCH',{name:n}))}}>{me.display_name}</button>
        <button onClick={()=>api('/logout','POST').then(()=>setMe(null))}>Sign out</button>
        <button onClick={()=>{const p=prompt('This deletes your account and every spreadsheet you own. Enter your password to confirm.');if(p)api('/me','DELETE',{password:p}).then(()=>setMe(null)).catch(e=>setErr(e.message))}}>Delete account</button></footer></aside>
    <main><div className="find"><input placeholder="Search spreadsheets" value={find} onChange={e=>setFind(e.target.value)}/>
      <select aria-label="Sort" value={sort} onChange={e=>setSort(e.target.value)}><option value="date">Last modified</option><option value="name">Name</option></select>
      <select aria-label="Owner filter" value={owner} onChange={e=>setOwner(e.target.value)}><option value="">Owned by anyone</option>{[...new Set(docs.map(d=>d.owner))].map(o=><option key={o}>{o}</option>)}</select>
      <button aria-pressed={grid} onClick={()=>setGrid(!grid)}>{grid?'List view':'Grid view'}</button></div>
    {showNotes&&<section aria-label="Notification list"><h2>Notifications</h2>{notes.length?<ul>{notes.map(n=><li key={n.id}><span><a href={'#doc='+n.document_id}>{n.title}</a> · {n.text}</span><time>{new Date(n.created_at).toLocaleString()}</time></li>)}</ul>:<p>No notifications.</p>}</section>}
    <p role="alert">{err}</p>{!shown.length&&<p>No spreadsheets here.</p>}
    {groups.map(g=>{const list=shown.filter(d=>g==='All'||age(d)===g);return list.length>0&&<section key={g}><h2>{g}</h2><ul className={grid?'grid':''}>{list.map(d=><li key={d.id}><span>{d.trashed_at?d.title:<a href={'#doc='+d.id}>{d.title}</a>}</span><small>{d.role==='owner'?'me':d.owner}</small><time>{new Date(d.updated_at).toLocaleDateString()}</time>
      <button aria-label="Star" onClick={()=>patch(d,{starred:!d.starred})}><Star size={16} fill={d.starred?'#5B2A86':'none'}/></button>
      {['owner','editor'].includes(d.role)&&<button aria-label="Rename" onClick={()=>{const t=prompt('New name',d.title);if(t)patch(d,{title:t})}}><Pencil size={16}/></button>}
      {!d.trashed_at&&folders.length>0&&<select aria-label={'Folder for '+d.title} value={d.folder_id??''} onChange={e=>run(api('/documents/'+d.id+'/folder','PUT',{folder:e.target.value||null}))}><option value="">No folder</option>{folders.map(f=><option key={f.id} value={f.id}>{f.name}</option>)}</select>}
      {d.role==='owner'&&!d.trashed_at&&<button onClick={()=>setSh(d)}>Share</button>}
      {d.role==='owner'&&d.trashed_at&&<button onClick={()=>{if(confirm('Delete forever?'))run(api('/documents/'+d.id,'DELETE'))}}>Delete forever</button>}
      {d.role==='owner'&&<button aria-label={d.trashed_at?'Restore':'Move to trash'} onClick={()=>patch(d,{trashed:!d.trashed_at})}>{d.trashed_at?<RotateCcw size={16}/>:<Trash2 size={16}/>}</button>}</li>)}</ul></section>})}</main></div>
    {sh&&<Share id={sh.id} title={sh.title} close={()=>setSh(null)} changed={()=>run(Promise.resolve())}/>}
    </>;
}
function Root(){
  const[hash,setHash]=useState(location.hash);
  useEffect(()=>{const f=()=>setHash(location.hash);addEventListener('hashchange',f);return()=>removeEventListener('hashchange',f)},[]);
  return hash==='#admin'?<Admin/>:hash.startsWith('#doc=')?<Editor key={hash} id={hash.slice(5)}/>:<App/>;
}
createRoot(document.getElementById('root')!).render(<Root/>);
