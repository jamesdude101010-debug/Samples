/** Whole-database backups as gzipped JSON, so no PostgreSQL command line tools are needed. */
import {gzipSync,gunzipSync} from 'node:zlib';
import {mkdirSync,readdirSync,statSync,writeFileSync,readFileSync,renameSync,unlinkSync} from 'node:fs';
import {join} from 'node:path';
import type {DB} from './app';
// Parents before children. Sign-in sessions and reset links are deliberately left out.
const TABLES=['users','folders','documents','document_members','sheets','filter_views','rows','columns','cells','operations','comments','notifications','versions','audit_logs'];
const NAME=/^tallygrid-[\w-]+\.json\.gz$/;
export async function createBackup(db:DB,dir:string,label='manual'){
  mkdirSync(dir,{recursive:true});
  const parts=await db.tx(async t=>{
    await t.query('SET TRANSACTION ISOLATION LEVEL REPEATABLE READ');
    const out:string[]=[];
    for(const n of TABLES)out.push(`"${n}":`+(await t.query(`SELECT coalesce(json_agg(x),'[]')::text AS j FROM "${n}" x`)).rows[0].j);
    // Settings an administrator chose. The restore epoch is deliberately not copied.
    out.push('"settings":'+JSON.stringify((await t.query('SELECT registration FROM server_state')).rows[0]??{}));
    return out;
  });
  const settings=parts.pop()!;
  const name=`tallygrid-${new Date().toISOString().replace(/[:.]/g,'-')}-${label}.json.gz`,tmp=join(dir,name+'.part');
  writeFileSync(tmp,gzipSync(`{"format":"tallygrid-backup","version":1,${settings},"tables":{${parts.join(',')}}}`),{mode:0o600});
  renameSync(tmp,join(dir,name));
  return name;
}
export const listBackups=(dir:string)=>{try{return readdirSync(dir).filter(n=>NAME.test(n)).map(name=>{const s=statSync(join(dir,name));return{name,size:s.size,created:s.mtime.toISOString()}}).sort((a,b)=>b.name.localeCompare(a.name))}catch{return[]}};
export const readBackup=(dir:string,name:string)=>{if(!NAME.test(name))throw new Error('Invalid backup name');return readFileSync(join(dir,name))};
/** Delete the oldest automatic backups beyond `keep`. Manual and pre-restore copies are never pruned. */
export function prune(dir:string,keep:number){for(const b of listBackups(dir).filter(b=>b.name.endsWith('-auto.json.gz')).slice(keep))unlinkSync(join(dir,b.name))}
export async function restoreBackup(db:DB,data:Buffer){
  const b=JSON.parse(gunzipSync(data).toString('utf8'));
  if(b?.format!=='tallygrid-backup'||b.version!==1||!Array.isArray(b.tables?.users))throw new Error('This is not a Tallygrid backup');
  // Checked before anything is removed.
  if(TABLES.some(n=>b.tables[n]!==undefined&&!Array.isArray(b.tables[n])))throw new Error('This backup is damaged');
  await db.tx(async t=>{
    await t.query(`TRUNCATE ${[...TABLES,'sessions','password_resets'].map(n=>`"${n}"`).join(',')} CASCADE`);
    for(const n of TABLES){
      const rows:any[]=b.tables[n]??[];if(!rows.length)continue;
      const known=(await t.query('SELECT column_name FROM information_schema.columns WHERE table_schema=current_schema() AND table_name=$1',[n])).rows.map(x=>x.column_name);
      // Only columns present in the backup, so later schema defaults still apply to older files.
      const cols=Object.keys(rows[0]).filter(c=>known.includes(c)).map(c=>`"${c}"`).join(',');
      // Replies reference their parent comment, so parents go first.
      if(n==='comments')rows.sort((x,y)=>Number(!!x.parent_id)-Number(!!y.parent_id));
      for(let i=0;i<rows.length;i+=5000)await t.query(`INSERT INTO "${n}"(${cols}) SELECT ${cols} FROM jsonb_populate_recordset(NULL::"${n}",$1::jsonb)`,[JSON.stringify(rows.slice(i,i+5000))]);
    }
    if(typeof b.settings?.registration==='boolean')await t.query('UPDATE server_state SET registration=$1',[b.settings.registration]);
    await t.query('UPDATE server_state SET epoch=gen_random_uuid()::text');
    await t.query("SELECT setval(pg_get_serial_sequence('audit_logs','id'),coalesce(max(id),0)+1,false) FROM audit_logs");
  });
}
