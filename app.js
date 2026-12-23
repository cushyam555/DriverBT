const $=s=>document.querySelector(s), send=x=>chrome.webview.postMessage(x)
const esc=x=>String(x??'').replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;')
const pages=['หน้าหลัก','ไดรเวอร์','ข้อมูลเครื่อง','สำรองและกู้คืน','ประวัติ','ตั้งค่า']
const icons=['M3 10L12 3L21 10V21H15V14H9V21H3Z','M2 7L12 2L22 7L12 12Z M2 12L12 17L22 12 M2 17L12 22L22 17','M2 4H22V17H2Z M12 17V21 M7 21H17','M4 7A9 9 0 1 1 3 15 M4 2V8H10 M12 7V13L15 15','M12 2A10 10 0 1 1 11.99 2 M12 6V12L16 15','M3 6H8M12 6H21 M8 3V9H12V3Z M3 17H14 M18 17H21 M14 14V20H18V14Z']
let page=0,s
const btn=(cmd,label,cls='')=>`<button data-do="${esc(cmd)}" class="${cls}">${esc(label)}</button>`
const card=(title,html)=>`<article><h2>${title}</h2>${html}</article>`
const lines=arr=>arr.map(v=>`<div class="line">${esc(v)}</div>`).join('')||'ยังไม่มีข้อมูล'
function theme(dark){
 document.body.classList.toggle('light',!dark)
 $('#theme').textContent=dark?'☀':'☾'
 $('#theme').title=dark?'ใช้ธีมสว่าง':'ใช้ธีมมืด'
}
const chosen=new Set()
function pick(u){
 if(!u)return ''
 const disabled=!u.Safe||s.ignored.includes(u.Id)
 return `<input type="checkbox" aria-label="เลือก ${esc(u.Name)}" value="${esc(u.Id)}" ${disabled?'disabled':chosen.has(u.Id)?'checked':''}>`
}
function explain(u){
 if(!u)return ''
 if(s.ignored.includes(u.Id))return 'ยกเว้นแล้ว · กดเพื่อเลิกยกเว้น'
 return u.Reason || (u.Safe?'':'ตรวจสอบผ่านผู้ผลิต')
}
function selectedButton(){
 return s.Updates.some(u=>u.Safe&&!s.ignored.includes(u.Id))?btn('selected','ติดตั้งที่เลือก','primary'):''
}
document.addEventListener('change',e=>{
 if(e.target.type==='checkbox'){
  if(e.target.checked)chosen.add(e.target.value)
  else chosen.delete(e.target.value)
 }
})
let ticker
function showStatus(text,working){
 clearInterval(ticker)
 const node=$('#status')
 node.textContent=text||''
 if(!working)return
 const start=Date.now(),clock=document.createElement('span')
 node.append(clock)
 ticker=setInterval(()=>clock.textContent=' · '+Math.floor((Date.now()-start)/1000)+' วินาที',1000)
 if(text?.startsWith('กำลังดาวน์โหลดจาก ')){
  const stop=document.createElement('button')
  stop.dataset.do='cancelSearch'
  stop.textContent='หยุดดาวน์โหลด'
  node.append(stop)
 }
}
function toolsRow(){
 return '<div class="row">'+btn('report','รายงานข้อผิดพลาด','primary')+btn('folder','เลือกโฟลเดอร์ INF')+(s.local?btn('clearFolder','นำโฟลเดอร์ออก'):'')+(s.PackUrl?btn('pack','ดาวน์โหลดชุดไดรเวอร์ตามรุ่น','primary'):'')+'</div>'
}
function home(){
 const missing=s.Drivers.filter(d=>d.State==='ขาดหาย')
 const rows=s.Updates.map(u=>[u.Name,'—',s.ignored.includes(u.Id)?'ยกเว้น':'รหัสตรงกัน',u.Hardware,u])
 for(const d of missing)rows.push([d.Name,'—','ขาดหาย',d.Hardware?.[0]||d.Id])
 const stats=[['CPU',s.Cpu],['RAM',s.Ram],['GPU',s.Gpu]]
 return `<article class="pc"><div class="row"><svg viewBox="0 0 24 24"><path d="${icons[2]}"/></svg>
 <div><h1>${esc(s.Host||'ข้อมูลเครื่อง')}</h1><p>${esc(s.OS)}</p></div><button class="primary" data-page="2">ดูข้อมูลเครื่อง ›</button></div>
 <div class="specs">${stats.map(([k,v])=>`<div><p>${k}</p><strong>${esc(v||'—')}</strong></div>`).join('')}</div></article>
 <article><div class="row actions"><div><h2>ไดรเวอร์</h2><p>${s.Scanned?'พบ '+s.Updates.length+' แพ็กเกจ':'ยังไม่ได้สแกน'}　·　ขาดหาย ${missing.length} รายการ</p></div>
 ${btn('scan',s.Scanned?'สแกนอีกครั้ง':'สแกนอย่างเดียว')}${btn('all',s.Scanned?'ติดตั้งจากคลังออนไลน์':'สแกนและติดตั้ง','primary')}</div>
 ${toolsRow()}<div class="row">${selectedButton()}</div>
 <div class="grid labels"><span>อุปกรณ์</span><span>เวอร์ชันปัจจุบัน</span><span>สถานะ</span></div>
 ${rows.map(([name,version,state,info,u])=>`<details><summary class="grid"><span class="device">${pick(u)}<svg viewBox="0 0 24 24"><path d="${icons[u?.Kind==='Display'?2:1]}"/></svg><span>${esc(name)}<small>${esc(u?explain(u):info)}</small></span></span><span>${esc(version||'—')}</span><span><i class="${u?'warn':'bad'}">●</i> ${state}</span><span>›</span></summary><p>${esc(info)}</p>${u?btn('ignore:'+u.Id,s.ignored.includes(u.Id)?'เลิกยกเว้น':'ยกเว้น'):'<button data-page="2">ดูข้อมูลเครื่อง</button>'}</details>`).join('')}
 ${!rows.length?`<p>${s.Scanned?'ไม่พบแพ็กเกจที่ตรงกับอุปกรณ์ที่ขาด':'สแกนเพื่อค้นหาไดรเวอร์ที่ขาด'}</p>`:''}
 <button class="primary" data-page="1">ดูไดรเวอร์ทั้งหมด ›</button></article>`
}
for(const [i,edge] of ['w','e','n','nw','ne','s','sw','se'].entries()){
 const h=document.createElement('div')
 h.className='edge '+edge
 h.style.cursor=edge+'-resize'
 h.onmousedown=e=>{if(!e.button)send('win:'+(10+i))}
 document.body.append(h)
}
$('header').onmousedown=e=>{if(!e.button&&e.target===$('header'))send('win:2')}
$('header').ondblclick=e=>{if(e.target===$('header'))send('win:max')}
function draw(){
 theme(s.dark)
 document.body.classList.toggle('busy',s.busy)
 showStatus(s.message==='พร้อมสแกน'?'':s.message,s.busy)
 $('nav').innerHTML=pages.map((p,i)=>`<button title="${p}" data-page="${i}" class="${page===i?'active':''}"><svg viewBox="0 0 24 24"><path d="${icons[i]}"/></svg><span>${p}</span></button>`).join('')
 const total=s.Drivers.length
 const scanned=s.Scanned
 const updates=()=>card('ผลการจับคู่ไดรเวอร์',`<p>ตรวจรหัสอุปกรณ์ที่ขาดไดรเวอร์ในคลัง Intel และโฟลเดอร์ INF ที่เลือก · Windows จะตรวจความเข้ากันได้อีกครั้ง</p><div class="row">${btn('scan','สแกนอย่างเดียว')}${selectedButton()}</div>`+
 (s.Updates.map(u=>{
 const skip=s.ignored.includes(u.Id)
 return `<div class="line"><label>${pick(u)} ${esc(u.Name)}</label>
 <p>${esc(u.Kind)} · ${esc(u.Date)} · ${esc(u.Hardware)}</p><div class="row"><span class="warn">${esc(explain(u)||'พร้อมอัปเดต')}</span>${btn('ignore:'+u.Id,skip?'เลิกยกเว้น':'ยกเว้น')}</div></div>`
 }).join('')||(scanned?'ไม่มีรายการในผลล่าสุด':'ยังไม่มีผลสแกน')))
 const views=[
 home,
 ()=>toolsRow()+updates()+card('อุปกรณ์ทั้งหมด · '+total,'<input type="search" placeholder="ค้นหาชื่ออุปกรณ์หรือรหัส">'+[...s.Drivers].sort((a,b)=>Number(a.State==='ปกติ')-Number(b.State==='ปกติ')).map(d=>`<details><summary><i class="${d.State==='ปกติ'?'good':'bad'}">${esc(d.State)}</i><span>${esc(d.Name)} ${d.State==='ขาดหาย'?esc(d.Id?.split('&').find(x=>x.startsWith('DEV_'))):''}</span></summary>${esc(d.Vendor)} · รุ่น ${esc(d.Version)}<p>${esc(d.Id)}</p></details>`).join('')),
 ()=>card('รายละเอียดเครื่อง',lines(s.Specs)),
 ()=>card('สำรองและกู้คืน','<p>เก็บแพ็กเกจไดรเวอร์ภายนอกใน %LOCALAPPDATA%\\DriverBT\\Backups เลือกไฟล์ INF ที่ไว้ใจได้เพื่อให้ Windows พิจารณาติดตั้ง การกู้คืนอาจไม่เปลี่ยนรุ่นที่ใช้อยู่</p><div class="row">'+btn('backup','สำรองตอนนี้','primary')+btn('restore','กู้คืนจาก INF')+'</div>'),
 ()=>card('ประวัติ 300 เหตุการณ์ล่าสุด',btn('report','รายงานข้อผิดพลาด')+'　'+btn('export','ส่งออกข้อมูลเต็ม (มีข้อมูลส่วนตัว)')+lines(s.history)),
 ()=>card('DriverBT 1.3.0','<div class="row">'+btn('check','ตรวจสอบรุ่นใหม่')+btn('link:DriverBT','ดาวน์โหลด DriverBT')+'</div>')+card('ใช้ไฟล์จากผู้ผลิต','<p>เลือกไฟล์ Intel SetupChipset 10.1.20658.8883 หรือ Dell YV36W เท่านั้น โปรแกรมตรวจ SHA-256 และไม่เรียกใช้ EXE</p>'+btn('import','เลือกไฟล์แพ็กเกจที่ดาวน์โหลดไว้','primary'))+card('ค้นหาด้วยตนเองจากเว็บไซต์ทางการ','<div class="row">'+s.links.slice(0,-1).map(k=>btn('link:'+k,k)).join('')+'</div>')+card('รายการยกเว้น',s.ignored.map(id=>btn('ignore:'+id,'เลิกยกเว้น '+id)).join('')||'ไม่มี')
 ]
 $('section').innerHTML=views[page]()
 document.querySelectorAll('section button[data-do],input').forEach(el=>{if(s.busy)el.disabled=true})
}
document.onclick=e=>{
 const b=e.target.closest('button')
 if(!b)return

 if(b.dataset.page){page=+b.dataset.page;draw();$('main').scrollTop=0;return}
 let cmd=b.dataset.do
 if(cmd==='scan')chosen.clear()
 if(cmd==='selected'){
 const ids=[...document.querySelectorAll('input:checked')].map(el=>el.value)
 if(!ids.length){$('#status').textContent='กรุณาเลือกรายการก่อน';return}
 cmd+=':'+ids.join(',')
 }
 send(cmd)
}
document.oninput=e=>{if(e.target.type==='search')document.querySelectorAll('details').forEach(d=>d.hidden=!d.textContent.toLowerCase().includes(e.target.value.toLowerCase()))}
let initialColor,changes=0
chrome.webview.addEventListener('message',({data})=>{
 if(data.testTheme){
  if(!$('h1') || !$('h1').textContent.includes(s.Host))return
  initialColor=getComputedStyle(document.body).backgroundColor
  $('#theme').click()
  return
 }
 if('theme' in data){
  if(s)s.dark=data.theme
  theme(data.theme)
  if(initialColor){
   const same=getComputedStyle(document.body).backgroundColor===initialColor
   if(++changes===1 && !same)$('#theme').click()
   else if(changes===2 && same)send('verified')
  }
  return
 }
 if(data.progress){s.message=data.progress;showStatus(data.progress,true);return}
 s=data
 for(const id of chosen)if(!s.Updates.some(u=>u.Id===id&&u.Safe&&!s.ignored.includes(id)))chosen.delete(id)
 draw()
})
send('init')
