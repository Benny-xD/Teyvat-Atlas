// Compass emblem, generated as a multi-resolution Windows icon.
const fs=require('node:fs'),path=require('node:path');
const sizes=[16,24,32,48,64,128,256];
const files=sizes.map(n=>{
 const pitch=Math.ceil(n/32)*4,b=Buffer.alloc(40+4*n*n+pitch*n);
 b.writeUInt32LE(40,0);b.writeInt32LE(n,4);b.writeInt32LE(2*n,8);b.writeUInt16LE(1,12);b.writeUInt16LE(32,14);b.writeUInt32LE(b.length-40,20);
 for(let i=0;i<n;i++)for(let j=0;j<n;j++){
  const out=[0,0,0,0];
  for(let dx=0;dx<4;dx++)for(let dy=0;dy<4;dy++){
   const x=(j+(dx+.5)/4)/n*2-1,y=(n-i-1+(dy+.5)/4)/n*2-1,r=Math.hypot(x,y);
   if(r>.985)continue;
   const a=Math.max(Math.abs(x),Math.abs(y)),h=Math.min(Math.abs(x),Math.abs(y));
   const star=a+.003+3.45*h<.88&&Math.abs(x)*1.25+Math.abs(y)>.215;
   const gold=star||Math.abs(r-.64)<.026||r>.92||Math.abs(Math.abs(x)-.475)+Math.abs(Math.abs(y)-.475)<.085;
   const rgb=gold?[252-20*y,211-28*y,142-25*y]:[38-12*y,34-4*y,73-16*y];
   for(let k=0;k<3;k++)out[k]+=Math.min(255,rgb[2-k]);
   out[3]++
  }
  const pos=40+4*(i*n+j);
  for(let k=0;k<3;k++)b[pos+k]=Math.round(out[k]/(out[3]||1));
  b[pos+3]=Math.round(out[3]*255/16);
  if(!out[3])b[40+4*n*n+i*pitch+(j>>3)]|=128>>(j%8)
 }
 return b
});
const h=Buffer.alloc(6+16*sizes.length);h.writeUInt16LE(1,2);h.writeUInt16LE(sizes.length,4);let off=h.length;
files.forEach((f,i)=>{const a=6+16*i;h[a]=h[a+1]=sizes[i]%256;h.writeUInt16LE(1,a+4);h.writeUInt16LE(32,a+6);h.writeUInt32LE(f.length,a+8);h.writeUInt32LE(off,a+12);off+=f.length});
fs.writeFileSync(path.resolve(process.argv[2]||'Atlas.ico'),Buffer.concat([h,...files]));
