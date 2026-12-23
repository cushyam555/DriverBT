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
                    case "ComputerSystem":
                        Ram=$"{Convert.ToDouble(x["TotalPhysicalMemory"])/1073741824:0.#} GB";
                        Specs.Add("RAM "+Ram);break;
                    case "Processor": Cpu=$"{x[column]}".Trim();break;
                    case "VideoController": Gpu=Gpu.Length==0?$"{x[column]}":Gpu+" / "+x[column];break;
                }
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
    internal static string[] Targets(IEnumerable<Driver> drivers,string inf){
        var keys=System.Text.RegularExpressions.Regex.Matches(inf,@"(?im)^%[^%]+%=Needs_NO_DRV,\s*,(PCI\\VEN_8086&DEV_6F[0-9A-F]{2})\s*$")
            .Select(m=>m.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase);
        return keys.Where(key=>drivers.Any(d=>d.State=="ขาดหาย" && (d.Id.StartsWith(key+"&",StringComparison.OrdinalIgnoreCase)
            ||d.Hardware.Any(h=>h.Equals(key,StringComparison.OrdinalIgnoreCase)||h.StartsWith(key+"&",StringComparison.OrdinalIgnoreCase))))).ToArray();
    }
    byte[] verifiedPackage;
    public volatile CancellationTokenSource SearchCancel;
    public void Run(bool install,HashSet<string> selected,HashSet<string> ignored){
        Scanned=false; Updates=[];
        Inventory();
        if(!Drivers.Any(d=>d.State=="ขาดหาย" && d.Id.StartsWith(@"PCI\VEN_8086&DEV_6F",StringComparison.OrdinalIgnoreCase))){
            Scanned=true;
            status("ไม่พบอุปกรณ์ Intel 6Fxx รหัส 28 · รุ่นอื่นดูเว็บไซต์ผู้ผลิตในตั้งค่า");return;
        }
        string dir=Directory.CreateTempSubdirectory("DriverBT-").FullName;
        try{
            var bytes=verifiedPackage;
            if(bytes==null){
                using var cancel=new CancellationTokenSource();
                SearchCancel=cancel;
                status("กำลังดาวน์โหลดจาก Dell");
                using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){
                    Timeout=TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=12000000};
                bytes=http.GetByteArrayAsync(Source,cancel.Token).GetAwaiter().GetResult();
                cancel.Token.ThrowIfCancellationRequested();
                SearchCancel=null;
            }
            status("ตรวจสอบแพ็กเกจ Intel และจับคู่รหัส PCI");
            var inf=Extract(bytes,dir);
            verifiedPackage=bytes;
            string content=File.ReadAllText(inf);
            var ids=Targets(Drivers,content);
            Scanned=true;
            if(ids.Length==0){status("แพ็กเกจ Dell ไม่มีรหัสอุปกรณ์ที่ตรงกัน");return;}
            const string name="Intel Broadwell-DE · 10.1.2.10";
            Updates=[new(Package,name,"Dell YV36W",string.Join(", ",ids),"2015-08-07",true,true,"แพ็กเกจชิปเซ็ตสำหรับ "+ids.Length+" รหัส PCI")];
            if(!install||ignored.Contains(Package)||selected!=null&&!selected.Contains(Package)){
                status(ignored.Contains(Package)?"ยกเว้นแพ็กเกจนี้ไว้":"พบแพ็กเกจจาก Dell สำหรับ "+ids.Length+" รหัส");return;
            }
            if(!consent(name,"แพ็กเกจ Intel จาก Dell สำหรับ Windows 10 x64 ปี 2015 ใช้ระบุชื่ออุปกรณ์ชิปเซ็ต ไม่ใช่การเพิ่มประสิทธิภาพ\r\n\r\nWindows จะพิจารณา INF ทั้งแพ็กเกจสำหรับทุกอุปกรณ์ที่ตรงกัน อาจรวมอุปกรณ์อื่นนอกเหนือจากรายการด้านล่าง ตรวจสอบรุ่นเครื่องก่อนดำเนินการ\r\n\r\n"+string.Join("\r\n",ids)+"\r\n\r\n"+Source)){
                status("ยกเลิกก่อนติดตั้ง");return;
            }
            Backup();
            status("กำลังเพิ่มแพ็กเกจด้วย PnPUtil");
            int rc=Execute("pnputil.exe","/add-driver",inf,"/install");
            if(rc!=0&&rc!=3010)throw new Exception($"PnPUtil ไม่สำเร็จ ({rc})");
            Inventory();
            var remaining=Targets(Drivers,content);
            if(remaining.Length==0)Updates=[];
            status($"ส่งแพ็กเกจให้ Windows แล้ว · เหลือรหัสที่ขาด {remaining.Length}/{ids.Length}"+(rc==3010?" · โปรดเริ่มระบบใหม่":""));
        }catch(OperationCanceledException){status("หยุดดาวน์โหลดหรือหมดเวลา");}
        finally{SearchCancel=null;try{Directory.Delete(dir,true);}catch(IOException){}}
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
