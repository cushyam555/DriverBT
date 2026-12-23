static class Tests{
 static async Task Main(){
  const string key=@"PCI\VEN_8086&DEV_6FC0";
  var d=new Driver(key+"&REV_01","Base System Device","","","ขาดหาย",[]);
  string inf="%test%=Needs_NO_DRV, ,"+key;
  if(Engine.Targets([d],inf).Single()!=key||Engine.Targets([d with{State="ปกติ"}],inf).Any())throw new Exception("Match failed");
  if(!OperatingSystem.IsWindows())return;
  var dir=Directory.CreateTempSubdirectory();
  try{
   using var http=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false});
   var file=Engine.Extract(await http.GetByteArrayAsync(Engine.Source),dir.FullName);
   var content=File.ReadAllText(file);
   foreach(string suffix in new[]{"6FC0","6FBF","6F36","6FE3","6F34","6FE2","6FB8","6FAE","6FFE"})
    if(Engine.Targets([d with{Id=@"PCI\VEN_8086&DEV_"+suffix+"&REV_01"}],content).Length!=1)throw new Exception(suffix);
   Console.WriteLine("Dell package downloaded and verified, 9 Xeon PCI IDs matched. No driver installed.");
  }finally{dir.Delete(true);}
 }
}
