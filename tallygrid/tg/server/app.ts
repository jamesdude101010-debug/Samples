import {filterViewRoutes} from './views';
import {TEMPLATES,templateCells,templateRules} from './templates';
import {writeCells} from './ops';
import Fastify, {FastifyRequest} from 'fastify';
import cookie from '@fastify/cookie';
import rate from '@fastify/rate-limit';
import {hash,verify} from '@node-rs/argon2';
import {randomUUID,randomBytes,createHash} from 'node:crypto';
import {z,ZodError} from 'zod';
import websocket from '@fastify/websocket';
import {apply,Op,contents,saveVersion} from './ops';
import staticFiles from '@fastify/static';
import {okOrigin} from './net';
import {adminRoutes} from './admin';

export interface Q{query(sql:string,params?:unknown[]):Promise<{rows:any[]}>}
export interface DB extends Q{tx<T>(f:(q:Q)=>Promise<T>):Promise<T>}
const sha=(s:string)=>createHash('sha256').update(s).digest('hex');
class Fail extends Error{constructor(public statusCode:number,m:string){super(m)}}
const email=z.string().email().transform(s=>s.toLowerCase());
const uuid=z.string().uuid();

export type Options={webDir?:string,backupDir?:string,https?:{key:Buffer,cert:Buffer},allowedHosts?:string[]};
export async function build(db:DB,origin='http://localhost:5173',send=async(to:string,link:string)=>{console.log('DEV MAIL',to,link)},options:Options={}){
  const app=Fastify(options.https?{https:options.https} as object:{});
  const configured=origin.split(',').map(x=>x.trim()).filter(Boolean),link=configured[0]??'';
  const trusted=(q:FastifyRequest)=>okOrigin(q.headers.origin!,q.headers.host,configured,options.allowedHosts);
  let paused=false;
  await app.register(cookie);
  await app.register(websocket,{options:{maxPayload:4_000_000,
    // Large snapshots shrink many times over. Fast level and a size floor keep everyday edits uncompressed.
    perMessageDeflate:{threshold:64*1024,serverNoContextTakeover:true,clientNoContextTakeover:true,zlibDeflateOptions:{level:1}}}});
  await app.register(rate,{max:1200,timeWindow:'1 minute',allowList:q=>!q.url.startsWith('/api')});
  app.addHook('onSend',async(_q,r)=>{
    r.header('x-content-type-options','nosniff').header('x-frame-options','SAMEORIGIN').header('referrer-policy','same-origin');
    r.header('content-security-policy',"default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self' ws: wss:; object-src 'none'; base-uri 'none'; frame-ancestors 'self'");
  });
  app.setErrorHandler((e:any,_q,r)=>{
    const code=e instanceof ZodError?400:e.statusCode??500;
    if(code===500)console.error(e);
    r.code(code).send({error:code===500?'Server error':e instanceof ZodError?'Invalid input':e.message});
  });
  app.addHook('onRequest',async q=>{
    if(q.method!=='GET'&&q.headers.origin&&!trusted(q))throw new Fail(403,'Bad origin');
    if(paused&&q.method!=='GET'&&!q.url.startsWith('/api/admin/'))throw new Fail(503,'The server is restoring a backup. Try again in a moment.');
  });
  const user=async(q:FastifyRequest)=>{
    const t=q.cookies.sid;
    const u=t&&(await db.query('SELECT u.id,u.email,u.display_name,u.role,s.last_seen FROM sessions s JOIN users u ON u.id=s.user_id WHERE token_hash=$1 AND expires_at>now()',[sha(t)])).rows[0];
    if(!u)throw new Fail(401,'Sign in required');
    if(Date.now()-new Date(u.last_seen).getTime()>60000)await db.query('UPDATE sessions SET last_seen=now() WHERE token_hash=$1',[sha(t!)]);
    return u;
  };
  const start=async(r:any,id:string)=>{
    const t=randomBytes(32).toString('base64url');
    await db.query("INSERT INTO sessions(token_hash,user_id,expires_at,ip) VALUES($1,$2,now()+interval '7 days',$3)",[sha(t),id,r.request.ip]);
    r.setCookie('sid',t,{httpOnly:true,sameSite:'strict',secure:!!options.https,path:'/',maxAge:604800});
  };
  const strict={config:{rateLimit:{max:10,timeWindow:'1 minute'}}};
  const registrationOpen=async()=>(await db.query('SELECT registration FROM server_state')).rows[0].registration as boolean;
  app.get('/api/registration',async()=>({open:await registrationOpen()}));
  app.post('/api/register',strict,async(q,r)=>{
    if(!await registrationOpen())throw new Fail(403,'Registration is closed. Ask your Tallygrid administrator.');
    const b=z.object({email,password:z.string().min(10).max(200),name:z.string().trim().min(1).max(80)}).parse(q.body);
    const id=randomUUID();
    const res=await db.query('INSERT INTO users(id,email,password_hash,display_name) VALUES($1,$2,$3,$4) ON CONFLICT(email) DO NOTHING RETURNING id',[id,b.email,await hash(b.password),b.name]);
    if(!res.rows[0])throw new Fail(409,'Email already registered');
    await start(r,id);return{id};
  });
  app.post('/api/login',strict,async(q,r)=>{
    const b=z.object({email,password:z.string().max(200)}).parse(q.body);
    const u=(await db.query('SELECT id,password_hash,disabled FROM users WHERE email=$1',[b.email])).rows[0];
    if(!u||!await verify(u.password_hash,b.password))throw new Fail(401,'Wrong email or password');
    if(u.disabled)throw new Fail(403,'This account has been disabled');
    await start(r,u.id);return{id:u.id};
  });
  app.post('/api/logout',async(q,r)=>{
    await db.query('DELETE FROM sessions WHERE token_hash=$1',[sha(q.cookies.sid??'')]);
    r.clearCookie('sid',{path:'/'});return{};
  });
  // Healthy means the database answers, not merely that the web server does.
  app.get('/api/health',async(_q,r)=>{
    try{await db.query('SELECT 1');return{ok:true}}catch{return r.code(503).send({ok:false,error:'The database is not answering'})}
  });
  app.get('/api/me',user);

  const pw=z.string().min(10).max(200);
  app.post('/api/forgot',strict,async q=>{
    const b=z.object({email}).parse(q.body);
    const u=(await db.query('SELECT id FROM users WHERE email=$1',[b.email])).rows[0];
    if(u){const t=randomBytes(32).toString('base64url');
      await db.query("INSERT INTO password_resets VALUES($1,$2,now()+interval '1 hour')",[sha(t),u.id]);
      await send(b.email,link+'/#reset='+t);}
    return{};
  });
  app.post('/api/reset',strict,async q=>{
    const b=z.object({token:z.string().max(100),password:pw}).parse(q.body);
    const h=await hash(b.password);
    await db.tx(async t=>{
      const x=(await t.query('DELETE FROM password_resets WHERE token_hash=$1 AND expires_at>now() RETURNING user_id',[sha(b.token)])).rows[0];
      if(!x)throw new Fail(400,'Reset link is invalid or expired');
      await t.query('UPDATE users SET password_hash=$2 WHERE id=$1',[x.user_id,h]);
      await t.query('DELETE FROM sessions WHERE user_id=$1',[x.user_id]);
      await t.query('DELETE FROM password_resets WHERE user_id=$1',[x.user_id]);
    });
    return{};
  });
  app.patch('/api/me',async q=>{
    const u=await user(q),b=z.object({name:z.string().trim().min(1).max(80)}).parse(q.body);
    await db.query('UPDATE users SET display_name=$2 WHERE id=$1',[u.id,b.name]);return{};
  });
  app.delete('/api/me',strict,async(q,r)=>{
    const u=await user(q),b=z.object({password:z.string().max(200)}).parse(q.body);
    const x=(await db.query('SELECT password_hash FROM users WHERE id=$1',[u.id])).rows[0];
    if(!await verify(x.password_hash,b.password))throw new Fail(403,'Wrong password');
    await db.tx(async t=>{
      await t.query("DELETE FROM documents WHERE id IN(SELECT document_id FROM document_members WHERE user_id=$1 AND role='owner')",[u.id]);
      await t.query('DELETE FROM users WHERE id=$1',[u.id]);
    });
    r.clearCookie('sid',{path:'/'});return{};
  });

  // Non-members get 404 so document IDs reveal nothing.
  const access=async(q:FastifyRequest,roles?:string[])=>{
    const u=await user(q);
    const id=uuid.parse((q.params as any).id);
    const m=(await db.query('SELECT role FROM document_members WHERE document_id=$1 AND user_id=$2',[id,u.id])).rows[0];
    if(!m)throw new Fail(404,'Not found');
    if(roles&&!roles.includes(m.role))throw new Fail(403,'Not allowed');
    return{u,id,role:m.role as string};
  };
  app.get('/api/documents',async q=>{
    const u=await user(q);
    return(await db.query(`SELECT d.id,d.title,d.updated_at,d.trashed_at,m.role,m.starred,m.folder_id,o.display_name AS owner FROM document_members m
      JOIN documents d ON d.id=m.document_id JOIN document_members om ON om.document_id=d.id AND om.role='owner' JOIN users o ON o.id=om.user_id
      WHERE m.user_id=$1 AND (d.trashed_at IS NULL OR m.role='owner') ORDER BY d.updated_at DESC`,[u.id])).rows;
  });
  const folderName=(q:FastifyRequest)=>String((q.body as any)?.name??'').trim().slice(0,100);
  const uuidOr=(v:unknown)=>typeof v==='string'&&/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(v)?v:null;
  filterViewRoutes(app,db,access);
  app.get('/api/folders',async q=>(await db.query('SELECT id,name FROM folders WHERE owner_id=$1 ORDER BY name',[(await user(q)).id])).rows);
  app.post('/api/folders',async(q,r)=>{
    const u=await user(q),name=folderName(q),id=randomUUID();if(!name)return r.code(400).send({error:'Enter a folder name'});
    await db.query('INSERT INTO folders(id,owner_id,name) VALUES($1,$2,$3)',[id,u.id,name]);return{id,name};
  });
  app.patch('/api/folders/:id',async(q,r)=>{
    const u=await user(q),id=uuidOr((q.params as any).id),name=folderName(q);if(!name)return r.code(400).send({error:'Enter a folder name'});
    const done=(await db.query('UPDATE folders SET name=$3 WHERE id=$1 AND owner_id=$2 RETURNING id',[id,u.id,name])).rows[0];
    return done?{ok:true}:r.code(404).send({error:'Folder not found'});
  });
  // Spreadsheets in a deleted folder are kept; the foreign key only clears their folder.
  app.delete('/api/folders/:id',async(q,r)=>{
    const u=await user(q),done=(await db.query('DELETE FROM folders WHERE id=$1 AND owner_id=$2 RETURNING id',[uuidOr((q.params as any).id),u.id])).rows[0];
    return done?{ok:true}:r.code(404).send({error:'Folder not found'});
  });
  app.put('/api/documents/:id/folder',async(q,r)=>{
    const u=await user(q),raw=(q.body as any)?.folder,folder=uuidOr(raw);
    const done=raw!==null&&!folder?null:(await db.query('UPDATE document_members SET folder_id=$3::uuid WHERE document_id=$1 AND user_id=$2 AND ($3::uuid IS NULL OR EXISTS(SELECT 1 FROM folders WHERE id=$3::uuid AND owner_id=$2)) RETURNING document_id',[uuidOr((q.params as any).id),u.id,folder])).rows[0];
    return done?{ok:true}:r.code(404).send({error:'Spreadsheet or folder not found'});
  });
  app.post('/api/documents',async q=>{
    const u=await user(q),id=randomUUID();
    const key=(q.body as any)?.template,tpl=typeof key==='string'&&Object.hasOwn(TEMPLATES,key)?TEMPLATES[key]:undefined,sheet=randomUUID();
    await db.tx(async t=>{
      await t.query("INSERT INTO documents(id,title) VALUES($1,$2)",[id,tpl?.name??'Untitled spreadsheet']);
      await t.query("INSERT INTO document_members(document_id,user_id,role) VALUES($1,$2,'owner')",[id,u.id]);
      await t.query("INSERT INTO sheets VALUES($1,$2,'Sheet1','a')",[sheet,id]);
      if(tpl)await writeCells(t,sheet,templateCells(tpl),0,u.id);
      if(tpl&&templateRules(tpl).length)await t.query('UPDATE sheets SET meta=$2 WHERE id=$1',[sheet,JSON.stringify({valid:templateRules(tpl)})]);
    });
    return{id};
  });
  app.get('/api/documents/:id',async q=>{
    const{id,role}=await access(q);
    const d=(await db.query('SELECT id,title,revision,trashed_at FROM documents WHERE id=$1',[id])).rows[0];
    if(d.trashed_at&&role!=='owner')throw new Fail(404,'Not found');
    return{...d,role};
  });
  app.patch('/api/documents/:id',async q=>{
    const b=z.object({title:z.string().trim().min(1).max(200).optional(),starred:z.boolean().optional(),trashed:z.boolean().optional()}).parse(q.body);
    const{u,id,role}=await access(q);
    if(b.title!==undefined&&!['owner','editor'].includes(role))throw new Fail(403,'Not allowed');
    if(b.trashed!==undefined&&role!=='owner')throw new Fail(403,'Not allowed');
    if(b.title!==undefined){await db.query('UPDATE documents SET title=$2,updated_at=now() WHERE id=$1',[id,b.title]);tell(id,{type:'title',title:b.title})}
    if(b.trashed!==undefined)await db.query('UPDATE documents SET trashed_at=CASE WHEN $2::boolean THEN now() END WHERE id=$1',[id,b.trashed]);
    if(b.starred!==undefined)await db.query('UPDATE document_members SET starred=$3 WHERE document_id=$1 AND user_id=$2',[id,u.id,b.starred]);
    return{};
  });
  app.put('/api/documents/:id/members',async q=>{
    const b=z.object({email,role:z.enum(['editor','commenter','viewer']).nullable()}).parse(q.body);
    const{u,id}=await access(q,['owner']);
    const t=(await db.query('SELECT id FROM users WHERE email=$1',[b.email])).rows[0];
    if(!t)throw new Fail(404,'No account with that email');
    if(t.id===u.id)throw new Fail(400,'The owner role cannot be changed here');
    if(b.role===null)await db.query('DELETE FROM document_members WHERE document_id=$1 AND user_id=$2',[id,t.id]);
    else await db.query('INSERT INTO document_members(document_id,user_id,role) VALUES($1,$2,$3) ON CONFLICT(document_id,user_id) DO UPDATE SET role=$3',[id,t.id,b.role]);
    await db.query('INSERT INTO audit_logs(actor_id,action,target,detail) VALUES($1,$2,$3,$4)',[u.id,'member.set',id,JSON.stringify({user:t.id,role:b.role})]);
    if(b.role)for(const p of rooms.get(id)??[])if(p.userId===t.id)p.socket.send(JSON.stringify({type:'role',role:b.role}));
    return{};
  });
  app.get('/api/documents/:id/members',async q=>{
    const{id}=await access(q,['owner']);
    return(await db.query('SELECT u.email,u.display_name,m.role FROM document_members m JOIN users u ON u.id=m.user_id WHERE document_id=$1 ORDER BY u.email',[id])).rows;
  });
  app.post('/api/documents/:id/owner',async q=>{
    const b=z.object({email}).parse(q.body),{u,id}=await access(q,['owner']);
    await db.tx(async t=>{
      const n=(await t.query('SELECT m.user_id FROM document_members m JOIN users u ON u.id=m.user_id WHERE document_id=$1 AND email=$2',[id,b.email])).rows[0];
      if(!n||n.user_id===u.id)throw new Fail(400,'Share with that person first');
      const old=await t.query("UPDATE document_members SET role='editor' WHERE document_id=$1 AND user_id=$2 AND role='owner' RETURNING user_id",[id,u.id]);
      if(!old.rows[0])throw new Fail(403,'Not allowed');
      await t.query("UPDATE document_members SET role='owner' WHERE document_id=$1 AND user_id=$2",[id,n.user_id]);
      await t.query("INSERT INTO audit_logs(actor_id,action,target) VALUES($1,'owner.transfer',$2)",[u.id,id]);
    });
    return{};
  });
  app.delete('/api/documents/:id',async q=>{
    const{id}=await access(q,['owner']);
    const x=await db.query('DELETE FROM documents WHERE id=$1 AND trashed_at IS NOT NULL RETURNING id',[id]);
    if(!x.rows[0])throw new Fail(400,'Move it to trash first');
    return{};
  });
  type Peer={socket:any,userId:string,token:string,name?:string,key?:string,sel?:unknown};
  const rooms=new Map<string,Set<Peer>>(),queues=new Map<string,Promise<unknown>>();
  // One queue per document keeps snapshots and broadcasts in revision order (single server process).
  const queue=(id:string,f:()=>Promise<unknown>)=>{const p=(queues.get(id)??Promise.resolve()).then(f).catch(e=>console.error(e));queues.set(id,p);return p};
  const allowed=async(id:string,p:Peer)=>(await db.query(`SELECT m.role FROM sessions s JOIN document_members m ON m.user_id=s.user_id JOIN documents d ON d.id=m.document_id
    WHERE s.token_hash=$1 AND s.expires_at>now() AND d.id=$2 AND (d.trashed_at IS NULL OR m.role='owner')`,[p.token,id])).rows[0]?.role;
  const presence=(id:string)=>{const room=[...rooms.get(id)??[]];for(const p of room)p.socket.send(JSON.stringify({type:'presence',peers:room.filter(o=>o!==p).map(o=>({key:o.key,name:o.name,sel:o.sel}))}))};
  const sweep=async(id:string)=>{for(const p of rooms.get(id)??[])if(!await allowed(id,p))p.socket.close(4403,'Access removed')};
  const snapshot=async(id:string)=>({type:'snapshot',
    revision:Number((await db.query('SELECT revision FROM documents WHERE id=$1',[id])).rows[0].revision),
    epoch:(await db.query('SELECT epoch FROM server_state')).rows[0].epoch,
    ...await contents(db,id)});
  const tell=(id:string,msg:object)=>{for(const p of rooms.get(id)??[])p.socket.send(JSON.stringify(msg))};
  app.addHook('onResponse',async q=>{if(q.method!=='GET')for(const id of rooms.keys())await sweep(id)});

  const writers=['owner','editor','commenter'];
  const text=z.string().trim().min(1).max(4000).regex(/^[^\u0000]*$/);
  app.get('/api/documents/:id/comments',async q=>{
    const{u,id}=await access(q);
    return(await db.query(`SELECT c.id,c.sheet_id,c.row_id,c.col_id,c.parent_id,c.body,c.resolved,c.created_at,c.updated_at,coalesce(u.display_name,'Deleted user') AS author,coalesce(c.author_id=$2,false) AS mine
      FROM comments c LEFT JOIN users u ON u.id=c.author_id WHERE c.document_id=$1 ORDER BY c.created_at`,[id,u.id])).rows;
  });
  const mention=async(doc:string,comment:string,author:{id:string,display_name:string},body:string)=>{
    const emails=[...new Set([...body.matchAll(/@([\w.+-]+@[\w-]+(?:\.[\w-]+)+)/g)].map(m=>m[1].toLowerCase()))].slice(0,20);
    for(const e of emails){
      const t=(await db.query('SELECT u.id FROM users u JOIN document_members m ON m.user_id=u.id WHERE m.document_id=$1 AND u.email=$2',[doc,e])).rows[0];
      if(t&&t.id!==author.id)await db.query('INSERT INTO notifications(id,user_id,document_id,comment_id,text) VALUES($1,$2,$3,$4,$5)',[randomUUID(),t.id,doc,comment,`${author.display_name} mentioned you: ${body.slice(0,200)}`]);
    }
  };
  app.post('/api/documents/:id/comments',async q=>{
    const{u,id}=await access(q,writers),b=z.object({sheet:uuid,row:z.number().int().min(0),col:z.number().int().min(0),parent:uuid.optional(),body:text}).parse(q.body);
    if(!(await db.query('SELECT 1 FROM sheets WHERE id=$1 AND document_id=$2 AND NOT deleted',[b.sheet,id])).rows[0])throw new Fail(404,'That sheet no longer exists');
    if(b.parent&&!(await db.query('SELECT 1 FROM comments WHERE id=$1 AND document_id=$2 AND parent_id IS NULL',[b.parent,id])).rows[0])throw new Fail(404,'That comment no longer exists');
    const cid=randomUUID();
    await db.query('INSERT INTO comments(id,document_id,sheet_id,row_id,col_id,parent_id,author_id,body) VALUES($1,$2,$3,$4,$5,$6,$7,$8)',[cid,id,b.sheet,String(b.row),String(b.col),b.parent??null,u.id,b.body]);
    await mention(id,cid,u,b.body);tell(id,{type:'comments'});return{id:cid};
  });
  const comment=async(doc:string,cid:string)=>{
    const c=(await db.query('SELECT author_id FROM comments WHERE id=$1 AND document_id=$2',[uuid.parse(cid),doc])).rows[0];
    if(!c)throw new Fail(404,'Not found');return c;
  };
  app.patch('/api/documents/:id/comments/:cid',async q=>{
    const{u,id}=await access(q,writers),b=z.object({body:text.optional(),resolved:z.boolean().optional()}).parse(q.body),cid=(q.params as any).cid;
    const c=await comment(id,cid);
    if(b.body!==undefined){if(c.author_id!==u.id)throw new Fail(403,'Only the author can edit a comment');await db.query('UPDATE comments SET body=$2,updated_at=now() WHERE id=$1',[cid,b.body]);await mention(id,cid,u,b.body)}
    if(b.resolved!==undefined)await db.query('UPDATE comments SET resolved=$2,updated_at=now() WHERE id=$1',[cid,b.resolved]);
    tell(id,{type:'comments'});return{};
  });
  app.delete('/api/documents/:id/comments/:cid',async q=>{
    const{u,id,role}=await access(q,writers),cid=(q.params as any).cid,c=await comment(id,cid);
    if(c.author_id!==u.id&&role!=='owner')throw new Fail(403,'Not allowed');
    await db.query('DELETE FROM comments WHERE id=$1',[cid]);tell(id,{type:'comments'});return{};
  });
  app.get('/api/notifications',async q=>{
    const u=await user(q);
    // Only documents the user can still open.
    return(await db.query('SELECT n.id,n.document_id,n.text,n.read,n.created_at,d.title FROM notifications n JOIN documents d ON d.id=n.document_id JOIN document_members m ON m.document_id=d.id AND m.user_id=n.user_id WHERE n.user_id=$1 AND d.trashed_at IS NULL ORDER BY n.created_at DESC LIMIT 50',[u.id])).rows;
  });
  app.post('/api/notifications/read',async q=>{const u=await user(q);await db.query('UPDATE notifications SET read=true WHERE user_id=$1',[u.id]);return{}});

  // History holds content that may since have been removed, so it is limited to people who can edit.
  const editors=['owner','editor'];
  app.get('/api/documents/:id/versions',async q=>{
    const{id}=await access(q,editors);
    return(await db.query("SELECT v.id,v.name,v.revision,v.created_at,coalesce(u.display_name,'Deleted user') AS author FROM versions v LEFT JOIN users u ON u.id=v.author_id WHERE document_id=$1 ORDER BY v.created_at DESC LIMIT 200",[id])).rows;
  });
  app.get('/api/documents/:id/versions/:vid',async q=>{
    const{id}=await access(q,editors);
    const v=(await db.query('SELECT data FROM versions WHERE id=$1 AND document_id=$2',[uuid.parse((q.params as any).vid),id])).rows[0];
    if(!v)throw new Fail(404,'Not found');return v.data;
  });
  app.post('/api/documents/:id/versions',async q=>{
    const{u,id}=await access(q,editors),b=z.object({name:z.string().trim().min(1).max(100)}).parse(q.body);
    return{id:await db.tx(async t=>saveVersion(t,id,Number((await t.query('SELECT revision FROM documents WHERE id=$1 FOR UPDATE',[id])).rows[0].revision),u.id,b.name))};
  });
  app.post('/api/documents/:id/copy',async q=>{
    const{u,id}=await access(q),copy=randomUUID();
    await db.tx(async t=>{
      const d=(await t.query('SELECT title,meta FROM documents WHERE id=$1 AND trashed_at IS NULL',[id])).rows[0];
      if(!d)throw new Fail(404,'Not found');
      const src=await contents(t,id),ids=new Map<string,string>(src.sheets.map(s=>[s.id,randomUUID()]));
      const meta={...d.meta,names:Object.fromEntries(Object.entries<any>(d.meta.names??{}).filter(([,v])=>ids.has(v.sheet)).map(([k,v])=>[k,{...v,sheet:ids.get(v.sheet)}]))};
      await t.query('INSERT INTO documents(id,title,meta) VALUES($1,$2,$3)',[copy,('Copy of '+d.title).slice(0,200),JSON.stringify(meta)]);
      await t.query("INSERT INTO document_members(document_id,user_id,role) VALUES($1,$2,'owner')",[copy,u.id]);
      for(const s of src.sheets){
        // A pivot table keeps reading the copied source sheet, not the original.
        if(s.meta.pivot&&ids.has(s.meta.pivot.source))s.meta={...s.meta,pivot:{...s.meta.pivot,source:ids.get(s.meta.pivot.source)}};
        await t.query('INSERT INTO sheets(id,document_id,name,position,layout,meta) VALUES($1,$2,$3,$4,$5,$6)',[ids.get(s.id),copy,s.name,s.position,JSON.stringify(s.layout),JSON.stringify(s.meta)]);
        await t.query('INSERT INTO cells(sheet_id,row_id,col_id,input,style,revision,actor_id) SELECT $2::uuid,row_id,col_id,input,style,0,$3::uuid FROM cells WHERE sheet_id=$1',[s.id,ids.get(s.id),u.id]);
      }
    });
    return{id:copy};
  });
  app.get('/api/documents/:id/live',{websocket:true,preValidation:async q=>{if(!q.headers.origin||!trusted(q))throw new Fail(403,'Bad origin');if(paused)throw new Fail(503,'Restoring');await access(q)}},(socket,q)=>{
    const id=(q.params as any).id as string;
    let peer:Peer|undefined;
    const room=rooms.get(id)??new Set<Peer>();rooms.set(id,room);
    socket.on('close',()=>{if(peer&&room.delete(peer))presence(id)});
    const joined=user(q).then(u=>queue(id,async()=>{
      peer={socket,userId:u.id,token:sha(q.cookies.sid!),name:u.display_name,key:randomUUID()};
      const role=await allowed(id,peer);if(!role)return socket.close(4403);
      const revision=Number((await db.query('SELECT revision FROM documents WHERE id=$1',[id])).rows[0].revision);
      room.add(peer);socket.send(JSON.stringify({...await snapshot(id),role}));presence(id);
    }));
    socket.on('message',async(raw:Buffer)=>{
      await joined;
      let msg:any;try{msg=JSON.parse(String(raw))}catch{return socket.close(4400,'Invalid message')}
      queue(id,async()=>{
        if(!peer||!await allowed(id,peer))return socket.close(4403);
        if(msg?.type==='presence'){const s=z.object({sheet:z.string().uuid(),r:z.number().int(),c:z.number().int(),r2:z.number().int().optional(),c2:z.number().int().optional()}).safeParse(msg);if(s.success){peer.sel=s.data;presence(id)}return}
        let op;try{op=Op.parse(msg)}catch{return socket.close(4400,'Invalid operation')}
        let out;try{out=await apply(db,id,peer.userId,op)}
        catch(e:any){console.error(e);
          // Bad data would fail on every retry; anything else is transient, so the client reconnects and resends.
          if(String(e.code).startsWith('22'))return socket.send(JSON.stringify({type:'reject',opId:op.opId,reason:'That change could not be saved'}));
          return socket.close(1011,'Server error')}
        if(out.type!=='op'&&out.type!=='structure'&&out.type!=='meta')return socket.send(JSON.stringify(out));
        const snap=out.type==='structure'?await snapshot(id):null;
        const peers=[...room],roles=await Promise.all(peers.map(p=>allowed(id,p)));
        peers.forEach((p,i)=>{if(roles[i]){p.socket.send(JSON.stringify(snap?{...snap,role:roles[i],opId:out.opId}:out));if(snap)p.socket.send(JSON.stringify({type:'comments'}))}else p.socket.close(4403,'Access removed')});
      });
    });
  });
  adminRoutes(app,db,user,{
    list:()=>[...rooms].flatMap(([documentId,room])=>[...room].map(p=>({userId:p.userId,name:p.name,documentId}))),
    drop:userId=>{for(const room of rooms.values())for(const p of room)if(p.userId===userId)p.socket.close(1012,'Sign in again')},
    pause:async()=>{paused=true;for(const room of rooms.values())for(const p of room)p.socket.close(1012,'Server restoring');await Promise.all(queues.values());return()=>{paused=false}},
  },options.backupDir??'data/backups');
  if(options.webDir)await app.register(staticFiles,{root:options.webDir});
  return app;
}
