using System.Collections;
static class Tests{
 static void Check(bool b){if(!b)throw new Exception("Driver flow regression");}
 static void Main(){
  var w=new Fake();
  var e=new TestEngine(w);
  e.Run(false,null,[]);
  Check(w.Searches==1 && e.Updates.Count==6 && w.Installs==0);
  e.Run(true,null,["skip"]);
  Check(w.Searches==1 && w.Installs==1 && w.Downloads==1 && w.Backups==1 && w.Consents==0);
  e.Run(true,["manual","terms","firmware","interactive","skip"],["skip"]);
  Check(w.Searches==1 && w.Installs==3 && w.Consents==1 && w.Backups==2);
  e.Run(true,null,["skip"]);
  Check(w.Installs==3 && w.Backups==2 && w.Last.Contains("ไม่มีรายการ"));
  w=new Fake{RebootRequired=true};e=new TestEngine(w);
  e.Run(true,null,[]);
  Check(w.Installs==1 && w.Last.Contains("เริ่มระบบใหม่"));
  w=new Fake{Gate=new(false)};e=new TestEngine(w);
  var task=Task.Run(()=>e.Run(true,null,[]));
  Check(w.Started.Wait(5000));
  e.SearchCancel.Cancel();
  Check(task.Wait(5000));
  w.Gate.Set();
  Check(w.Installs==0 && w.Backups==0 && !e.Scanned);
  const string hw=@"pci\ven_8086&dev_6fc0",name="Intel - Other hardware - Intel(R) Xeon(R) D Power Control Unit - 6FC0";
  w=new Fake{Packages=[new(name,"OtherHardware"){DriverHardwareID=hw}]};e=new TestEngine(w);
  var device=new Driver(hw.ToUpper()+"&REV_01","Base System Device","—","","ขาดหาย",[]);
  e.Drivers=[device];
  Check(e.MissingXeon(hw,name) && !e.MissingXeon(hw,name+" BIOS - 6FC0"));
  Check(!e.MissingXeon(hw+"1",name) && !e.MissingXeon(hw,name.Replace("C0","C1")));
  e.Run(false,null,[]);
  Check(e.Updates.Single().Auto);
  e.Drivers=[device with{State="ปกติ"}];
  e.Run(true,null,[]);
  Check(w.Installs==0&&!e.Scanned);
  e.Drivers=[device];
  w.Packages.Add(new("Intel Xeon duplicate - 6FC0","OtherHardware"){DriverHardwareID=hw});
  e.Run(true,null,[]);
  Check(w.Installs==0&&e.Updates.All(x=>!x.Safe));
  w.Packages.Clear();e.Drivers.Clear();
  foreach(var i in Enumerable.Range(0,89)){
   var suffix=$"6F{i:X2}";
   var key=@"PCI\VEN_8086&DEV_"+suffix;
   e.Drivers.Add(device with{Id=key+"&SUBSYS_00000000"});
   w.Packages.Add(new("Intel - Other hardware - Xeon - "+suffix,"OtherHardware"){DriverHardwareID=key.ToLowerInvariant()});
  }
  e.Run(false,null,[]);
  e.Run(true,null,[]);
  Check(w.Installs==89&&w.Backups==1);
  Console.WriteLine("Xeon code 28, stale state, duplicates and 89 simulated installations passed");
  Console.WriteLine("Scan, cached install, eligibility, consent, reboot, cancellation passed");
 }
}
class TestEngine(Fake w):Engine(x=>w.Last=x,"",(_,_)=>{w.Consents++;return true;}){
 internal override dynamic Create(string name)=>name=="Session"?(object)w:new List<object>();
 public override void Backup()=>w.Backups++;
 public override void Inventory(){}
}
class Update(string id,string kind,bool terms=true,bool interactive=false){
 public dynamic Identity=>new{UpdateID=id};
 public string DriverClass=>kind;
 public string EulaText=>"test";
 public string Title=>id;
 public string DriverHardwareID{get;init;}="DEV";
 public DateTime DriverVerDate=>DateTime.Today;
 public dynamic InstallationBehavior=>new{CanRequestUserInput=interactive};
 public bool EulaAccepted=terms,IsDownloaded;
 public void AcceptEula()=>EulaAccepted=true;
}
class Fake{
 public List<Update> Packages;
 public int Installs,Searches,Downloads,Consents,Backups;
 public string Last;
 public ManualResetEventSlim Started=new(false),Gate;
 public Fake CreateUpdateSearcher()=>this;
 public Fake CreateUpdateDownloader()=>this;
 public Fake CreateUpdateInstaller()=>this;
 public bool Online{get;set;} public bool AllowSourcePrompts{get;set;} public bool RebootRequired;
 public bool IsBusy=>false;
 public bool RebootRequiredBeforeInstallation=>false;
 public int ResultCode=>2;
 public List<object> Updates{get;set;}
 public object Search(string query){
  Searches++;
  Started.Set();Gate?.Wait();
  return new{ResultCode=2,Updates=Packages??new List<Update>{new("auto","Net"),new("skip","Display"),new("terms","Media",false),new("manual","Extension"),new("firmware","Firmware"),new("interactive","Net",true,true)}};
 }
 public Fake Download(){Downloads++;((Update)Updates.Single()).IsDownloaded=true;return this;}
 public Fake Install(){Installs++;return this;}
}
