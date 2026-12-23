using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

class Program:Form
{
    static readonly bool Smoke=Environment.GetCommandLineArgs().Contains("--smoke");
    static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DriverBT");
    readonly WebView2 view=new(){Dock=DockStyle.Fill};
    readonly Engine engine;
    readonly List<string> history=[];
    HashSet<string> ignored=[];
    bool busy,dark=true;
    string message="พร้อมใช้งาน";
    readonly Dictionary<string,string> links=new(){
        ["Intel Chipset 10.1.20658.8883"]=Engine.ClientUrl,
        ["Dell YV36W"]=Engine.Source,
        ["NVIDIA"]="https://www.nvidia.com/en-us/drivers/",
        ["AMD"]="https://www.amd.com/en/support/download/drivers.html",
        ["Intel"]="https://www.intel.com/content/www/us/en/download-center/home.html",
        ["Realtek"]="https://www.realtek.com/",
        ["ASUS"]="https://www.asus.com/support/download-center/",
        ["Acer"]="https://www.acer.com/us-en/support/drivers-and-manuals",
        ["Dell"]="https://www.dell.com/support/home/en-us?app=drivers",
        ["HP"]="https://support.hp.com/th-th/drivers",
        ["Lenovo"]="https://pcsupport.lenovo.com/th/th/",
        ["MSI"]="https://www.msi.com/support/download",
        ["DriverBT"]="https://github.com/cushyam555/DriverBT/releases/latest"
    };
    [STAThread] static void Main(){
        if(Smoke) Environment.ExitCode=1;
        ApplicationConfiguration.Initialize();
        using var mutex=new Mutex(true,@"Local\DriverBT-v1",out bool first);
        if(!first)return;
        try{
            Directory.CreateDirectory(Root);
            SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
            Application.Run(new Program());
        }catch(Exception e){if(Smoke)throw;MessageBox.Show(e.Message,"DriverBT");}
    }
    static string Db(string sql,string key="",string val=""){
        using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(Root,"data.db")}.ToString());
        db.Open();
        using var cmd=db.CreateCommand();
        cmd.CommandText=sql;
        cmd.Parameters.AddWithValue("@k",key);
        cmd.Parameters.AddWithValue("@v",val);
        return cmd.ExecuteScalar()?.ToString();
    }
    static string Get(string k)=>Db("SELECT v FROM settings WHERE k=@k",k);
    static void Save(string k,object v)=>Db("INSERT OR REPLACE INTO settings VALUES(@k,@v)",k,JsonSerializer.Serialize(v));
    Program(){
        Db("CREATE TABLE IF NOT EXISTS settings(k TEXT PRIMARY KEY,v TEXT)");
        dark=Get("dark")=="true";
        FormBorderStyle=FormBorderStyle.None;
        BackColor=dark?Color.FromArgb(22,24,28):Color.White;
        ignored=JsonSerializer.Deserialize<HashSet<string>>(Get("ignored")??"[]");
        history=JsonSerializer.Deserialize<List<string>>(Get("history")??"[]");
        engine=new Engine(Log,Root,Consent);
        Text="DriverBT  •  1.3.0";
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        MinimumSize=new Size(760,540);
        StartPosition=FormStartPosition.CenterScreen;
        var size=JsonSerializer.Deserialize<int[]>(Get("size")??"[1160,780]");
        Size=new Size(Math.Min(Screen.PrimaryScreen.WorkingArea.Width,size[0]),Math.Min(Screen.PrimaryScreen.WorkingArea.Height,size[1]));
        Controls.Add(view);
        FormClosing+=(_,e)=>{
            if(busy && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;return;}
            if(WindowState==FormWindowState.Normal) Save("size",new[]{Width,Height});
        };
        Shown+=async (_,_)=>{
            try{await Start();}
            catch(Exception ex){if(Smoke)throw;MessageBox.Show("เปิดหน้าจอไม่ได้ โปรดตรวจสอบ WebView2 Runtime\n"+ex.Message);Close();}
        };
    }
    static byte[] Resource(string file){
        using var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("DriverBT."+file);
        using var m=new MemoryStream();s.CopyTo(m);return m.ToArray();
    }
    static string Read(string f)=>System.Text.Encoding.UTF8.GetString(Resource(f));
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ReleaseCapture();
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern nint SendMessageW(nint window,uint msg,nint wp,nint lp);
    void WindowCommand(string cmd){
        switch(cmd){
            case "min": WindowState=FormWindowState.Minimized;break;
            case "max":
                MaximizedBounds=new Rectangle(Point.Empty,Screen.FromControl(this).WorkingArea.Size);
                WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;break;
            case "close": if(!busy)BeginInvoke(Close);break;
            default:
                if(WindowState!=FormWindowState.Normal || !int.TryParse(cmd,out int hit) || !(hit==2 || hit is >=10 and <=17))return;
                BeginInvoke(()=>{
                    ReleaseCapture();
                    var pt=Cursor.Position;
                    SendMessageW(Handle,0xA1,hit,(pt.Y<<16)|(pt.X&65535));
                });break;
        }
    }
    async Task Start(){
        var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Root,"Browser"));
        await view.EnsureCoreWebView2Async(env);
        var w=view.CoreWebView2;
        w.Settings.AreDevToolsEnabled=false;
        w.Settings.AreDefaultContextMenusEnabled=false;
        w.Settings.AreHostObjectsAllowed=false;
        w.NewWindowRequested+=(_,e)=>e.Handled=true;
        view.AllowExternalDrop=false;
        w.WebMessageReceived+=async (_,e)=>{
            if(e.Source!="about:blank")return;
            string cmd=e.TryGetWebMessageAsString();
            if(Smoke && cmd=="verified"){
                Environment.ExitCode=0;
                BeginInvoke(Close);
                return;
            }
            if(cmd=="theme"){
                dark=!dark;
                w.PostWebMessageAsJson(JsonSerializer.Serialize(new{theme=dark}));
                try{Save("dark",dark);}catch(Exception){w.PostWebMessageAsJson("{\"progress\":\"บันทึกธีมไม่ได้\"}");}
                return;
            }
            if(cmd.StartsWith("win:")){WindowCommand(cmd[4..]);return;}
            if(cmd=="cancelSearch"){
                try{engine.SearchCancel?.Cancel();}catch(ObjectDisposedException){}
                return;
            }
            if(busy)return;
            try{await DispatchCommand(e.TryGetWebMessageAsString());}
            catch(Exception ex){message="เกิดข้อผิดพลาด "+ex.Message;}
            finally{
                busy=false;
                Render();
                if(Smoke){
                    if(Environment.ExitCode!=0)BeginInvoke(Close);
                    else{
                        Environment.ExitCode=2;
                        w.PostWebMessageAsJson("{\"testTheme\":true}");
                    }
                }
            }
        };
        var css=Read("style.css");
        foreach(string f in new[]{"Sarabun-Regular.ttf","Sarabun-Bold.ttf"})
            css=css.Replace(f,"data:font/ttf;base64,"+Convert.ToBase64String(Resource(f)));
        w.NavigateToString(Read("index.html").Replace("/*CSS*/",css).Replace("/*JS*/",Read("app.js")));
        w.NavigationCompleted+=(_,_)=>w.NavigationStarting+=(_,e)=>e.Cancel=true;
    }
    void Render()=>view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new{
        dark,busy,message,ignored,history,links=links.Keys,engine.Drivers,engine.Specs,engine.Updates,engine.Host,engine.OS,engine.Cpu,engine.Ram,engine.Gpu,engine.Scanned,engine.PackUrl,engine.Manufacturer,engine.Model,engine.Board,local=engine.Folder.Length>0
    }));
    void Log(string text){
        if(InvokeRequired){Invoke(()=>Log(text));return;}
        message=text;
        history.Insert(0,$"{DateTime.Now:g}   {text}");
        if(history.Count>300)history.RemoveAt(300);
        Save("history",history);
        view.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new{progress=text}));
    }
    bool Consent(string name,string text){
        if(string.IsNullOrWhiteSpace(text))return false;
        if(InvokeRequired)return (bool)Invoke(new Func<bool>(()=>Consent(name,text)));
        using var box=new Form{Text="ยืนยันการติดตั้ง · "+name,Size=new Size(760,540),StartPosition=FormStartPosition.CenterParent};
        var body=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Text=text};
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true};
        var skip=new Button{Text="ข้าม",DialogResult=DialogResult.Cancel,AutoSize=true};
        buttons.Controls.Add(skip);
        buttons.Controls.Add(new Button{Text="ยอมรับและติดตั้ง",DialogResult=DialogResult.OK,AutoSize=true});
        box.Controls.Add(body);
        box.Controls.Add(buttons);
        box.CancelButton=skip;
        return box.ShowDialog(this)==DialogResult.OK;
    }
    void ReportDialog(){
        string report=engine.Report();
        using var box=new Form{Text="รายงานข้อผิดพลาด · ตรวจข้อมูลก่อนแชร์",Size=new Size(800,600),StartPosition=FormStartPosition.CenterParent};
        var body=new TextBox{Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,ScrollBars=ScrollBars.Vertical,Text=report};
        var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,Padding=new Padding(8)};
        var copy=new Button{Text="คัดลอกรายงาน",AutoSize=true};
        var save=new Button{Text="ส่งออก JSON",AutoSize=true};
        var close=new Button{Text="ปิด",AutoSize=true,DialogResult=DialogResult.Cancel};
        copy.Click+=(_,_)=>{
            try{Clipboard.SetText(report);copy.Text="คัดลอกแล้ว";}
            catch(Exception ex){MessageBox.Show(box,ex.Message);}
        };
        save.Click+=(_,_)=>{
            using var dialog=new SaveFileDialog{Filter="JSON|*.json",FileName=$"DriverBT-{DateTime.Now:yyyyMMdd-HHmmss}.json"};
            if(dialog.ShowDialog(box)!=DialogResult.OK)return;
            try{File.WriteAllText(dialog.FileName,report);save.Text="บันทึกแล้ว";}
            catch(Exception ex){MessageBox.Show(box,ex.Message);}
        };
        bar.Controls.AddRange([copy,save,close]);
        box.Controls.Add(body);
        box.Controls.Add(bar);
        box.CancelButton=close;
        box.ShowDialog(this);
    }
    async Task DispatchCommand(string input){
        var parts=input.Split(':',2);
        string action=parts[0],arg=parts.ElementAtOrDefault(1)??"";

        if(action=="report"){ReportDialog();return;}
        if(action=="pack"){
            if(Uri.TryCreate(engine.PackUrl,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&
               (uri.Host is "downloads.dell.com" or "download.lenovo.com" or "ftp.hp.com")&&
               MessageBox.Show(this,"ตรวจสอบรุ่นและรุ่นย่อย Windows ก่อนใช้ แพ็กเกจอาจมีขนาดหลาย GB\n"+uri,"เปิดลิงก์ผู้ผลิต",MessageBoxButtons.OKCancel)==DialogResult.OK)
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});
            return;
        }
        if(action=="import"){
            using var picker=new OpenFileDialog{Filter="Intel SetupChipset / Dell YV36W|*.exe"};
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            engine.Import(picker.FileName);
            action="scan";
        }
        if(action=="folder"){
            using var picker=new FolderBrowserDialog{Description="เลือกโฟลเดอร์ไดรเวอร์ที่แตกไฟล์จากผู้ผลิตที่เชื่อถือได้",UseDescriptionForTitle=true};
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            engine.Folder=picker.SelectedPath; action="scan";
        }
        if(action=="clearFolder"){engine.Folder="";action="scan";}
        if(action=="ignore"){
            if(!ignored.Remove(arg)&&engine.Updates.Any(x=>x.Id==arg))ignored.Add(arg);
            Save("ignored",ignored);return;
        }
        if(action=="link"&&links.TryGetValue(arg,out var url)){
            Process.Start(new ProcessStartInfo(url){UseShellExecute=true});return;
        }
        if(action=="export"){
            using var d=new SaveFileDialog{Filter="JSON|*.json",FileName="DriverBT-report.json"};
            if(d.ShowDialog()==DialogResult.OK) File.WriteAllText(d.FileName,JsonSerializer.Serialize(new{engine.Specs,engine.Drivers,engine.Updates,history},new JsonSerializerOptions{WriteIndented=true}));
            return;
        }
        string inf="";
        if(action=="restore"){
            using var d=new OpenFileDialog{Filter="Driver INF|*.inf",InitialDirectory=engine.BackupRoot};
            if(d.ShowDialog()!=DialogResult.OK || !d.FileName.EndsWith(".inf",StringComparison.OrdinalIgnoreCase))return;
            inf=d.FileName;
            if(MessageBox.Show($"เพิ่มไดรเวอร์จากไฟล์ที่เชื่อถือได้เท่านั้น\n{inf}\nดำเนินการต่อหรือไม่","DriverBT",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        }
        busy=true;Render();
        try{
            if(action=="check"){
                using var http=new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd("DriverBT/1.3.0");
                using var json=JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/cushyam555/DriverBT/releases/latest"));
                var version=Version.Parse(json.RootElement.GetProperty("tag_name").GetString().TrimStart('v'));
                Log(version>new Version(1,3,0)?$"มีรุ่น {version} เปิด DriverBT เพื่อดาวน์โหลด":"ใช้รุ่นล่าสุดแล้ว");return;
            }
            await Task.Run(()=>{
                switch(action){
                    case "init":
                        engine.Inventory();
                        Log("พร้อมสแกน");
                        if(Smoke){
                            if(!Read("models.tsv").Contains("https://ftp.hp.com") || engine.Drivers.Count==0) throw new Exception("Inventory failed");
                            Environment.ExitCode=0;
                        }
                        break;
                    case "scan":case "all":case "selected":
                        engine.Run(action!="scan",action=="selected"?arg.Split(',').ToHashSet():null,ignored);break;
                    case "backup":engine.Backup();break;
                    case "restore":engine.Restore(inf);break;
                }
            });
        }catch(Exception e){engine.Diagnostics.Add($"{action} {e.GetType().Name} 0x{e.HResult:X8}");Log($"ไม่สำเร็จ 0x{e.HResult:X8}  {e.Message}");}
    }
}
