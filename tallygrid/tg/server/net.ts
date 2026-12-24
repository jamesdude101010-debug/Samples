/** LAN addresses and the same-origin rule for a server reached by IP address or machine name. */
import {networkInterfaces,hostname} from 'node:os';
export const lanAddresses=()=>Object.values(networkInterfaces()).flat().filter(x=>x&&x.family==='IPv4'&&!x.internal).map(x=>x!.address);
let cache:{at:number,set:Set<string>}|undefined;
function ownNames(extra:string[]){
  // Refreshed regularly because DHCP can change the address while the server runs.
  if(!cache||Date.now()-cache.at>30000){const h=hostname().toLowerCase();cache={at:Date.now(),set:new Set(['localhost','127.0.0.1','[::1]',h,h+'.local',...lanAddresses()])}}
  return new Set([...cache.set,...extra.map(x=>x.toLowerCase())]);
}
/**
 * A browser request is accepted when its Origin is the address it was sent to and that address is one
 * of this computer's own (which blocks DNS rebinding), or when the origin was configured explicitly.
 */
export function okOrigin(origin:string,host:string|undefined,configured:string[],extraHosts:string[]=[]){
  if(configured.includes(origin))return true;
  try{const u=new URL(origin);return u.host===host?.toLowerCase()&&ownNames(extraHosts).has(u.hostname)}catch{return false}
}
