'use strict';
const $ = id => document.getElementById(id);
const shots = [
 ['gate-route','校门前的路线地图','Route map at the gate'],
 ['engineering-model','前工院模型','Engineering Building model'],
 ['meian-question','梅庵 · 选择问题卡','Mei’an · Choose a question'],
 ['meian-answer','梅庵 · 叮东的回答','Mei’an · Dingdong’s answer']
];
const stops = [
 ['四牌楼大门','Campus gate','校训印台','Stamp the university motto','在校门前盖下「止、于、至、善」四枚印章。集齐后，灯笼会亮起。','Collect four seals to form the university motto. The lanterns light up when all four are stamped.',0],
 ['前工院','Engineering','图纸成形','Build from a blueprint','从图纸上搭起 1929 年的前工院，切换到今天的楼体，再分层观察。','Build the 1929 Engineering Building from a drawing. Switch to its present form and separate the floors.',1],
 ['大礼堂','Auditorium','滴水涌泉','Bring the fountain to life','往池中滴入三滴水，看涟漪散开、喷泉涌起，大礼堂的穹顶随之亮起。','Drop water into the pool three times. Watch the ripples spread, the fountain rise and the dome glow.',-1],
 ['梅庵','Mei’an','松风琴韵','Play the guqin','轻拨七根琴弦，让「泠泠七弦上，静听松风寒」逐字亮起。听完讲解，还能向叮东提问。','Pluck seven strings to reveal a poem character by character. After the narration, ask Dingdong about Mei’an.',2]
];
let en=new URLSearchParams(location.search).get('lang')==='en',slide=0,stopIndex=0;
const pick=(zh,eng)=>en?eng:zh;
const buttons=[...document.querySelectorAll('.map button,.choices button')];
function showSlide(i){
 slide=(i+shots.length)%shots.length;
 const shot=shots[slide],text=pick('头显实景 · ','PICO · ')+shot[en?2:1];
 $('full').href=$('shot').src='screenshots/'+shot[0]+'.jpg';
 $('shot').alt=$('caption').textContent=text;
 $('count').textContent='0'+(slide+1)+' / 04';
}
function selectStop(i){
 stopIndex=i;
 buttons.forEach((btn,n)=>{
  const j=n%4,label=stops[j][+en];
  btn.setAttribute('aria-pressed',String(i===j));
  btn.setAttribute('aria-label',(j+1)+' '+label);
  if(n>=4)btn.textContent=label;
 });
 const s=stops[i];
 $('place').textContent=s[+en]+' · '+s[2+Number(en)];
 $('story').textContent=s[4+Number(en)];
 $('bigStop').href=$('placeImg').src=s[6]<0?'hall.jpg':'screenshots/'+shots[s[6]][0]+'.jpg';
 $('placeImg').alt=$('credit').textContent=s[6]<0?pick('大礼堂地标照片','Auditorium photograph'):pick('头显实景 · ','PICO · ')+shots[s[6]][en?2:1];
 updateStop();
}
function render(){
 document.documentElement.lang=en?'en':'zh-CN';
 $('lang').textContent=pick('English','中文');
 $('lang').lang=pick('en','zh-CN');
 $('prev').ariaLabel=pick('上一张','Previous screenshot');
 $('next').ariaLabel=pick('下一张','Next screenshot');
 $('guide').href='https://github.com/sbpshsjf/CampusAR__seu'+pick('#readme','/blob/main/README_EN.md');
 document.querySelectorAll('[data-en]').forEach(el=>{if(!el.dataset.zh)el.dataset.zh=el.textContent;el.textContent=pick(el.dataset.zh,el.dataset.en)});
 document.querySelector('[data-alt]').alt=pick('四牌楼导览路线','Sipailou tour route');
 showSlide(slide);selectStop(stopIndex);modelUI();
}
buttons.forEach((b,i)=>b.onclick=()=>selectStop(i%4));
$('prev').onclick=()=>showSlide(slide-1);
$('next').onclick=()=>showSlide(slide+1);
$('lang').onclick=()=>{en=!en;const url=new URL(location.href);url.searchParams.set('lang',en?'en':'zh');history.replaceState(null,'',url);render()};
$('copy').onclick=async()=>{
 const el=$('citation');
 try{await navigator.clipboard.writeText(el.textContent);$('copy').textContent=pick('已复制','Copied')}
 catch{const range=document.createRange();range.selectNodeContents(el);getSelection().removeAllRanges();getSelection().addRange(range);$('copy').textContent=pick('已选中，请复制','Selected · copy manually')}
 setTimeout(()=>$('copy').textContent=pick('复制引用','Copy citation'),2400);
};
// The filenames and period labels come from GalleryBank.asset.
const archive=[
 ['door_2.png','door_4.jpg','国立中央大学时期','National Central University'],
 ['qian_1.jpg','qian_2.jpg','前工院原楼','Original building'],
 ['hall_1.jpg','hall_3.jpg','国立中央大学时期','National Central University'],
 ['mei_2.jpg','mei_3.jpg','梅庵旧照','Historic view']
];
const seals=['door','qian','hall','mei'];
const storageKey='campusar.passport.v1';
let mask=0,historyMode=true,photoIndex=0,album=[];
try{mask=Number(localStorage.getItem(storageKey))&15}catch{}
for(const name of seals){
 const img=new Image();img.src='tour_stamp_'+name+'.png';$('stamps').append(img);
}
function passport(){
 const count=mask.toString(2).split('1').length-1;
 $('progress').textContent=pick('校园集章','CAMPUS SEALS')+'　'+count+' / 4';
 [...$('stamps').children].forEach((img,i)=>{
  const active=!!(mask&(1<<i));
  img.classList.toggle('ink',active);
  img.alt=stops[i][+en]+(active?pick(' 已收集',' collected'):pick(' 未收集',' missing'));
  buttons[i].classList.toggle('visited',active);
 });
 const done=mask===15,got=!!(mask&(1<<stopIndex));
 $('collect').disabled=got&&!done;
 $('collect').textContent=done?pick('查看纪念卡','View souvenir'):got?pick('已盖章 ✓','Collected ✓'):pick('盖下本站印章','Collect seal');
 $('forward').textContent=pick('下一站 →','Next stop →');
 $('forward').hidden=done;
 $('resetStamps').hidden=!mask;
 $('trail').style.strokeDasharray=stopIndex+' 4';
}
function saveProgress(n){
 mask=n;
 try{localStorage.setItem(storageKey,String(mask))}catch{}
 passport();
}
$('collect').onclick=()=>{if(mask===15)return card();saveProgress(mask|(1<<stopIndex));if(mask===15)card()};
$('forward').onclick=()=>{
 for(let k=1;k<=4;k++){const n=(stopIndex+k)%4;if(!(mask&(1<<n))){selectStop(n);if(innerWidth<901)document.querySelector('.choices').scrollIntoView({block:'start'});break}}
};
$('resetStamps').onclick=()=>{if(confirm(pick('清空本浏览器的集章进度？','Clear the seals saved in this browser?'))){saveProgress(0);selectStop(0)}};
async function card(){
 const c=document.createElement('canvas'),g=c.getContext('2d');
 c.width=1200;c.height=870;
 const photo=new Image();photo.src='screenshots/gate-route.jpg';
 await Promise.all([photo,...$('stamps').children].map(img=>img.decode()));
 g.fillStyle='#fff9e9';g.fillRect(0,0,1200,870);
 g.drawImage(photo,0,0,1200,690);
 const shade=g.createLinearGradient(0,50,0,510);
 shade.addColorStop(0,'#062f2860');shade.addColorStop(1,'#062f28');
 g.fillStyle=shade;g.fillRect(0,0,1200,510);
 g.fillStyle='#ffda88';g.font='bold 26px sans-serif';g.fillText('CAMPUSAR     /     SIPAILOU',64,78);g.fillText('04   /   04',908,78);
 g.fillStyle='#fff8e9';g.font='bold 82px serif';g.fillText(pick('影映东南','CampusAR'),60,375);
 g.font='30px sans-serif';g.fillText(pick('东南大学 · 四牌楼校园纪念卡','Southeast University · Sipailou campus'),66,450);
 g.fillStyle='#fff9e9';g.fillRect(0,510,1200,360);
 g.fillStyle='#123c31';g.textAlign='center';g.font='26px sans-serif';
 [...$('stamps').children].forEach((img,i)=>{g.drawImage(img,60+i*300,560,180,180);g.fillText(stops[i][+en],150+300*i,797)});
 $('saveCard').href=$('souvenirImg').src=c.toDataURL('image/png');
 $('souvenir').showModal();
}
$('closeCard').onclick=()=>$('souvenir').close();
function updateStop(){
 const a=archive[stopIndex];
 $('past').src=a[0];$('present').src=a[1];
 $('past').alt=a[en?3:2];$('present').alt=stops[stopIndex][+en]+pick('近照',' today');
 $('oldPhoto').textContent=$('past').alt+' ↗';
 $('newPhoto').textContent=pick('近照 ↗','Recent view ↗');
 $('compare').hidden=$('legends').hidden=!historyMode;
 $('credit').hidden=$('bigStop').hidden=historyMode;
 $('viewMode').textContent=historyMode?(stopIndex===2?pick('查看地标','Landmark'):pick('头显实景','Headset view')):pick('今昔对比','Then & now');
 $('split').ariaLabel=pick('拖动对比今昔','Compare past and present');
 $('split').value=50;syncCompare();passport();
}
function syncCompare(){$('compare').style.setProperty('--split',$('split').value+'%')}
$('split').oninput=syncCompare;
$('viewMode').onclick=()=>{historyMode=!historyMode;updateStop()};
function lightbox(items,index){
 album=items;photoIndex=(index+items.length)%items.length;
 const [src,label]=items[photoIndex];$('large').src=src;$('large').alt=$('photoCaption').textContent=label;
 $('photoCount').textContent=(photoIndex+1)+' / '+items.length;
 $('leftPhoto').hidden=$('rightPhoto').hidden=items.length===1;
 if(!$('viewer').open)$('viewer').showModal();
}
function headset(i){lightbox(shots.map(s=>['screenshots/'+s[0]+'.jpg',s[en?2:1]]),i)}
$('full').onclick=e=>{e.preventDefault();headset(slide)};
$('bigStop').onclick=e=>{e.preventDefault();stopIndex===2?lightbox([['hall.jpg',$('credit').textContent]],0):headset(stops[stopIndex][6])};
for(const [i,id] of ['oldPhoto','newPhoto'].entries())$(id).onclick=()=>lightbox([$('past'),$('present')].map(img=>[img.src,img.alt]),i);
$('dismiss').onclick=()=>$('viewer').close();
$('rightPhoto').onclick=()=>lightbox(album,photoIndex+1);
$('leftPhoto').onclick=()=>lightbox(album,photoIndex-1);
$('viewer').onkeydown=e=>{if(e.key==='ArrowLeft')$('leftPhoto').click();if(e.key==='ArrowRight')$('rightPhoto').click()};
function swipe(el,change){
 let x,y;
 el.addEventListener('touchstart',e=>{x=e.touches.length===1?e.touches[0].clientX:null;y=e.touches[0].clientY},{passive:true});
 el.addEventListener('touchend',e=>{
  const t=e.changedTouches[0],dx=t.clientX-x;
  if(x!==null&&Math.abs(dx)>45&&Math.abs(dx)>Math.abs(t.clientY-y)*1.4)change(dx<0?1:-1);
  x=null;
 });
}
swipe($('large'),step=>lightbox(album,photoIndex+step));
swipe($('shot'),step=>showSlide(slide+step));

// Orthographic mesh viewer. A depth buffer keeps windows and floors properly occluded
// even on mobile browsers without GPU acceleration.
const canvas=$('building'),ctx=canvas.getContext('2d');
let models,era=1,yaw=-.44,pitch=.32,zoom=1,separated=false,gap=0,frame=0;
const clamp=(v,a,b)=>Math.max(a,Math.min(b,v));
function decode([vertices,indices]){
 const bytes=s=>Uint8Array.from(atob(s),c=>c.charCodeAt(0));
 const raw=bytes(vertices),v=new DataView(raw.buffer),count=raw.length/12;
 const positions=new Float32Array(count*4),projected=new Float32Array(count*3),colors=new Uint32Array(count);
 const palette=[[49,79,95],[242,228,195],[180,169,152],[234,223,201],[181,89,47]];
 for(let n=0;n<count;n++){
  const j=n*12;
  for(let k=0;k<3;k++)positions[n*4+k]=v.getInt16(j+2*k,true)/50000;
  positions[n*4+3]=raw[j+9];
  const light=.76+(-.26*v.getInt8(j+6)+.36*v.getInt8(j+7)-.19*v.getInt8(j+8))/126;
  const [r,g,b]=palette[raw[j+10]].map(x=>clamp(Math.round(x*light),0,255));
  colors[n]=(255<<24)|(b<<16)|(g<<8)|r;
 }
 return {positions,projected,colors,triangles:new Uint16Array(bytes(indices).buffer)};
}
let buffer,zbuffer,pixels;
function draw(){
 frame=0;if(!models)return;
 const target=separated ? .031 : 0;
 gap=matchMedia('(prefers-reduced-motion: reduce)').matches||Math.abs(target-gap)<.00025?target:gap+(target-gap)*.22;
 if(gap!==target)schedule();
 const ratio=Math.min(fingers.size ? 1 : 2, (fingers.size ? 1180 : 2048)/canvas.clientWidth);
 const w=Math.round(canvas.clientWidth*ratio),h=Math.round(canvas.clientHeight*ratio);
 if(!w||!h)return;
 if(w!==canvas.width||h!==canvas.height||!buffer){
  canvas.width=w;canvas.height=h;buffer=ctx.createImageData(w,h);
  pixels=new Uint32Array(buffer.data.buffer);zbuffer=new Float32Array(w*h);
 }
 pixels.fill(0);zbuffer.fill(Infinity);
 const {positions:p,projected:q,colors,triangles:t}=models[era];
 const levels=era?5:2,levelHeight=(era ? .04 : .048)+gap;
 const center=levels*levelHeight*.5+.009;
 const scale=Math.min(w*1.42,h*.71/(center*2+.18))*zoom;
 const a=Math.cos(yaw),b=Math.sin(yaw),c=Math.cos(pitch),d=Math.sin(pitch);
 for(let i=0,j=0;i<p.length;i+=4,j+=3){
  const x=p[i],y=p[i+1]+p[i+3]*levelHeight-center,z=p[i+2],depth=x*b+z*a;
  q[j]=(x*a-z*b)*scale+w*.5;q[j+1]=h*.46-(y*c+depth*d)*scale;q[j+2]=depth*c-y*d;
 }
 for(let f=0;f<t.length;f+=3){
  const i=t[f]*3,j=t[f+1]*3,k=t[f+2]*3;
  const x=q[i],y=q[i+1],u=q[j],v=q[j+1],r=q[k],s=q[k+1];
  const dx=u-x,dy=v-y,ex=r-x,ey=s-y,det=dx*ey-dy*ex;
  if(Math.abs(det)<.01)continue;
  const left=Math.max(0,Math.ceil(Math.min(x,u,r))),right=Math.min(w-1,Math.floor(Math.max(x,u,r)));
  const top=Math.max(0,Math.ceil(Math.min(y,v,s))),bottom=Math.min(h-1,Math.floor(Math.max(y,v,s)));
  const z=q[i+2],dz=q[j+2]-z,ez=q[k+2]-z,color=colors[t[f]];
  for(let py=top;py<=bottom;py++){
   for(let px=left;px<=right;px++){
    const l=((px-x)*ey-(py-y)*ex)/det,m=((py-y)*dx-(px-x)*dy)/det;
    if(l<-.00001||m<-.00001||l+m>1.00001)continue;
    const ix=py*w+px,depth=z+dz*l+ez*m;
    if(depth<zbuffer[ix]){pixels[ix]=color;zbuffer[ix]=depth}
   }
  }
 }
 ctx.putImageData(buffer,0,0);
 ctx.save();ctx.globalCompositeOperation='destination-over';
 ctx.translate(w/2,h*.46+center*scale*c);ctx.scale(scale,scale);
 ctx.transform(a,-b*d,-b,-a*d,0,0);
 for(let n=0;n<14;n++){ctx.fillStyle='rgba(20,45,28,0.023)';ctx.fillRect(-.278-n*.002,-.078-n*.002,.56+n*.004,.145+n*.004)}
 ctx.restore();
}
function schedule(){if(!frame)frame=requestAnimationFrame(draw)}
function modelUI(){
 $('old3').setAttribute('aria-pressed',String(!era));$('new3').setAttribute('aria-pressed',String(!!era));
 $('explode').textContent=separated?pick('合拢楼层','Reassemble'):pick('拆分楼层','Split floors');
 $('building').ariaLabel=pick('前工院模型，方向键旋转，加减键缩放','Engineering Building. Arrow keys to rotate, plus and minus to zoom');
 for(const [id,zh,eng] of [['dismiss','关闭','Close'],['closeCard','关闭','Close'],['plus','放大','Zoom in'],['minus','缩小','Zoom out'],['leftPhoto','上一张','Previous image'],['rightPhoto','下一张','Next image']])$(id).ariaLabel=pick(zh,eng);
 schedule();
}
function adjust(x,y,k=1){yaw+=x;pitch=clamp(pitch+y,-.12,1.4);zoom=clamp(zoom*k,.55,2.6);schedule()}
$('old3').onclick=()=>{era=0;modelUI()};$('new3').onclick=()=>{era=1;modelUI()};
$('explode').onclick=()=>{separated=!separated;modelUI()};
$('home3').onclick=()=>{yaw=-.44;pitch=.32;zoom=1;separated=false;modelUI()};
$('minus').onclick=()=>adjust(0,0,1/1.2);$('plus').onclick=()=>adjust(0,0,1.2);
const fingers=new Map();
function distance(){const [a,b]=fingers.values();return Math.hypot(a.x-b.x,a.y-b.y)}
canvas.onpointerdown=e=>{canvas.setPointerCapture(e.pointerId);fingers.set(e.pointerId,e)};
canvas.onpointermove=e=>{
 const last=fingers.get(e.pointerId);if(!last)return;
 const old=fingers.size===2?distance():0;fingers.set(e.pointerId,e);
 if(old>0)adjust(0,0,distance()/old);else if(fingers.size===1)adjust((e.x-last.x)*.009,(e.y-last.y)*.007);
};
canvas.onlostpointercapture=canvas.onpointercancel=canvas.onpointerup=e=>{fingers.delete(e.pointerId);schedule()};
canvas.onkeydown=e=>{
 const a={ArrowLeft:[-.13,0],ArrowRight:[.13,0],ArrowUp:[0,.08],ArrowDown:[0,-.08],'+':[0,0,1.15],'=':[0,0,1.15],'-':[0,0,.87]}[e.key];
 if(a){e.preventDefault();adjust(...a)}
};
new ResizeObserver(schedule).observe(canvas);
const io=new IntersectionObserver(entries=>{
 if(!entries.some(e=>e.isIntersecting))return;
 io.disconnect();
 const script=document.createElement('script');script.src='qian.js';
 $('modelNote').textContent=pick('正在载入模型…','Loading model…');
 script.onload=()=>{models=window.qianData.map(decode);delete window.qianData;$('modelNote').textContent='';schedule()};
 script.onerror=()=>{$('modelNote').textContent=pick('未能载入模型，请刷新页面','Could not load model. Please reload.')};
 document.head.append(script);
},{rootMargin:'700px'});
io.observe(canvas);
render();
