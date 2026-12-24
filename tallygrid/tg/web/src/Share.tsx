import {useEffect,useState} from 'react';
import {api} from './api';
export function Share({id,title,close,changed}:{id:string,title:string,close:()=>void,changed?:()=>void}){
  const[m,setM]=useState<any[]>([]),[err,setErr]=useState(''),[email,setEmail]=useState(''),[role,setRole]=useState('editor');
  const load=()=>api('/documents/'+id+'/members').then(x=>{setM(x);setErr('')}).catch(e=>setErr(e.message));
  useEffect(()=>{load()},[id]);
  const set=(email:string,role:string|null)=>api('/documents/'+id+'/members','PUT',{email,role}).then(load).then(()=>changed?.()).catch(e=>setErr(e.message));
  return <dialog open aria-label="Share"><h2>Share “{title}”</h2>
    {m.map(x=><p key={x.email}>{x.email}: {x.role} {x.role!=='owner'&&<><button onClick={()=>set(x.email,null)}>Remove</button> <button onClick={()=>{if(confirm('Make '+x.email+' the owner?'))api('/documents/'+id+'/owner','POST',{email:x.email}).then(()=>{changed?.();close()}).catch(e=>setErr(e.message))}}>Make owner</button></>}</p>)}
    <p><input type="email" aria-label="Email to share with" placeholder="Email" value={email} onChange={e=>setEmail(e.target.value)}/> <select aria-label="Role" value={role} onChange={e=>setRole(e.target.value)}><option>editor</option><option>commenter</option><option>viewer</option></select>{' '}
      <button className="primary" onClick={()=>set(email,role)}>Share</button> <button onClick={close}>Close</button></p><p role="alert">{err}</p></dialog>;
}
