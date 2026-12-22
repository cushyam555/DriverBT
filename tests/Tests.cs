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
 public string DriverHardwareID=>"DEV";
 public DateTime DriverVerDate=>DateTime.Today;
 public dynamic InstallationBehavior=>new{CanRequestUserInput=interactive};
 public bool EulaAccepted=terms,IsDownloaded;
 public void AcceptEula()=>EulaAccepted=true;
}
class Fake{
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
  return new{ResultCode=2,Updates=new List<Update>{new("auto","Net"),new("skip","Display"),new("terms","Media",false),new("manual","Extension"),new("firmware","Firmware"),new("interactive","Net",true,true)}};
 }
 public Fake Download(){Downloads++;((Update)Updates.Single()).IsDownloaded=true;return this;}
 public Fake Install(){Installs++;return this;}
}
