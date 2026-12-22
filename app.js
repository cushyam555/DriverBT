const $=s=>document.querySelector(s), send=x=>chrome.webview.postMessage(x)
const esc=x=>String(x??'').replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;')
const pages=['หน้าหลัก','ไดรเวอร์','ข้อมูลเครื่อง','สำรองและกู้คืน','ประวัติ','ตั้งค่า']
const icons=['M3 10L12 3L21 10V21H15V14H9V21H3Z','M2 7L12 2L22 7L12 12Z M2 12L12 17L22 12 M2 17L12 22L22 17','M2 4H22V17H2Z M12 17V21 M7 21H17','M4 7A9 9 0 1 1 3 15 M4 2V8H10 M12 7V13L15 15','M12 2A10 10 0 1 1 11.99 2 M12 6V12L16 15','M3 6H8M12 6H21 M8 3V9H12V3Z M3 17H14 M18 17H21 M14 14V20H18V14Z']
let page=0,s,scanned=false
const btn=(cmd,label,cls='')=>`<button data-do="${esc(cmd)}" class="${cls}">${esc(label)}</button>`
const card=(title,html)=>`<article><h2>${title}</h2>${html}</article>`
const lines=arr=>arr.map(v=>`<div class="line">${esc(v)}</div>`).join('')||'ยังไม่มีข้อมูล'
function draw(){
 document.body.classList.toggle('light',!s.dark)
 document.body.classList.toggle('busy',s.busy)
 $('h1').textContent=pages[page]
 $('#theme').textContent=s.dark?'☀  ธีมสว่าง':'☾  ธีมมืด'
 $('#status').textContent=s.message
 $('nav').innerHTML=pages.map((p,i)=>`<button title="${p}" data-page="${i}" class="${page===i?'active':''}"><svg viewBox="0 0 24 24"><path d="${icons[i]}"/></svg><span>${p}</span></button>`).join('')
 const ok=s.Drivers.filter(d=>d.State==='ปกติ').length,total=s.Drivers.length,missing=s.Drivers.filter(d=>d.State==='ขาดหาย').length
 const pct=total?Math.round(ok*100/total):0
 const updates=()=>card('ผลการสแกน · Windows Update',`<p>อัปเดตเฉพาะรายการที่รองรับและไม่ได้ยกเว้น ระบบจะสำรองก่อนติดตั้ง</p><div class="row">${btn('scan','สแกนอย่างเดียว')}${btn('selected','ติดตั้งที่เลือก')}</div>`+
 (s.Updates.map(u=>{
 const skip=s.ignored.includes(u.Id)
 return `<div class="line"><label><input type="checkbox" value="${esc(u.Id)}" ${skip||!u.Safe?'disabled':''}> ${esc(u.Name)}</label>
 <p>${esc(u.Kind)} · ${esc(u.Date)} · ${esc(u.Hardware)}</p><div class="row"><span class="warn">${skip?'ยกเว้นแล้ว':u.Safe?'พร้อมอัปเดต':'ตรวจสอบด้วยตนเอง'}</span>${btn('ignore:'+u.Id,skip?'เลิกยกเว้น':'ยกเว้น')}</div></div>`
 }).join('')||(scanned?'ไม่มีรายการในผลล่าสุด':'ยังไม่มีผลสแกน')))
 const views=[
 ()=>`<article class="hero"><div class="ring" style="--p:${pct}%"><span>${total?pct+'%':'—'}<em>อุปกรณ์ปกติ</em></span></div><div><h3>${scanned?'พบ '+s.Updates.length+' แพ็กเกจ':'ตรวจสอบไดรเวอร์'}</h3>${btn('all','สแกนและอัปเดตทั้งหมด','primary')}</div></article>
 <div class="stats"><div><span class="good">${ok}</span>อุปกรณ์ปกติ</div><div><span class="warn">${scanned?s.Updates.length:'—'}</span>อัปเดต</div><div><span class="bad">${missing}</span>ขาดไดรเวอร์</div></div>`+updates(),
 ()=>updates()+card('อุปกรณ์ทั้งหมด · '+total,'<input type="search" placeholder="ค้นหาชื่ออุปกรณ์หรือรหัส">'+[...s.Drivers].sort((a,b)=>Number(a.State==='ปกติ')-Number(b.State==='ปกติ')).map(d=>`<details><summary><i class="${d.State==='ปกติ'?'good':'bad'}">${esc(d.State)}</i><span>${esc(d.Name)}</span></summary>${esc(d.Vendor)} · รุ่น ${esc(d.Version)}<p>${esc(d.Id)}</p></details>`).join('')),
 ()=>card('รายละเอียดเครื่อง',lines(s.Specs)),
 ()=>card('สำรองและกู้คืน','<p>เก็บแพ็กเกจไดรเวอร์ภายนอกใน %LOCALAPPDATA%\\DriverBT\\Backups เลือกไฟล์ INF ที่ไว้ใจได้เพื่อให้ Windows พิจารณาติดตั้ง การกู้คืนอาจไม่เปลี่ยนรุ่นที่ใช้อยู่</p><div class="row">'+btn('backup','สำรองตอนนี้','primary')+btn('restore','กู้คืนจาก INF')+'</div>'),
 ()=>card('ประวัติ 300 เหตุการณ์ล่าสุด',btn('export','ส่งออกรายงาน JSON')+lines(s.history)),
 ()=>card('DriverBT 1.0.0','<div class="row">'+btn('check','ตรวจสอบรุ่นใหม่')+btn('link:DriverBT','ดาวน์โหลด DriverBT')+'</div>')+card('ค้นหาด้วยตนเองจากเว็บไซต์ทางการ','<div class="row">'+s.links.slice(0,-1).map(k=>btn('link:'+k,k)).join('')+'</div>')+card('รายการยกเว้น',s.ignored.map(id=>btn('ignore:'+id,'เลิกยกเว้น '+id)).join('')||'ไม่มี')
 ]
 $('section').innerHTML=views[page]()
 document.querySelectorAll('button[data-do],input').forEach(el=>{if(s.busy)el.disabled=true})
}
document.onclick=e=>{
 const b=e.target.closest('button')
 if(!b)return
 if(b.id==='collapse')return document.body.classList.toggle('compact')
 if(b.dataset.page){page=+b.dataset.page;draw();window.scrollTo(0,0);return}
 let cmd=b.dataset.do
 if(cmd==='selected'){
 const ids=[...document.querySelectorAll('input:checked')].map(el=>el.value)
 if(!ids.length){$('#status').textContent='กรุณาเลือกรายการก่อน';return}
 cmd+=':'+ids.join(',')
 }
 send(cmd)
}
document.oninput=e=>{if(e.target.type==='search')document.querySelectorAll('details').forEach(d=>d.hidden=!d.textContent.toLowerCase().includes(e.target.value.toLowerCase()))}
chrome.webview.addEventListener('message',({data})=>{
 if(data.progress){$('#status').textContent=data.progress;if(data.progress.startsWith('พบข้อเสนอ'))scanned=true;return}
 s=data;draw()
})
send('init')
