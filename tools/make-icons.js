// Optional maintainer tool. Node.js only, no packages. Regenerate all embedded ICOs
// after changing the geometry. A 32-bit BGRA DIB and a monochrome AND mask per size.
'use strict';
const fs = require('fs');
const path = require('path');
const sizes = [16, 20, 24, 32, 40, 48, 64];
const samples = 12;
function raster(size, rgb) {
  const maskRow = Math.ceil(size / 32) * 4;
  const dib = Buffer.alloc(40 + size * (4 * size + maskRow));
  dib.writeUInt32LE(40, 0);
  dib.writeInt32LE(size, 4);
  dib.writeInt32LE(size * 2, 8);
  dib.writeUInt16LE(1, 12);
  dib.writeUInt16LE(32, 14);
  dib.writeUInt32LE(4 * size * size, 20);
  const pen = size === 16 ? 1.08 : size / 16 * 1.04;
  const center = size / 2 - Math.round(pen) % 2 * 0.5;
  const radius = size / 16 * 3.35;
  const end = size / 2 - 0.50;
  const begin = size / 16 * 5.12;
  function inside(x, y) {
    const a = Math.abs(x), b = Math.abs(y);
    if (Math.abs(Math.sqrt(x*x + y*y) - radius) <= pen / 2) return true;
    const axial = Math.max(a,b);
    if (Math.min(a,b) <= pen / 2 && axial >= begin && axial <= end) return true;
    const diagonal = (a + b) * Math.SQRT1_2;
    return Math.abs(a - b) * Math.SQRT1_2 <= pen / 2 && diagonal >= begin && diagonal <= end;
  }
  for (let y=0; y<size; y++) {
    for (let x=0; x<size; x++) {
      let hit=0;
      for(let j=0; j<samples; j++) for (let i=0; i<samples; i++) {
        if (inside(x+(i+.5)/samples-center, y+(j+.5)/samples-center)) hit++;
      }
      const offset = 40 + ((size-y-1)*size + x)*4;
      const alpha = Math.round(hit*255/(samples*samples));
      if (alpha) {
        dib.set([rgb[2],rgb[1],rgb[0],alpha],offset);
      } else {
        const pos = 40 + size*size*4 + (size-y-1)*maskRow + (x >> 3);
        dib[pos] |= 0x80 >> (x & 7);
      }
    }
  }
  return dib;
}

for (const [name,rgb] of Object.entries({White:[255,255,255],Black:[20,20,20],App:[0,120,212]})) {
  const table = Buffer.alloc(6+sizes.length*16);
  table.writeUInt16LE(1,2);
  table.writeUInt16LE(sizes.length,4);
  let pos = table.length;
  const contents = sizes.map((size,i)=>{
    const data=raster(size,rgb);
    const base=6+16*i;
    table[base]=table[base+1]=size;
    table.writeUInt16LE(1,base+4);
    table.writeUInt16LE(32,base+6);
    table.writeUInt32LE(data.length,base+8);
    table.writeUInt32LE(pos,base+12);
    pos+=data.length;
    return data;
  });
  fs.writeFileSync(path.join(__dirname,'..','assets',name+'.ico'),Buffer.concat([table,...contents]));
}
