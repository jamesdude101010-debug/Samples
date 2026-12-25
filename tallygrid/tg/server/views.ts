import {randomUUID} from 'node:crypto';
import {z} from 'zod';
import type {FastifyInstance,FastifyRequest} from 'fastify';
import type {DB} from './app';
import {filterShape} from './ops';
const key=z.object({c:z.number().int(),asc:z.boolean(),bg:z.string().max(7).optional(),color:z.string().max(7).optional()});
const filter=filterShape.extend({sort:key.optional(),sorts:z.array(key).max(5).optional()});
const name=z.string().trim().min(1).max(60),uuid=z.string().uuid();
/** Personal filter views. Every query is limited to the signed-in user, and any role may keep its own. */
export function filterViewRoutes(app:FastifyInstance,db:DB,access:(q:FastifyRequest)=>Promise<{u:{id:string},id:string}>){
  const base='/api/documents/:id/filter-views';
  app.get(base,async q=>{const{u,id}=await access(q);return(await db.query('SELECT v.id,v.sheet_id AS sheet,v.name,v.filter FROM filter_views v JOIN sheets s ON s.id=v.sheet_id WHERE s.document_id=$1 AND v.user_id=$2 ORDER BY v.name',[id,u.id])).rows});
  app.post(base,async(q,r)=>{
    const{u,id}=await access(q),b=z.object({sheet:uuid,name,filter}).parse(q.body),view=randomUUID();
    if(!(await db.query('SELECT 1 FROM sheets WHERE id=$1 AND document_id=$2 AND NOT deleted',[b.sheet,id])).rows[0])return r.code(404).send({error:'Sheet not found'});
    if(Number((await db.query('SELECT count(*) AS n FROM filter_views WHERE sheet_id=$1 AND user_id=$2',[b.sheet,u.id])).rows[0].n)>=50)return r.code(400).send({error:'A sheet can hold 50 filter views per person'});
    await db.query('INSERT INTO filter_views(id,sheet_id,user_id,name,filter) VALUES($1,$2,$3,$4,$5)',[view,b.sheet,u.id,b.name,JSON.stringify(b.filter)]);
    return{id:view,sheet:b.sheet,name:b.name,filter:b.filter};
  });
  const mine='id=$1 AND user_id=$2 AND sheet_id IN(SELECT id FROM sheets WHERE document_id=$3)';
  app.patch(base+'/:view',async(q,r)=>{
    const{u,id}=await access(q),b=z.object({name:name.optional(),filter:filter.optional()}).parse(q.body),view=uuid.parse((q.params as any).view);
    const done=(await db.query(`UPDATE filter_views SET name=COALESCE($4,name),filter=COALESCE($5::jsonb,filter) WHERE ${mine} RETURNING id`,[view,u.id,id,b.name??null,b.filter?JSON.stringify(b.filter):null])).rows[0];
    return done?{ok:true}:r.code(404).send({error:'Filter view not found'});
  });
  app.delete(base+'/:view',async(q,r)=>{
    const{u,id}=await access(q),done=(await db.query(`DELETE FROM filter_views WHERE ${mine} RETURNING id`,[uuid.parse((q.params as any).view),u.id,id])).rows[0];
    return done?{ok:true}:r.code(404).send({error:'Filter view not found'});
  });
}
