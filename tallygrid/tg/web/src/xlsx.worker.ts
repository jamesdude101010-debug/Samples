import {fromXlsx} from './files';
self.onmessage=async(e:MessageEvent<ArrayBuffer>)=>{
  try{self.postMessage({data:await fromXlsx(e.data)})}
  catch(err){self.postMessage({error:String((err as Error)?.message??err)})}
};
