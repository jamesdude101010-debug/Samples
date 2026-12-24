import {test,expect} from 'vitest';
import {spawn} from 'node:child_process';
import {mkdtempSync,readFileSync,writeFileSync,existsSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';

test('the supervisor restarts a crashed server and stops it cleanly',async()=>{
  const dir=mkdtempSync(join(tmpdir(),'tg-')),runs=join(dir,'runs'),entry=join(dir,'fake.mjs');
  // Crashes on its first run, stays up on its second.
  writeFileSync(entry,`import{appendFileSync,readFileSync}from'node:fs';appendFileSync(${JSON.stringify(runs)},process.pid+'\\n');
    if(readFileSync(${JSON.stringify(runs)},'utf8').trim().split('\\n').length<2)process.exit(1);setInterval(()=>{},1000);`);
  const sup=spawn(process.execPath,['scripts/supervise.mjs'],{env:{...process.env,DATA_DIR:dir,TALLYGRID_ENTRY:entry}});
  const pids=()=>existsSync(runs)?readFileSync(runs,'utf8').trim().split('\n').map(Number):[];
  await expect.poll(()=>pids().length,{timeout:10000}).toBe(2);
  const done=new Promise(ok=>sup.on('exit',ok));sup.kill('SIGTERM');await done;
  await expect.poll(()=>{try{process.kill(pids()[1],0);return'alive'}catch{return'gone'}}).toBe('gone');
  expect(readFileSync(join(dir,'server.log'),'utf8')).toContain('restarting');
},20000);
