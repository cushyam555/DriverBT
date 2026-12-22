const {JSDOM}=require('jsdom'),assert=require('node:assert/strict'),fs=require('node:fs')
let on,cmd
const html=fs.readFileSync('index.html','utf8').replace('/*JS*/',()=>fs.readFileSync('app.js','utf8'))
const dom=new JSDOM(html,{runScripts:'dangerously',beforeParse(w){
 w.scrollTo=()=>{}
 w.chrome={webview:{postMessage(x){cmd=x},addEventListener(k,f){on=f}}}
}})
const d=dom.window.document,click=s=>d.querySelector(s).click()
assert.equal(cmd,'init')
const data={dark:true,busy:false,Drivers:[{Name:'<img>',State:'ขาดหาย'}],Updates:[{Name:'Wi-Fi',Safe:true,Id:'a'},{Name:'Firmware',Safe:false,Id:'b'}],Specs:[],links:['DriverBT'],ignored:[],history:[]}
on({data})
click('[data-do=all]')
assert.equal(cmd,'all')
click('[data-page="1"]')
click('input')
click('[data-do=selected]')
assert.equal(cmd,'selected:a')
assert(d.querySelectorAll('input')[1].disabled)
for(let i=0;i<6;i++){
 click('[data-page="'+i+'"]')
 assert(d.querySelector('article'))
 assert(!d.querySelector('img'))
}
on({data:{...data,dark:false,busy:true}})
assert(d.body.classList.contains('light'))
assert(!d.querySelector('#theme').disabled)
click('#theme')
assert.equal(cmd,'theme')
on({data:{theme:true}})
assert(!d.body.classList.contains('light'))
on({data:{...data,Host:'TEST-PC',Cpu:'Test CPU',Scanned:true}})
click('[data-page="0"]')
assert(d.body.textContent.includes('TEST-PC'))
assert(!d.querySelector('#theme').disabled)
click('#theme')
on({data:{theme:false}})
assert(d.body.classList.contains('light'))
console.log('UI and theme regression passed')
