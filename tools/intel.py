"""Index the signed Intel package by its pinned file digest. Only metadata is saved."""
import sys,json,re,zlib,struct,hashlib
x=open(sys.argv[1],'rb').read()
assert hashlib.sha256(x).hexdigest()=='f20b9f97e9a81e613d4d529aad5d3948f5e449998cd118c6def4037ca6536446'
files={}
for m in re.finditer(b'PK\x03\x04',x):
 i=m.start()
 meth,=struct.unpack_from('<H',x,i+8)
 size,length,n,k=struct.unpack_from('<IIHH',x,i+18)
 name=x[i+30:i+30+n].decode('ascii','ignore').lower()
 if not name.startswith('drivers\\') or not name.endswith(('.inf','.cat')) or meth!=8:continue
 off=i+30+n+k
 data=zlib.decompress(x[off:off+size],-15)
 assert len(data)==length
 files[name]=(dict(Name=name.split('\\')[-1],Offset=off,Size=size,Length=length),data)
index=[]
for name,(entry,data) in files.items():
 if not name.endswith('.inf'):continue
 text=data.decode('latin1').replace('\0','')
 if not re.search(r'(?im)^class\s*=\s*system\s*$',text):continue
 cat=re.search(r'(?im)^catalogfile\s*=\s*(\S+)',text)
 if not cat:continue
 path=name.rsplit('\\',1)[0]+'\\'+cat[1].lower()
 ids=sorted(set(re.findall(r'(?i)PCI\\VEN_8086&DEV_[0-9A-F]{4}',text.upper())))
 if path in files and ids:index.append(dict(Inf=entry,Cat=files[path][0],Ids=ids))
print(len(index),len({i for e in index for i in e['Ids']}))
json.dump(index,open('intel.json','w'),indent=1)
