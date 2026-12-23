"""Build offline model-to-vendor links from official catalog snapshots (XML paths in argv)."""
import xml.etree.ElementTree as ET,sys,collections,urllib.parse,re
rows={}
def add(v,k,os,date,url):
    if not k or not url or os not in ('10','11'):return
    if urllib.parse.urlparse(url).netloc not in ['download.lenovo.com','ftp.hp.com','downloads.dell.com']:return
    if not url.startswith('https://') or not url.lower().endswith(('.cab','.exe','.zip')):return
    key=(v,k.strip().upper(),os)
    rows[key]=max(rows.get(key,('','')),(date,url))
def read(path):
    root=ET.parse(path).getroot()
    for el in root.iter():el.tag=el.tag.split('}')[-1]
    return root
for m in read(sys.argv[1]).iter('Model'):
    for p in m.findall('SCCM'):
        for t in m.findall('Types/Type'):add('Lenovo',t.text,p.get('os','').replace('win',''),p.get('date',''),p.text)
hp=read(sys.argv[2])
packs={p.findtext('Id'):p.findtext('Url') for p in hp.iter('SoftPaq')}
for m in hp.iter('ProductOSDriverPack'):
    os=re.match(r'Windows (1[01]) 64-bit',m.findtext('OSName',''))
    if os:
        for k in m.findtext('SystemId','').split(','):add('HP',k,os[1],m.findtext('SoftPaqId','').zfill(12),packs.get(m.findtext('SoftPaqId')))
for p in read(sys.argv[3]).iter('DriverPackage'):
    for o in p.findall('.//OperatingSystem'):
        if o.get('osArch')!='x64':continue
        for m in p.findall('.//Model'):
            add('Dell',m.get('name'),o.get('osCode','').replace('Windows',''),p.get('dateTime',''),'https://downloads.dell.com/'+p.get('path',''))
print(collections.Counter(k[0] for k in rows))
with open('models.tsv','w') as f:
    for key,(_,url) in sorted(rows.items()):print(*key,url,sep='\t',file=f)
