/** Administration API. Every route requires an account with the admin role. */
import type {FastifyInstance,FastifyRequest} from 'fastify';
import {randomUUID,randomBytes,createHash} from 'node:crypto';
import {hash} from '@node-rs/argon2';
import {z} from 'zod';
import type {DB} from './app';
import {lanAddresses} from './net';
import {createBackup,listBackups,readBackup,restoreBackup} from './backup';

export async function ensureAdmin(db:DB,email:string,password:string){
  email=email.toLowerCase();
  const u=(await db.query('SELECT id FROM users WHERE email=$1',[email])).rows[0];
  if(u){await db.query("UPDATE users SET role='admin',disabled=false WHERE id=$1",[u.id]);return'promoted'}
  if(password.length<10)throw new Error('ADMIN_PASSWORD must be at least 10 characters');
  await db.query("INSERT INTO users(id,email,password_hash,display_name,role) VALUES($1,$2,$3,'Administrator','admin')",[randomUUID(),email,await hash(password)]);
  return'created';
}
export type Live={list:()=>{userId:string,name?:string,documentId:string}[],drop:(userId:string)=>void,pause:()=>Promise<()=>void>};
export function adminRoutes(app:FastifyInstance,db:DB,user:(q:FastifyRequest)=>Promise<any>,live:Live,backupDir:string){
  const admin=async(q:FastifyRequest)=>{const u=await user(q);if(u.role!=='admin')throw Object.assign(new Error('Administrators only'),{statusCode:403});return u};
  const log=(actor:string,action:string,target:string|null=null,detail:object={})=>db.query('INSERT INTO audit_logs(actor_id,action,target,detail) VALUES($1,$2,$3,$4)',[actor,action,target,JSON.stringify(detail)]);
  const id=(q:FastifyRequest)=>z.string().uuid().parse((q.params as any).id);
  app.put('/api/admin/registration',async q=>{
    const u=await admin(q),{open}=z.object({open:z.boolean()}).parse(q.body);
    await db.query('UPDATE server_state SET registration=$1',[open]);await log(u.id,'registration.set',null,{open});return{open};
  });
  app.get('/api/admin/overview',async q=>{
    await admin(q);
    const n=async(sql:string)=>Number((await db.query(sql)).rows[0].n);
    const titles=new Map((await db.query('SELECT id,title FROM documents')).rows.map(d=>[d.id,d.title]));
    return{registration:(await db.query('SELECT registration FROM server_state')).rows[0].registration,addresses:lanAddresses(),port:q.socket.localPort,uptime:Math.round(process.uptime()),
      users:await n('SELECT count(*) AS n FROM users'),documents:await n('SELECT count(*) AS n FROM documents'),sessions:await n('SELECT count(*) AS n FROM sessions WHERE expires_at>now()'),
      connected:live.list().map(c=>({name:c.name,document:titles.get(c.documentId)}))};
  });
  app.get('/api/admin/users',async q=>{await admin(q);return(await db.query('SELECT u.id,u.email,u.display_name,u.role,u.disabled,u.created_at,(SELECT count(*)::int FROM sessions s WHERE s.user_id=u.id AND s.expires_at>now()) AS sessions FROM users u ORDER BY u.email')).rows});
  app.patch('/api/admin/users/:id',async q=>{
    const u=await admin(q),target=id(q),b=z.object({disabled:z.boolean().optional(),role:z.enum(['user','admin']).optional()}).parse(q.body);
    if(target===u.id)throw Object.assign(new Error('You cannot disable or demote yourself'),{statusCode:400});
    if(b.role)await db.query('UPDATE users SET role=$2 WHERE id=$1',[target,b.role]);
    if(b.disabled!==undefined){await db.query('UPDATE users SET disabled=$2 WHERE id=$1',[target,b.disabled]);if(b.disabled){await db.query('DELETE FROM sessions WHERE user_id=$1',[target]);live.drop(target)}}
    await log(u.id,'user.update',target,b);return{};
  });
  app.delete('/api/admin/users/:id/sessions',async q=>{const u=await admin(q),target=id(q);await db.query('DELETE FROM sessions WHERE user_id=$1',[target]);live.drop(target);await log(u.id,'user.signout',target);return{}});
  // There is no mail server on a LAN, so the administrator hands the link to the person.
  // The administrator never learns a password: the new person sets it through a one-hour link.
  app.post('/api/admin/users',async q=>{
    const u=await admin(q),b=z.object({email:z.string().trim().toLowerCase().email().max(200),name:z.string().trim().min(1).max(80)}).parse(q.body);
    const target=randomUUID(),t=randomBytes(32).toString('base64url');
    const made=await db.query('INSERT INTO users(id,email,password_hash,display_name) VALUES($1,$2,$3,$4) ON CONFLICT(email) DO NOTHING RETURNING id',[target,b.email,await hash(randomBytes(32).toString('base64url')),b.name]);
    if(!made.rows[0])throw Object.assign(new Error('Email already registered'),{statusCode:409});
    await db.query("INSERT INTO password_resets VALUES($1,$2,now()+interval '1 hour')",[createHash('sha256').update(t).digest('hex'),target]);
    await log(u.id,'user.create',target);return{path:'/#reset='+t};
  });
  app.post('/api/admin/users/:id/reset-link',async q=>{
    const u=await admin(q),target=id(q),t=randomBytes(32).toString('base64url');
    await db.query("INSERT INTO password_resets VALUES($1,$2,now()+interval '1 hour')",[createHash('sha256').update(t).digest('hex'),target]);
    await log(u.id,'user.reset-link',target);return{path:'/#reset='+t};
  });
  app.get('/api/admin/sessions',async q=>{await admin(q);return(await db.query('SELECT s.token_hash AS id,u.email,s.ip,s.created_at,s.last_seen FROM sessions s JOIN users u ON u.id=s.user_id WHERE s.expires_at>now() ORDER BY s.last_seen DESC LIMIT 500')).rows});
  app.delete('/api/admin/sessions/:id',async q=>{
    const u=await admin(q),x=(await db.query('DELETE FROM sessions WHERE token_hash=$1 RETURNING user_id',[z.string().max(64).parse((q.params as any).id)])).rows[0];
    // Open sockets re-check their session, so dropping them makes the revocation immediate.
    if(x){live.drop(x.user_id);await log(u.id,'session.revoke',x.user_id)}return{};
  });
  app.get('/api/admin/audit',async q=>{await admin(q);return(await db.query('SELECT a.id,a.action,a.detail,a.created_at,u.email AS actor,a.target FROM audit_logs a LEFT JOIN users u ON u.id=a.actor_id ORDER BY a.id DESC LIMIT 500')).rows});
  app.get('/api/admin/backups',async q=>{await admin(q);return listBackups(backupDir)});
  app.post('/api/admin/backups',async q=>{const u=await admin(q),name=await createBackup(db,backupDir);await log(u.id,'backup.create',null,{name});return{name}});
  app.get('/api/admin/backups/:name',async(q,r)=>{
    const u=await admin(q),name=(q.params as any).name,data=readBackup(backupDir,name);await log(u.id,'backup.download',null,{name});
    return r.header('content-type','application/gzip').header('content-disposition',`attachment; filename="${name}"`).send(data);
  });
  app.post('/api/admin/restore',async q=>{
    const u=await admin(q),{name,confirm}=z.object({name:z.string(),confirm:z.literal('RESTORE')}).parse(q.body);void confirm;
    const data=readBackup(backupDir,name);
    const resume=await live.pause();
    try{
      const safety=await createBackup(db,backupDir,'before-restore');
      await restoreBackup(db,data);
      await log(u.id,'backup.restore',null,{name,safety}).catch(()=>{});
      return{safety};
    }finally{resume()}
  });
}
