// Keeps the server running: restarts it after a crash, with a growing pause, and keeps one log.
// Usage: node scripts/supervise.mjs   (TALLYGRID_ENTRY and DATA_DIR can override the defaults)
import {spawn} from 'node:child_process';
import {appendFileSync,closeSync,existsSync,mkdirSync,openSync,renameSync,rmSync,statSync,writeFileSync} from 'node:fs';
import {join,resolve} from 'node:path';

process.chdir(resolve(import.meta.dirname,'..'));
if(existsSync('.env'))process.loadEnvFile('.env');
const data=process.env.DATA_DIR||'data',log=join(data,'server.log'),pidFile=join(data,'supervisor.pid');
const args=process.env.TALLYGRID_ENTRY?[process.env.TALLYGRID_ENTRY]:['--import','tsx','server/main.ts'];
mkdirSync(data,{recursive:true});writeFileSync(pidFile,String(process.pid));
const note=text=>appendFileSync(log,`${new Date().toISOString()} supervisor: ${text}\n`);

let child,timer,wait=1000,stopping=false;
function start(){
  if(existsSync(log)&&statSync(log).size>10e6)renameSync(log,log+'.1');
  const out=openSync(log,'a'),began=Date.now();
  // The child writes straight to the file, so it survives even if this process is ended.
  child=spawn(process.execPath,args,{stdio:['ignore',out,out],windowsHide:true});
  closeSync(out);
  child.on('exit',(code,signal)=>{
    if(stopping)return;
    if(Date.now()-began>60000)wait=1000;
    note(`server ended (${signal??'code '+code}); restarting in ${wait/1000} s`);
    timer=setTimeout(start,wait);wait=Math.min(wait*2,30000);
  });
}
for(const s of['SIGINT','SIGTERM'])process.on(s,()=>{
  stopping=true;clearTimeout(timer);rmSync(pidFile,{force:true});
  if(!child||child.exitCode!==null||child.signalCode!==null)process.exit(0);
  child.once('exit',()=>process.exit(0));child.kill(s);setTimeout(()=>process.exit(0),3000);
});
start();
