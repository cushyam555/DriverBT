using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Management;

record Driver(string Id,string Name,string Version,string Vendor,string State,string[] Hardware);
record Candidate(string Id,string Name,string Kind,string Hardware,string Date,bool Safe,bool Auto,string Reason);
class Engine(Action<string> status,string root,Func<string,string,bool> consent)
{
    public string Host => Environment.MachineName;
    public string OS="",Cpu="",Ram="",Gpu="";
    public bool Scanned;
    public List<Driver> Drivers = [];
    public List<Candidate> Updates = [];
    public List<string> Specs = [];
    public string BackupRoot => Path.Combine(root,"Backups");
    static IEnumerable<ManagementObject> Query(string wql)
    {
        using var q=new ManagementObjectSearcher(wql);
        using var results=q.Get();
        foreach(ManagementObject item in results) using(item) yield return item;
    }
    public virtual void Inventory()
    {
        status("กำลังอ่านข้อมูลอุปกรณ์");
        OS=Query("SELECT Caption FROM Win32_OperatingSystem").Select(x=>$"{x["Caption"]}").FirstOrDefault()?.Replace("Microsoft ","")+" · 64-bit";
        Specs=[Host,OS];
        Cpu=Ram=Gpu="";

        foreach(var (table,column) in new[]{("ComputerSystem","Model"),("Processor","Name"),("VideoController","Name"),("BaseBoard","Product"),("DiskDrive","Model")})
            foreach(var x in Query($"SELECT * FROM Win32_{table}")){
                Specs.Add($"{x[column]}");
                switch(table){
                    case "BaseBoard":BoardMaker=$"{x["Manufacturer"]}";Board=$"{x[column]}";break;
                    case "ComputerSystem":
                        Manufacturer=$"{x["Manufacturer"]}";Model=$"{x[column]}";
                        Ram=$"{Convert.ToDouble(x["TotalPhysicalMemory"])/1073741824:0.#} GB";
                        Specs.Add("RAM "+Ram);break;
                    case "Processor": Cpu=$"{x[column]}".Trim();break;
                    case "VideoController": Gpu=Gpu.Length==0?$"{x[column]}":Gpu+" / "+x[column];break;
                }
            }
        using(var stream=typeof(Engine).Assembly.GetManifestResourceStream("DriverBT.models.tsv")){
            if(stream!=null)PackUrl=Lookup(new StreamReader(stream).ReadToEnd(),Manufacturer,Model,Board,Environment.OSVersion.Version.Build);
        }
        var installed=new Dictionary<string,(string version,string vendor)>(StringComparer.OrdinalIgnoreCase);
        foreach(var x in Query("SELECT DeviceID,DriverVersion,DriverProviderName FROM Win32_PnPSignedDriver"))
            installed[$"{x["DeviceID"]}"]=($"{x["DriverVersion"]}",$"{x["DriverProviderName"]}");
        Drivers=[];
        foreach(var x in Query("SELECT Name,DeviceID,HardwareID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE Present=True")){
            string id=$"{x["DeviceID"]}", code=$"{x["ConfigManagerErrorCode"]}";
            installed.TryGetValue(id,out var v);
            Drivers.Add(new(id,x["Name"]?.ToString()??id,v.version??"—",v.vendor??"—",code switch{"28"=>"ขาดหาย","0"=>"ปกติ",_=>"รหัส "+code},x["HardwareID"] as string[]??[]));
        }
    }
    internal const string Source="https://downloads.dell.com/FOLDER03386929M/3/Chipset_Driver_YV36W_WN32_10.1.2.10_A01.EXE";
    const string Package="Dell-YV36W-Broadwell-DE";
    static void Verify(byte[] data,string digest){
        if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))!=digest.ToUpperInvariant())
            throw new InvalidDataException("SHA-256 ไม่ตรงกับแพ็กเกจที่ตรวจสอบไว้ หยุดติดตั้ง");
    }
    // Only this exact Dell archive has these ZIP and cabinet offsets. Never run a vendor executable.
    internal static string Extract(byte[] data,string dir){
        Verify(data,"8f56cb9901de89ea0a73d9ae21a391144b55529b13bfbf93203921405f92ca2d");
        using var zipEntry=new MemoryStream(data,8975816+30+16+153,2873811);
        using var inflater=new System.IO.Compression.DeflateStream(zipEntry,System.IO.Compression.CompressionMode.Decompress);
        byte[] setup=new byte[3077072];
        inflater.ReadExactly(setup);
        Verify(setup,"6f8e6fdbd2c1548a48afa9d25565a5ab6d6e36e9b981ea92b40e8bee5d958ecd");
        void Expand(byte[] cab,string name){
            string file=Path.Combine(dir,name+".cab");
            File.WriteAllBytes(file,cab);
            if(Execute("expand.exe",file,"-F:*",dir)!=0)throw new InvalidDataException("แตกไฟล์ "+name+" ไม่สำเร็จ");
        }
        Expand(setup.AsSpan(1953920,1112628).ToArray(),"bundle");
        var msi=File.ReadAllBytes(Path.Combine(dir,"a1"));
        Expand(msi.AsSpan(606208,239319).ToArray(),"drivers");
        string inf=Directory.GetFiles(dir,"broadwell-deSystem.inf",SearchOption.AllDirectories).Single();
        Verify(File.ReadAllBytes(inf),"1e529792c10aa82cd6e09f40c007f832245e299f357359718b040dbc6f838ec7");
        Verify(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(inf),"broadwell-de.cat")),"bc1801b40fc652b1c04c24b7d8f00d90f7f8709a39d1a55e46b709bd88ae8bda");
        return inf;
    }
    public string Manufacturer="",Model="",Board="",BoardMaker="",PackUrl="",Folder="";
    public List<string> Diagnostics=[];
    public static string Lookup(string catalog,string manufacturer,string model,string board,int build){
        string key;
        if(manufacturer.Contains("Lenovo",StringComparison.OrdinalIgnoreCase)&&model.Length>=4)key="Lenovo\t"+model[..4];
        else if(manufacturer.Contains("Dell",StringComparison.OrdinalIgnoreCase))key="Dell\t"+model;
        else if(manufacturer.Equals("HP",StringComparison.OrdinalIgnoreCase)||manufacturer.StartsWith("Hewlett",StringComparison.OrdinalIgnoreCase))key="HP\t"+board;
        else return "";
        key+="\t"+(build>=22000?"11":"10")+"\t";
        return catalog.Split('\n').FirstOrDefault(x=>x.StartsWith(key,StringComparison.OrdinalIgnoreCase))?[key.Length..].Trim()??"";
    }
    static string DeviceKey(Driver d)=>string.Join("\\",d.Id.Split('\\').Take(2));
    internal static IEnumerable<string> Keys(Driver d){
        foreach(var key in d.Hardware.Append(DeviceKey(d))){
            yield return key;
            var m=Regex.Match(key,@"^(PCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4})(?:&|$)",RegexOptions.IgnoreCase);
            if(m.Success)yield return m.Groups[1].Value;
        }
    }
    internal static HashSet<string> InfIds(string text){
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(string raw in text.Split('\n')){
            var line=raw.Split(';')[0].Trim();
            int equal=line.IndexOf('=');
            if(equal<=0)continue;
            foreach(var part in line[(equal+1)..].Split(',').Skip(1)){
                var key=part.Trim().Trim('"');
                if(key.Contains('\\'))ids.Add(key);
            }
        }
        return ids;
    }
    internal static string[] Targets(IEnumerable<Driver> drivers,string inf){
        var ids=InfIds(inf);
        return drivers.Where(d=>d.State=="ขาดหาย").SelectMany(Keys).Where(ids.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public string Report(){
        var issues=Drivers.Where(d=>d.State!="ปกติ").Select(d=>new{
            Device=d.Name.Contains('\\')?DeviceKey(d):d.Name,d.State,d.Version,d.Vendor,
            HardwareIds=Keys(d).Where(x=>x.Count(c=>c=='\\')==1).Distinct().Take(12),
            Matches=Updates.Where(u=>Keys(d).Intersect(u.Hardware.Split(", "),StringComparer.OrdinalIgnoreCase).Any()).Select(u=>u.Name)
        });
        return System.Text.Json.JsonSerializer.Serialize(new{
            App="DriverBT 1.3.0",Time=DateTimeOffset.Now,OS,Build=Environment.OSVersion.Version.ToString(),
            Manufacturer,Model,BoardMaker,Board,Cpu,Ram,Gpu,Scanned,Devices=Drivers.Count,
            Problems=issues,ModelPack=PackUrl.Length>0,LocalFolder=Folder.Length>0,Diagnostics
        },new System.Text.Json.JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
    }
    internal const string ClientUrl="https://downloadmirror.intel.com/925343/SetupChipset.exe";
    internal record Part(string Name,int Offset,int Size,int Length);
    internal record Bundle(Part Inf,Part Cat,string[] Ids);
    internal static Bundle[] ClientIndex(){
        using var stream=typeof(Engine).Assembly.GetManifestResourceStream("DriverBT.intel.json");
        return System.Text.Json.JsonSerializer.Deserialize<Bundle[]>(stream);
    }
    internal static void ExtractClient(byte[] data,string path,Bundle[] bundles){
        Verify(data,"f20b9f97e9a81e613d4d529aad5d3948f5e449998cd118c6def4037ca6536446");
        foreach(var b in bundles){
            string folder=Directory.CreateDirectory(Path.Combine(path,b.Inf.Offset.ToString())).FullName;
            foreach(var entry in new[]{b.Inf,b.Cat}){
                using var input=new MemoryStream(data,entry.Offset,entry.Size);
                using var zip=new System.IO.Compression.DeflateStream(input,System.IO.Compression.CompressionMode.Decompress);
                var output=new byte[entry.Length];
                zip.ReadExactly(output);
                File.WriteAllBytes(Path.Combine(folder,Path.GetFileName(entry.Name)),output);
            }
        }
    }
    public void Import(string file){
        using var stream=File.OpenRead(file);
        if(stream.Length is not (102896464 or 11857096))throw new InvalidDataException("ขนาดไฟล์ไม่ตรงกับรุ่นที่รองรับ");
        var data=new byte[stream.Length];
        stream.ReadExactly(data);
        if(data.Length==102896464){
            Verify(data,"f20b9f97e9a81e613d4d529aad5d3948f5e449998cd118c6def4037ca6536446");
            clientCache=data;
        }else{
            Verify(data,"8f56cb9901de89ea0a73d9ae21a391144b55529b13bfbf93203921405f92ca2d");
            verifiedPackage=data;
        }
    }
    static string Failure(Exception e)=>e is HttpRequestException h && h.StatusCode.HasValue ? "HTTP "+(int)h.StatusCode.Value : e.GetType().Name;
    byte[] clientCache;
    byte[] verifiedPackage;
    public volatile CancellationTokenSource SearchCancel;
    public void Run(bool install,HashSet<string> selected,HashSet<string> ignored){
        Scanned=false; Updates=[];Diagnostics.Clear();
        Inventory();
        var missing=Drivers.Where(d=>d.State=="ขาดหาย").ToList();
        var keys=missing.SelectMany(Keys).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paths=new Dictionary<string,string>();
        void Index(string folder,bool local,string source="Dell"){
            int skipped=0,count=0;
            var options=new System.IO.EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint};
            foreach(var path in Directory.EnumerateFiles(folder,"*.inf",options)){
                try{
                    if(new FileInfo(path).Length>16000000){skipped++;continue;}
                    var text=File.ReadAllText(path);
                    count++;
                    var cls=Regex.Match(text,@"(?im)^\s*Class\s*=\s*([\w-]+)").Groups[1].Value;
                    if(!Regex.IsMatch(cls,local?"^(System|Display|Net|Media|Bluetooth|Camera|Image|Printer|HIDClass|Monitor|USBDevice|USB|Biometric|Sensor|Mouse|Keyboard|AudioEndpoint|SmartCardReader|WPD|Ports|SoftwareComponent)$":"^(System|USB)$",RegexOptions.IgnoreCase))continue;
                    if(Regex.IsMatch(text,@"(?im)^\s*(Class\s*=\s*Firmware|FirmwareId\s*=)"))continue;
                    var ids=InfIds(text).Where(keys.Contains).ToArray();
                    if(ids.Length==0)continue;
                    var id=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));
                    if(!paths.TryAdd(id,path))continue;
                    var ver=Regex.Match(text,@"(?im)^\s*DriverVer\s*=\s*([^;\r\n]+)").Groups[1].Value.Trim();
                    Updates.Add(new(id,Path.GetFileName(path),local?"INF ในเครื่อง · "+cls:source+" · "+cls,string.Join(", ",ids),ver,true,!local,local?"เลือกเอง · ตรวจสอบที่มาของโฟลเดอร์":"พบ Hardware ID ตรงกัน"));
                }catch(Exception ex)when(ex is IOException or UnauthorizedAccessException){skipped++;}
            }
            Diagnostics.Add($"{(local?"Local":source)} INF={count} skipped={skipped}");
        }
        var dir=Directory.CreateTempSubdirectory("DriverBT-").FullName;
        try{
            if(Folder.Length>0 && keys.Count>0){status("กำลังจับคู่ INF ในเครื่อง");Index(Folder,true);}
            var online=ClientIndex();
            if(keys.Any(k=>!online.Any(b=>b.Ids.Contains(k,StringComparer.OrdinalIgnoreCase)) && k.Length==21 && k.StartsWith(@"PCI\VEN_8086&DEV_",StringComparison.OrdinalIgnoreCase))){
                try{
                    using var cancel=new CancellationTokenSource();
                    SearchCancel=cancel;
                    if(verifiedPackage==null){
                        status("กำลังดาวน์โหลดจาก Dell");
                        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=12000000};
                        verifiedPackage=http.GetByteArrayAsync(Source,cancel.Token).GetAwaiter().GetResult();
                        cancel.Token.ThrowIfCancellationRequested();
                    }
                    SearchCancel=null;
                    status("ตรวจสอบและจับคู่แพ็กเกจ Intel");
                    Extract(verifiedPackage,dir);
                    Index(dir,false);
                }catch(OperationCanceledException){status("ยกเลิกการดาวน์โหลดหรือหมดเวลา");return;}
                catch(Exception ex){
                    verifiedPackage=null;
                    Diagnostics.Add($"Dell {Failure(ex)} 0x{ex.HResult:X8}");
                    status("อ่านแพ็กเกจ Dell ไม่สำเร็จ "+ex.Message);
                }finally{SearchCancel=null;}
            }
            var client=online.Where(b=>b.Ids.Any(keys.Contains)).ToArray();
            if(client.Length>0){
                try{
                    using var cancel=new CancellationTokenSource();
                    SearchCancel=cancel;
                    if(clientCache==null){
                        status("กำลังดาวน์โหลดจาก Intel");
                        using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromMinutes(5),MaxResponseContentBufferSize=104000000};
                        clientCache=http.GetByteArrayAsync(ClientUrl,cancel.Token).GetAwaiter().GetResult();
                        cancel.Token.ThrowIfCancellationRequested();
                    }
                    SearchCancel=null;
                    var path=Path.Combine(dir,"client");
                    ExtractClient(clientCache,path,client);
                    Index(path,false,"Intel");
                }catch(OperationCanceledException){status("ยกเลิกการดาวน์โหลดหรือหมดเวลา");return;}
                catch(Exception ex){
                    clientCache=null;
                    Diagnostics.Add($"Intel {Failure(ex)} 0x{ex.HResult:X8}");
                }finally{SearchCancel=null;}
            }
            Scanned=true;
            string summary=$"ตรวจ {Drivers.Count} อุปกรณ์ · ขาด {missing.Count} · พบ {Updates.Count} แพ็กเกจ";
            if(Diagnostics.Any(x=>x.Contains("0x")))summary+=" · บางแหล่งขัดข้อง ดูรายงานหรือเลือกไฟล์ในตั้งค่า";
            Diagnostics.Add(summary);
            var pending=Updates.Where(u=>!ignored.Contains(u.Id)&&(selected==null?u.Auto:selected.Contains(u.Id))).ToList();
            if(!install||pending.Count==0){status(summary+(install?" · ไม่มีรายการที่เลือกติดตั้งได้":""));return;}
            if(pending.SelectMany(u=>u.Hardware.Split(", ")).GroupBy(x=>x,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1)){
                status("พบหลายแพ็กเกจตรงกับรหัสเดียวกัน โปรดเลือกทีละแพ็กเกจ");return;
            }
            if(!consent("ตรวจสอบแพ็กเกจ","Windows จะตรวจลายเซ็นและเลือกไดรเวอร์ตามอันดับ INF อาจมีผลต่อหลายอุปกรณ์ โปรดตรวจรุ่นเครื่องและแหล่งไฟล์ก่อนยืนยัน แพ็กเกจ Dell YV36W เป็นชิปเซ็ตรุ่นเก่าสำหรับ Windows 10\r\n\r\n"+string.Join("\r\n",pending.Select(u=>u.Kind+" · "+u.Name+" · "+u.Date+" · "+u.Hardware)))){
                status("ยกเลิกก่อนติดตั้ง");return;
            }
            Backup();
            int done=0;bool restart=false;
            foreach(var u in pending){
                string path=paths[u.Id];
                Verify(File.ReadAllBytes(path),u.Id);
                status("กำลังเพิ่ม "+u.Name);
                int rc=Execute("pnputil.exe","/add-driver",path,"/install");
                Diagnostics.Add($"{u.Name} PnPUtil={rc}");
                if(rc==0||rc==3010)done++;
                if(rc==3010){restart=true;break;}
            }
            Inventory();
            Updates=[];Scanned=false;
            status($"PnPUtil รับ {done}/{pending.Count} แพ็กเกจ · ยังขาด {Drivers.Count(d=>d.State=="ขาดหาย")} อุปกรณ์"+(restart?" · โปรดเริ่มระบบใหม่":""));
        }finally{try{Directory.Delete(dir,true);}catch(IOException){}}
    }
    static int Execute(string file,params string[] args){
        var p=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,file)){UseShellExecute=false,CreateNoWindow=true};
        foreach(var arg in args)p.ArgumentList.Add(arg);
        using var proc=Process.Start(p);
        if(!proc.WaitForExit(180000) && args[0]!="/add-driver"){
            proc.Kill(true);
            throw new TimeoutException("สำรองข้อมูลเกิน 3 นาที");
        }
        proc.WaitForExit();
        return proc.ExitCode;
    }
    public virtual void Backup(){
        status("กำลังขอสร้างจุดคืนค่าระบบ");
        try{
            if(Execute(@"WindowsPowerShell\v1.0\powershell.exe","-NoProfile","-NonInteractive","-Command","Checkpoint-Computer -Description DriverBT -RestorePointType DEVICE_DRIVER_INSTALL -ErrorAction Stop -WarningAction Stop")!=0)
                status("สร้างจุดคืนค่าไม่ได้ จะใช้ข้อมูลสำรองไดรเวอร์");
        }catch{status("ไม่พบระบบสร้างจุดคืนค่า");}
        string path=Path.Combine(BackupRoot,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(path);
        status("กำลังส่งออกไดรเวอร์ภายนอก");
        int rc=Execute("pnputil.exe","/export-driver","*",path);
        if(rc!=0 || !Directory.EnumerateFiles(path,"*.inf",SearchOption.AllDirectories).Any())throw new Exception($"สำรองไม่สำเร็จ ({rc})");
        status("สำรองแล้ว "+path);
    }
    public void Restore(string inf){
        Backup();
        int rc=Execute("pnputil.exe","/add-driver",inf,"/install");
        status(rc switch{0=>"เพิ่มแพ็กเกจแล้ว Windows จะเลือกไดรเวอร์ที่เหมาะสม",3010=>"โปรดเริ่มระบบใหม่",_=>$"กู้คืนไม่สำเร็จ ({rc})"});
        Scanned=false;Updates=[];Inventory();
    }
}
