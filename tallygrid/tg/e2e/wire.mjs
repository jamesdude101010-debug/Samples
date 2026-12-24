// Bytes and time to receive a 500,000-cell snapshot. Run: node e2e/wire.mjs http://localhost:8000 postgres://user:pass@localhost/db
import WebSocket from 'ws';
import {execFileSync} from 'node:child_process';
const[URL_,DB]=process.argv.slice(2),H={origin:URL_,'content-type':'application/json'};
const reg=await fetch(URL_+'/api/register',{method:'POST',headers:H,body:JSON.stringify({email:`wire${Date.now()}@example.com`,password:'long-password-1',name:'wire'})});
const cookie=reg.headers.get('set-cookie').split(';')[0];
const{id}=await(await fetch(URL_+'/api/documents',{method:'POST',headers:{origin:URL_,cookie}})).json();
execFileSync('psql',[DB,'-qc',`INSERT INTO cells(sheet_id,row_id,col_id,input,style,revision,actor_id)
 SELECT s.id,r::text,c::text,(r+c)::text,'{}',0,NULL FROM sheets s,generate_series(0,99999) r,generate_series(0,4) c WHERE s.document_id='${id}'`]);
for(const compress of[false,true]){
  const t=Date.now(),ws=new WebSocket(`${URL_.replace('http','ws')}/api/documents/${id}/live`,{headers:{origin:URL_,cookie},perMessageDeflate:compress});
  await new Promise((ok,no)=>{ws.on('error',no);ws.on('message',m=>{if(JSON.parse(m).type==='snapshot'){
    console.log(`compression ${compress?'offered':'not offered'}: ${(ws._socket.bytesRead/1e6).toFixed(1)} MB on the wire, ${((Date.now()-t)/1000).toFixed(1)} s`);ws.close();ok()}})});
}
