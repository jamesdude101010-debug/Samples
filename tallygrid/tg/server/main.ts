import pg from 'pg';
import {readFileSync,readdirSync,existsSync,mkdirSync,writeFileSync,rmSync} from 'node:fs';
import {join,resolve} from 'node:path';
import {build,DB} from './app';
import {ensureAdmin} from './admin';
import {createBackup,listBackups,prune} from './backup';
import {lanAddresses} from './net';

// Paths are relative to the project folder, whatever directory the server is started from.
process.chdir(resolve(import.meta.dirname,'..'));
if(existsSync('.env'))process.loadEnvFile('.env');
const env=process.env,port=Number(env.PORT??8000),host=env.HOST??'0.0.0.0',data=env.DATA_DIR??'data',backupDir=env.BACKUP_DIR??join(data,'backups');
if(!env.DATABASE_URL){console.error('DATABASE_URL is not set. Copy .env.example to .env and edit it.');process.exit(1)}
const pool=new pg.Pool({connectionString:env.DATABASE_URL});
// A database restart must not take the web server down with it.
pool.on('error',e=>console.error('Database connection lost:',e.message));
const db:DB={query:(s,p)=>pool.query(s,p as any[]),async tx(f){const c=await pool.connect();try{await c.query('BEGIN');const r=await f({query:(s,p)=>c.query(s,p as any[])});await c.query('COMMIT');return r}catch(e){await c.query('ROLLBACK');throw e}finally{c.release()}}};
await db.query('CREATE TABLE IF NOT EXISTS migrations(name text PRIMARY KEY)');
for(const f of readdirSync('migrations').sort())await db.tx(async t=>{
  if((await t.query('SELECT 1 FROM migrations WHERE name=$1',[f])).rows[0])return;
  for(const s of readFileSync('migrations/'+f,'utf8').split(';').filter(x=>x.trim()))await t.query(s);
  await t.query('INSERT INTO migrations VALUES($1)',[f]);
});
if(env.ADMIN_EMAIL)console.log('Administrator',env.ADMIN_EMAIL,await ensureAdmin(db,env.ADMIN_EMAIL,env.ADMIN_PASSWORD??''));

const https=env.TLS_CERT&&env.TLS_KEY?{cert:readFileSync(env.TLS_CERT),key:readFileSync(env.TLS_KEY)}:undefined;
const webDir=resolve('web/dist');
if(!existsSync(webDir))console.warn('web/dist is missing: run "npm run build:web" to serve the application.');
const scheme=https?'https':'http',urls=[...lanAddresses(),'localhost'].map(a=>`${scheme}://${a}:${port}`);
const app=await build(db,env.APP_ORIGIN||urls[0],undefined,{webDir:existsSync(webDir)?webDir:undefined,backupDir,https,allowedHosts:env.ALLOWED_HOSTS?.split(',').map(x=>x.trim()).filter(Boolean)});
await app.listen({port,host});
mkdirSync(data,{recursive:true});writeFileSync(join(data,'server.pid'),String(process.pid));
console.log('Tallygrid is running. Open one of:\n  '+urls.join('\n  '));

const every=Number(env.BACKUP_HOURS??24)*3600e3,keep=Number(env.BACKUP_KEEP??14);
const auto=async()=>{
  try{
    const last=listBackups(backupDir).find(b=>b.name.endsWith('-auto.json.gz'));
    if(!last||Date.now()-Date.parse(last.created)>=every){console.log('Backup written:',await createBackup(db,backupDir,'auto'));prune(backupDir,keep)}
  }catch(e){console.error('Automatic backup failed:',e)}
};
if(every>0){await auto();setInterval(auto,Math.min(every,3600e3)).unref()}
for(const s of ['SIGINT','SIGTERM'] as const)process.on(s,()=>{rmSync(join(data,'server.pid'),{force:true});
  // Edits are committed as they arrive, so there is nothing to flush; do not wait for open sockets.
  setTimeout(()=>process.exit(0),1500).unref();app.close().then(()=>pool.end()).finally(()=>process.exit(0))});
