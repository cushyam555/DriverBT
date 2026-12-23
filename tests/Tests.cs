static class Tests{
 static async Task Main(){
  const string key=@"PCI\VEN_8086&DEV_6FC0";
  var d=new Driver(key+"&REV_01","Base System Device","","","ขาดหาย",[]);
  string inf="%test%=Needs_NO_DRV, ,"+key;
  if(Engine.Targets([d],inf).Single()!=key||Engine.Targets([d with{State="ปกติ"}],inf).Any())throw new Exception("Match failed");
  var local=Directory.CreateTempSubdirectory();
  try{
   var engine=new Offline{Folder=local.FullName};
   File.WriteAllText(Path.Combine(local.FullName,"usb.inf"),"Class=Net\n%adapter%=Install,USB\\VID_1234&PID_9876");
   File.WriteAllText(Path.Combine(local.FullName,"blocked.inf"),"Class=Firmware\n%adapter%=Install,USB\\VID_1234&PID_9876");
   engine.Run(false,null,[]);
   var report=engine.Report();
   if(engine.Updates.Single().Name!="usb.inf"||report.Contains("PRIVATE")||report.Contains(local.FullName)||!report.Contains("VID_1234"))throw new Exception("Report or local INF");
   System.Text.Json.JsonDocument.Parse(report).Dispose();
   var catalog=File.ReadAllText("models.tsv");
   if(!Engine.Lookup(catalog,"Dell Inc.","Precision Tower 5810","",19045).StartsWith("https://downloads.dell.com/")||
      !Engine.Lookup(catalog,"HP","","1825",19045).StartsWith("https://ftp.hp.com/")||
      !Engine.Lookup(catalog,"LENOVO","10HT0123","",19045).StartsWith("https://download.lenovo.com/")||
      Engine.Lookup(catalog,"Unknown","10HT","",19045)!="")throw new Exception("Model lookup failed");
   Console.WriteLine("Local USB matching, firmware exclusion, diagnostics redaction, HP/Lenovo/Dell lookup passed");
  }finally{local.Delete(true);}

  var dir=Directory.CreateTempSubdirectory();
  try{
   using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false});
   var ix=Engine.ClientIndex();
   var target=ix.First(b=>b.Ids.Contains(@"PCI\VEN_8086&DEV_4601"));
   try{
   var offline=Environment.GetEnvironmentVariable("DRIVERBT_TEST_INTEL");
   if(offline!=null)new Offline().Import(offline);
   var bytes=offline==null?await http.GetByteArrayAsync(Engine.ClientUrl):File.ReadAllBytes(offline);
   Engine.ExtractClient(bytes,Path.Combine(dir.FullName,"intel"),ix);
   if(!Directory.GetFiles(dir.FullName,"*.inf",SearchOption.AllDirectories).Any())throw new Exception("Intel");
   var intelText=File.ReadAllText(Path.Combine(dir.FullName,"intel",target.Inf.Offset.ToString(),target.Inf.Name));
   if(!Engine.InfIds(intelText).Contains(@"PCI\VEN_8086&DEV_4601"))throw new Exception("Intel ID");
   Console.WriteLine("Intel archive verified, extracted "+ix.Length+" INF packages");
   }catch(HttpRequestException ex)when(ex.StatusCode==System.Net.HttpStatusCode.Forbidden){
    Console.WriteLine("::warning::Intel download blocked by HTTP 403 on this host. Test local import separately.");
   }
   if(!OperatingSystem.IsWindows())return;
   var file=Engine.Extract(await http.GetByteArrayAsync(Engine.Source),dir.FullName);
   var content=File.ReadAllText(file);
   foreach(string suffix in new[]{"6FC0","6FBF","6F36","6FE3","6F34","6FE2","6FB8","6FAE","6FFE"})
    if(Engine.Targets([d with{Id=@"PCI\VEN_8086&DEV_"+suffix+"&REV_01"}],content).Length!=1)throw new Exception(suffix);
   string smbus=Directory.GetFiles(dir.FullName,"wellsburgSystem.inf",SearchOption.AllDirectories).Single();
   if(Engine.Targets([d with{Id=@"PCI\VEN_8086&DEV_8D22&SUBSYS_00112233"}],File.ReadAllText(smbus)).Length!=1)throw new Exception("SMBus");
   Console.WriteLine("Wellsburg SMBus 8D22 matched");
   Console.WriteLine("Dell package downloaded and verified, 9 Xeon PCI IDs matched. No driver installed.");
  }finally{dir.Delete(true);}
 }
}
class Offline():Engine(_=>{},"",(_,_)=>false){
 public override void Inventory(){
  Drivers=[new(@"USB\VID_1234&PID_9876\PRIVATE","USB Device","","","ขาดหาย",[])];
 }
}
