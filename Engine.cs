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
    static dynamic Com(string name)=>Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update."+name,true));
    static bool NonFirmware(string title)=>!System.Text.RegularExpressions.Regex.IsMatch(title,@"firmware|bios|uefi",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    public static bool Allowed(string kind,string title) =>
        new[]{"Display","Net","Media","Bluetooth","Camera","Image","Printer","AudioEndpoint","HIDClass"}.Contains(kind,StringComparer.OrdinalIgnoreCase)
        && NonFirmware(title);
    static bool Manual(string kind,string title) =>
        new[]{"Extension","SoftwareComponent","Monitor","Mouse","Keyboard","USBDevice","Biometric","Sensor","SmartCardReader","WPD","PrintQueue"}.Contains(kind,StringComparer.OrdinalIgnoreCase)
        && NonFirmware(title);

    // WUA often returns only VEN/DEV while PnP exposes a subsystem or revision suffix.
    internal static bool MatchesPci(Driver d,string key) =>
        d.Hardware.Append(d.Id).Any(h=>h.Equals(key,StringComparison.OrdinalIgnoreCase)
            || h.StartsWith(key+"&",StringComparison.OrdinalIgnoreCase)
            || h.StartsWith(key+@"\",StringComparison.OrdinalIgnoreCase));

    internal bool MissingXeon(string key,string title){
        if(!System.Text.RegularExpressions.Regex.IsMatch(key,@"^PCI\\VEN_8086&DEV_6F[0-9A-F]{2}$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase))return false;
        if(!title.StartsWith("Intel",StringComparison.OrdinalIgnoreCase)
           || !title.Contains("Xeon",StringComparison.OrdinalIgnoreCase)
           || !title.TrimEnd().EndsWith(" "+key[^4..],StringComparison.OrdinalIgnoreCase)
           || !NonFirmware(title))return false;
        var matches=Drivers.Where(d=>MatchesPci(d,key)).ToList();
        return matches.Count>0 && matches.All(d=>d.State=="ขาดหาย");
    }
    static bool Other(string kind)=>kind.Equals("OtherHardware",StringComparison.OrdinalIgnoreCase);
    readonly Dictionary<string,object> cache=new();
    object session;
    Task<(object session,object result)> searchTask;
    public volatile CancellationTokenSource SearchCancel;
    DateTime scannedAt;
    bool restart;
    internal virtual dynamic Create(string name)=>Com(name);
    (object,object) Search(){
        dynamic current=Create("Session");
        dynamic search=current.CreateUpdateSearcher();
        search.Online=true;
        dynamic result=search.Search("IsInstalled=0 and IsHidden=0 and Type='Driver'");
        if((int)result.ResultCode!=2)throw new Exception("Windows Update ค้นหาไม่สมบูรณ์ โปรดสแกนอีกครั้ง");
        return ((object)current,(object)result);
    }
    void Scan(){
        if(searchTask is {IsCompleted:false})throw new Exception("Windows Update ยังไม่คืนผลจากครั้งก่อน โปรดรอสักครู่");
        Scanned=false;
        cache.Clear();
        Updates=[];
        Inventory();
        using var cancel=new CancellationTokenSource();
        SearchCancel=cancel;
        status("กำลังค้นหาจาก Windows Update");
        searchTask=Task.Run(Search);
        object result;
        try{
            (session,result)=searchTask.WaitAsync(TimeSpan.FromMinutes(5),cancel.Token).GetAwaiter().GetResult();
        }catch(TimeoutException){throw new Exception("Windows Update ไม่ตอบภายใน 5 นาที หยุดรอแล้ว ไม่มีการติดตั้ง");}
        catch(OperationCanceledException){status("หยุดรอผลแล้ว ไม่มีการติดตั้ง");return;}
        finally{SearchCancel=null;}
        status("กำลังตรวจสอบแพ็กเกจ");
        dynamic items=((dynamic)result).Updates;
        var found=new List<Candidate>();
        for(int i=0;i<items.Count;i++){
            dynamic u=items[i];
            string id=u.Identity.UpdateID,kind=((string)u.DriverClass??"").Trim(),title=u.Title;
            if(!cache.TryAdd(id,u))continue;
            string hardware=((string)u.DriverHardwareID??"").Trim();
            bool automatic=Allowed(kind,title) || (Other(kind)&&MissingXeon(hardware,title));
            bool selectable=automatic||Manual(kind,title);
            string reason="";
            if(!selectable) reason=Other(kind)
                ?"ไม่พบคู่ Intel Xeon ที่ยืนยันได้ว่าขาดไดรเวอร์ (รหัส 28) · ตรวจใน Windows Update"
                :$"ข้ามตามเกณฑ์ความปลอดภัย ({kind}) · ตรวจใน Windows Update";
            else if(u.InstallationBehavior.CanRequestUserInput){
                selectable=false;reason="ต้องโต้ตอบกับตัวติดตั้ง ให้เปิด Windows Update";
            }else if(!u.EulaAccepted)reason="ต้องอ่านและยอมรับข้อตกลงก่อนติดตั้ง";
            else if(!automatic)reason="ต้องเลือกติดตั้งเอง";
            found.Add(new(id,title,kind,hardware,Convert.ToDateTime(u.DriverVerDate).ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture),selectable,automatic&&reason=="",reason));
        }
        var ambiguous=found.Where(x=>Other(x.Kind)).GroupBy(x=>x.Hardware,StringComparer.OrdinalIgnoreCase)
            .Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Updates=found.Select(x=>Other(x.Kind)&&ambiguous.Contains(x.Hardware)
            ?x with{Safe=false,Auto=false,Reason="พบหลายแพ็กเกจสำหรับรหัสเดียวกัน ให้ Windows Update เลือก"}:x)
            .OrderByDescending(x=>x.Auto).ThenByDescending(x=>x.Safe).ToList();
        scannedAt=DateTime.UtcNow;
        Scanned=true;
    }
    public void Run(bool install,HashSet<string> selected,HashSet<string> ignored)
    {
        if(install && restart){status("โปรดเริ่มระบบใหม่ก่อนอัปเดตต่อ");return;}
        bool cached=Scanned;
        if(!install || !Scanned){
            if(selected!=null){status("โปรดสแกนใหม่แล้วเลือกรายการ");return;}
            Scan();
            if(!Scanned)return;
        }
        if(DateTime.UtcNow-scannedAt>TimeSpan.FromMinutes(30)){
            status("ผลสแกนเกิน 30 นาที โปรดกดสแกนอีกครั้ง");return;
        }
        var available=Updates.Where(x=>!ignored.Contains(x.Id)).ToList();
        var pending=available.Where(x=>x.Safe && (selected==null?x.Auto:selected.Contains(x.Id))).ToList();
        string summary=$"พบ {Updates.Count} รายการ · อัตโนมัติ {available.Count(x=>x.Auto)} · เลือกเอง {available.Count(x=>x.Safe&&!x.Auto)} · ไม่รองรับ {available.Count(x=>!x.Safe)} · ยกเว้น {Updates.Count-available.Count}";
        status(summary);
        if(!install)return;
        if(pending.Count==0){
            status(Updates.Count==0?"Windows Update ไม่พบไดรเวอร์ใหม่":"ไม่มีรายการที่ติดตั้งได้ในโหมดนี้ · "+summary+" · ดูเหตุผลด้านล่าง");return;
        }
        if(cached && pending.Any(x=>Other(x.Kind))){
            Inventory();
            if(pending.Any(x=>Other(x.Kind)&&!MissingXeon(x.Hardware,x.Name))){
                Scanned=false;Updates=[];cache.Clear();
                status("สถานะอุปกรณ์เปลี่ยน โปรดสแกนใหม่");return;
            }
        }
        dynamic current=session;
        dynamic installer=current.CreateUpdateInstaller();
        if(installer.IsBusy)throw new Exception("Windows Update กำลังติดตั้งรายการอื่น โปรดลองใหม่ภายหลัง");
        if(installer.RebootRequiredBeforeInstallation) throw new Exception("โปรดเริ่มระบบใหม่ก่อนติดตั้ง");
        var ready=new List<Candidate>();
        foreach(var x in pending){
            dynamic u=cache[x.Id];
            if(!u.EulaAccepted){
                if(selected==null || !consent(x.Name,(string)u.EulaText)){status("ข้ามข้อตกลง "+x.Name);continue;}
                u.AcceptEula();
            }
            ready.Add(x);
        }
        if(ready.Count==0){status("ไม่มีรายการที่ยอมรับข้อตกลง จึงไม่ได้ติดตั้ง");return;}
        Backup();
        int n=0,done=0;
        foreach(var x in ready){
            dynamic u=cache[x.Id];
            dynamic one=Create("UpdateColl");
            one.Add(u);
            n++;
            if(!u.IsDownloaded){
                status($"ดาวน์โหลด {n}/{ready.Count}  {x.Name}");
                dynamic download=current.CreateUpdateDownloader();
                download.Updates=one;
                dynamic dr=download.Download();
                if((int)dr.ResultCode!=2 || !u.IsDownloaded) throw new Exception($"ดาวน์โหลด {x.Name} ไม่สำเร็จ 0x{(int)dr.GetUpdateResult(0).HResult:X8}");
            }
            status($"ติดตั้ง {n}/{ready.Count}  {x.Name}");
            installer.Updates=one;
            installer.AllowSourcePrompts=false;
            dynamic ir=installer.Install();
            restart=ir.RebootRequired;
            if((int)ir.ResultCode!=2) throw new Exception($"ติดตั้ง {x.Name} ไม่สมบูรณ์ 0x{(int)ir.GetUpdateResult(0).HResult:X8}"+(restart?" โปรดเริ่มระบบใหม่":""));
            done++;
            Updates.Remove(x);
            cache.Remove(x.Id);
            status($"ติดตั้งแล้ว {x.Name}");
            if(restart)break;
        }
        string complete=$"ติดตั้งสำเร็จ {done} รายการ · เหลือ {Updates.Count} รายการ";
        if(!restart){
            try{Inventory();}catch{complete+=" · อ่านข้อมูลเครื่องใหม่ไม่ได้";}
        }
        status(complete+(restart?" · โปรดเริ่มระบบใหม่":""));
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
        Scanned=false;Updates=[];cache.Clear();Inventory();
    }
}
