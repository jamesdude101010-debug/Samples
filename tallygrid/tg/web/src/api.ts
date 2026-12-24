export async function api(url:string,method='GET',body?:object){
  const r=await fetch('/api'+url,{method,headers:body?{'content-type':'application/json'}:{},body:body&&JSON.stringify(body)});
  const j=await r.json();if(!r.ok)throw new Error(j.error);return j;
}
