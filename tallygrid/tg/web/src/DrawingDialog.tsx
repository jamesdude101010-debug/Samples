import {useRef,useState} from 'react';
const W=600,H=360;
export function DrawingDialog({save,close}:{save:(src:string,w:number,h:number)=>string|null,close:()=>void}){
  const canvas=useRef<HTMLCanvasElement>(null),last=useRef<[number,number]|null>(null);
  const[color,setColor]=useState('#202124'),[width,setWidth]=useState(3),[used,setUsed]=useState(false),[err,setErr]=useState('');
  const at=(e:React.PointerEvent):[number,number]=>{const b=canvas.current!.getBoundingClientRect();return[(e.clientX-b.left)*W/b.width,(e.clientY-b.top)*H/b.height]};
  const line=(from:[number,number],to:[number,number])=>{const g=canvas.current!.getContext('2d')!;g.strokeStyle=color;g.lineWidth=width;g.lineCap='round';g.beginPath();g.moveTo(...from);g.lineTo(...to);g.stroke();setUsed(true)};
  return <dialog open aria-label="Drawing" style={{position:'fixed',top:'10%',zIndex:30}} onKeyDown={e=>{e.stopPropagation();if(e.key==='Escape')close()}}>
    <h2>Drawing</h2>
    <p><label>Colour <input type="color" value={color} onChange={e=>setColor(e.target.value)}/></label> <label>Pen <select value={width} onChange={e=>setWidth(+e.target.value)}><option value={2}>Fine</option><option value={3}>Medium</option><option value={8}>Thick</option></select></label> <button onClick={()=>{canvas.current!.getContext('2d')!.clearRect(0,0,W,H);setUsed(false)}}>Clear</button></p>
    <canvas ref={canvas} width={W} height={H} aria-label="Drawing area" style={{border:'1px solid #ccc',background:'#fff',touchAction:'none',maxWidth:'80vw',cursor:'crosshair'}}
      onPointerDown={e=>{e.currentTarget.setPointerCapture(e.pointerId);last.current=at(e);line(last.current,last.current)}}
      onPointerMove={e=>{if(!last.current)return;const p=at(e);line(last.current,p);last.current=p}} onPointerUp={()=>{last.current=null}}/>
    <p role="alert">{err}</p>
    <button className="primary" disabled={!used} onClick={()=>{const m=save(canvas.current!.toDataURL('image/png'),W,H);if(m)setErr(m);else close()}}>Save to sheet</button> <button onClick={close}>Cancel</button>
  </dialog>;
}
