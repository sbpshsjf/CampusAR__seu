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
 showSlide(slide);selectStop(stopIndex);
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
render();
