/**
 * Back up or restore from the command line, for upgrades and for recovery when nobody can sign in.
 *   npx tsx scripts/db.ts backup
 *   npx tsx scripts/db.ts restore <file.json.gz> --replace-all-data
 * Restore replaces every account and spreadsheet, so it needs the flag, a stopped server and takes a safety copy first.
 */
import pg from 'pg';
import {existsSync,readFileSync} from 'node:fs';
import {join,resolve} from 'node:path';
import type {DB} from '../server/app';
import {createBackup,restoreBackup} from '../server/backup';

const from=process.cwd();
process.chdir(resolve(import.meta.dirname,'..'));
if(existsSync('.env'))process.loadEnvFile('.env');
const env=process.env,data=env.DATA_DIR??'data',dir=env.BACKUP_DIR??join(data,'backups');
const[command,file,flag]=process.argv.slice(2);
const stop=(message:string):never=>{console.error(message);process.exit(1)};
if(command!=='backup'&&command!=='restore')stop('Use: backup, or restore <file> --replace-all-data');
if(command==='restore'){
  if(!file||flag!=='--replace-all-data')stop('Restoring replaces ALL accounts and spreadsheets. Add --replace-all-data to confirm.');
  const pidFile=join(data,'server.pid');
  if(existsSync(pidFile)){
    let running=true;
    try{process.kill(Number(readFileSync(pidFile,'utf8')),0)}catch{running=false}
    if(running)stop('Tallygrid is running. Run stop.bat first. (If it is not, delete data\\server.pid.)');
  }
}
if(!env.DATABASE_URL)stop('DATABASE_URL is not set in .env');
const pool=new pg.Pool({connectionString:env.DATABASE_URL});
const db:DB={query:(s,p)=>pool.query(s,p as any[]),async tx(f){const c=await pool.connect();try{await c.query('BEGIN');const r=await f({query:(s,p)=>c.query(s,p as any[])});await c.query('COMMIT');return r}catch(e){await c.query('ROLLBACK');throw e}finally{c.release()}}};
try{
  if(command==='backup')console.log('Backup written:',join(dir,await createBackup(db,dir)));
  else{
    const source=readFileSync(resolve(from,file!));
    console.log('Safety copy of the current data:',join(dir,await createBackup(db,dir,'before-restore')));
    await restoreBackup(db,source);
    console.log('Restored. Everyone needs to sign in again. Start Tallygrid with start.bat.');
  }
}finally{await pool.end()}
