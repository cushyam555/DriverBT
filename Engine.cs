using System.Diagnostics;
using System.Management;

record Driver(string Id,string Name,string Version,string Vendor,string State,string[] Hardware);
record Candidate(string Id,string Name,string Kind,string Hardware,string Date,bool Safe);
class Engine(Action<string> status,string root)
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
    public void Inventory()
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
    public static bool Allowed(string kind,string title) =>
        new[]{"Display","Net","Media","Bluetooth","Camera","Image","Printer","AudioEndpoint","HIDClass"}.Contains(kind,StringComparer.OrdinalIgnoreCase)
        && !System.Text.RegularExpressions.Regex.IsMatch(title,@"firmware|bios|uefi",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    public void Run(bool install,HashSet<string> selected,HashSet<string> ignored)
    {
        Scanned=false; Updates=[];
        Inventory();
        status("กำลังค้นหาจาก Windows Update");
        dynamic session=Com("Session"), search=session.CreateUpdateSearcher();
        search.Online=true;
        dynamic result=search.Search("IsInstalled=0 and IsHidden=0 and Type='Driver'");
        if((int)result.ResultCode!=2) throw new Exception("ค้นหาไม่สมบูรณ์");
        dynamic items=result.Updates;
        var pending=new List<object>();
        for(int i=0;i<items.Count;i++){
            dynamic u=items[i];
            string id=u.Identity.UpdateID,kind=u.DriverClass??"", title=u.Title;
            bool safe=Allowed(kind,title) && !u.InstallationBehavior.CanRequestUserInput && (bool)u.EulaAccepted;
            Updates.Add(new(id,title,kind,u.DriverHardwareID??"",Convert.ToDateTime(u.DriverVerDate).ToString("yyyy-MM-dd"),safe));
            if(install && safe && !ignored.Contains(id) && (selected==null||selected.Contains(id))) pending.Add(u);
        }
        Scanned=true;
        status($"พบข้อเสนออัปเดต {Updates.Count} รายการ");
        if(!install || pending.Count==0) return;
        dynamic installer=session.CreateUpdateInstaller();
        if(installer.RebootRequiredBeforeInstallation) throw new Exception("โปรดเริ่มระบบใหม่ก่อนติดตั้ง");
        Backup();
        int n=0;
        foreach(dynamic u in pending){
            dynamic one=Com("UpdateColl");
            one.Add(u);
            status($"ดาวน์โหลด {++n}/{pending.Count}  {u.Title}");
            dynamic download=session.CreateUpdateDownloader();
            download.Updates=one;
            dynamic dr=download.Download();
            if((int)dr.ResultCode!=2 || !u.IsDownloaded) throw new Exception($"ดาวน์โหลดไม่สำเร็จ 0x{(int)dr.HResult:X8}");
            status($"ติดตั้ง {n}/{pending.Count}  {u.Title}");
            installer.Updates=one;
            installer.AllowSourcePrompts=false;
            dynamic ir=installer.Install();
            if((int)ir.ResultCode!=2) throw new Exception($"ติดตั้งไม่สมบูรณ์ 0x{(int)ir.GetUpdateResult(0).HResult:X8}");
            status($"ติดตั้งแล้ว {u.Title}");
            if(ir.RebootRequired){status("โปรดเริ่มระบบใหม่ก่อนอัปเดตต่อ");break;}
        }
        Run(false,null,ignored);
    }
    static int Execute(string file,params string[] args){
        var p=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,file)){UseShellExecute=false,CreateNoWindow=true};
        foreach(var arg in args)p.ArgumentList.Add(arg);
        using var proc=Process.Start(p);
        proc.WaitForExit();
        return proc.ExitCode;
    }
    public void Backup(){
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
        Inventory();
    }
}
