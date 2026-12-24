import {useEffect,useState} from 'react';
import {api} from './api';
const when=(s:string)=>new Date(s).toLocaleString();
type Tab='overview'|'users'|'sessions'|'backups'|'audit';
export function Admin(){
  const[tab,setTab]=useState<Tab>('overview'),[data,setData]=useState<any>(null),[err,setErr]=useState(''),[msg,setMsg]=useState('');
  const load=()=>api('/admin/'+tab).then(d=>{setData({tab,d});setErr('')}).catch(e=>setErr(e.message));
  useEffect(()=>{setData(null);setMsg('');load();if(tab==='overview'){const t=setInterval(load,5000);return()=>clearInterval(t)}},[tab]);
  const act=(p:Promise<any>)=>p.then(load).catch(e=>setErr(e.message));
  const d=data?.tab===tab?data.d:null;
  return <div className="home admin"><header><a href="#">← Home</a><strong>Administration</strong></header>
    <main><nav>{(['overview','users','sessions','backups','audit'] as Tab[]).map(t=><button key={t} aria-current={tab===t} onClick={()=>setTab(t)}>{t[0].toUpperCase()+t.slice(1)}</button>)}</nav>
    <p role="alert">{err}</p><p role="status">{msg}</p>
    {d&&tab==='overview'&&<><h2>Server</h2><label><input type="checkbox" checked={d.registration} onChange={e=>act(api('/admin/registration','PUT',{open:e.target.checked}))}/> Allow anyone on the network to create an account</label><p>Others on the network open:</p><ul>{d.addresses.map((a:string)=><li key={a}><code>{location.protocol}//{a}:{d.port}</code></li>)}</ul>
      <p>Running for {Math.floor(d.uptime/3600)} h {Math.floor(d.uptime/60)%60} min · {d.users} users · {d.documents} spreadsheets · {d.sessions} signed-in sessions</p>
      <h2>Connected now ({d.connected.length})</h2><ul>{d.connected.map((c:any,i:number)=><li key={i}><span>{c.name}</span><span>{c.document}</span></li>)}</ul></>}
    {d&&tab==='users'&&<form onSubmit={e=>{e.preventDefault();const f=e.currentTarget,b=Object.fromEntries(new FormData(f));api('/admin/users','POST',b).then(x=>{f.reset();setMsg(`One-hour link for ${b.email} to set a password: ${location.origin}${x.path}`);load()}).catch(x=>setErr(x.message))}}>
      <input name="name" placeholder="Name" aria-label="New user name" required/><input name="email" type="email" placeholder="Email" aria-label="New user email" required/><button className="primary">Create user</button></form>}
    {d&&tab==='users'&&<table><thead><tr><th>Name</th><th>Email</th><th>Role</th><th>Sessions</th><th>Actions</th></tr></thead><tbody>{d.map((u:any)=><tr key={u.id}><td>{u.display_name}</td><td>{u.email}</td><td>{u.role}{u.disabled?' (disabled)':''}</td><td>{u.sessions}</td><td>
      <button onClick={()=>act(api('/admin/users/'+u.id,'PATCH',{disabled:!u.disabled}))}>{u.disabled?'Enable':'Disable'}</button>
      <button onClick={()=>act(api('/admin/users/'+u.id,'PATCH',{role:u.role==='admin'?'user':'admin'}))}>{u.role==='admin'?'Remove admin':'Make admin'}</button>
      <button onClick={()=>act(api('/admin/users/'+u.id+'/sessions','DELETE'))}>Sign out</button>
      <button onClick={()=>api('/admin/users/'+u.id+'/reset-link','POST',{}).then(x=>setMsg(`One-hour password reset link for ${u.email}: ${location.origin}${x.path}`)).catch(e=>setErr(e.message))}>Reset link</button></td></tr>)}</tbody></table>}
    {d&&tab==='sessions'&&<table><thead><tr><th>User</th><th>Address</th><th>Signed in</th><th>Last seen</th><th/></tr></thead><tbody>{d.map((s:any)=><tr key={s.id}><td>{s.email}</td><td>{s.ip}</td><td>{when(s.created_at)}</td><td>{when(s.last_seen)}</td><td><button onClick={()=>act(api('/admin/sessions/'+s.id,'DELETE'))}>End session</button></td></tr>)}</tbody></table>}
    {d&&tab==='backups'&&<><p>Backups hold every account and spreadsheet, including password hashes. Store downloads safely.</p><button className="primary" onClick={()=>act(api('/admin/backups','POST',{}).then(x=>setMsg('Created '+x.name)))}>Back up now</button>
      <table><thead><tr><th>File</th><th>Size</th><th>Created</th><th/></tr></thead><tbody>{d.map((b:any)=><tr key={b.name}><td>{b.name}</td><td>{Math.ceil(b.size/1024).toLocaleString()} KB</td><td>{when(b.created)}</td><td><a href={'/api/admin/backups/'+b.name} download>Download</a>{' '}
        <button onClick={()=>{if(prompt('Restoring replaces ALL current data with this backup and signs everyone out. Type RESTORE to continue.')==='RESTORE')api('/admin/restore','POST',{name:b.name,confirm:'RESTORE'}).then(()=>{alert('Restored. Sign in again.');location.hash='';location.reload()}).catch(e=>setErr(e.message))}}>Restore</button></td></tr>)}</tbody></table></>}
    {d&&tab==='audit'&&<table><thead><tr><th>When</th><th>Who</th><th>Action</th><th>Detail</th></tr></thead><tbody>{d.map((a:any)=><tr key={a.id}><td>{when(a.created_at)}</td><td>{a.actor??'—'}</td><td>{a.action}</td><td>{a.detail&&JSON.stringify(a.detail)}</td></tr>)}</tbody></table>}
    </main></div>;
}
