using System;
using System.IO;
using System.Text;
namespace RocketSkillDesk {
 static class SecurityTests {
  static void Check(bool c,string name){if(!c)throw new Exception("FAIL: "+name);Console.WriteLine("PASS: "+name);}
  static void Reject(Action a,string name){bool rejected=false;try{a();}catch(IOException){rejected=true;}Check(rejected,name);}
  public static int Main(){
   string root=Path.Combine(Path.GetTempPath(),"rocket-selftest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
   try{
    Check(ReleaseCheck.Compare("1.0.10","1.0.9")==1,"numeric version 1.0.10 > 1.0.9");
    Check(ReleaseCheck.Compare("v1.3.2","1.3.2.0")==0,"equal versions");
    Check(ReleaseCheck.Compare("2.0.0","10.0.0")==-1,"major version numeric");
    Check(ReleaseCheck.Compare("1.10","1.9.99")==1,"minor version numeric");
    Check(ReleaseCheck.NormalizeRepo("https://github.com/example/rocket.git")=="example/rocket","repository URL");
    Check(ReleaseCheck.NormalizeRepo("https://evil.example/example/rocket")==null,"reject foreign host");
    Check(ReleaseCheck.NormalizeRepo("example/..")==null,"reject traversal");
    Check(ReleaseCheck.ExtractTag("{\"tag_name\":\"v1.3.3\",\"draft\":false,\"prerelease\":false}")=="v1.3.3","parse release response");
    bool invalid=false;try{ReleaseCheck.ExtractTag("{\"tag_name\":\"v1.3.3-beta\",\"prerelease\":true}");}catch(FormatException){invalid=true;}Check(invalid,"reject prerelease");
    Check(ReleaseCheck.ReleaseUrl("example/rocket","v1.3.3")=="https://github.com/example/rocket/releases/tag/v1.3.3","safe release URL");
    Check(SecureFiles.ValidAssetName(Guid.NewGuid().ToString("N")+".png"),"valid asset");
    foreach(var bad in new[]{"../evil.exe","..\\evil","C:\\boot.ini","/tmp/a","a:b","CON","a.png","assets/a","12345678901234567890123456789012.png:evil"})Check(!SecureFiles.ValidAssetName(bad),"reject unsafe asset: "+bad);
    using(var i=new MemoryStream(new byte[]{1,2,3}))using(var o=new MemoryStream()){SecureFiles.CopyBounded(i,o,3,3);Check(o.Length==3,"bounded copy");}
    using(var i=new MemoryStream(new byte[]{1,2,3}))using(var o=new MemoryStream())Reject(()=>SecureFiles.CopyBounded(i,o,2,2),"reject oversized stream");
    using(var i=new MemoryStream(new byte[]{1}))using(var o=new MemoryStream())Reject(()=>SecureFiles.CopyBounded(i,o,2,2),"reject truncated stream");
    string file=Path.Combine(root,"index.json");SecureFiles.AtomicWrite(file,t=>SecureFiles.WriteTextNew(t,"old"));
    Reject(()=>SecureFiles.AtomicWrite(file,t=>{SecureFiles.WriteTextNew(t,"bad");throw new IOException("simulated");}),"failed write");
    Check(File.ReadAllText(file)=="old","original intact");
    SecureFiles.AtomicWrite(file,t=>SecureFiles.WriteTextNew(t,"new"),file+".bak");
    Check(File.ReadAllText(file)=="new"&&File.ReadAllText(file+".bak")=="old","atomic replacement and backup");
    Reject(()=>SecureFiles.ReadText(file,1),"bounded text");
    Reject(()=>SecureFiles.ValidateExport(root,file),"reject export inside data");
    Check(!SecureFiles.IsInside(root,root+"-other\\x"),"directory prefix boundary");
    Console.WriteLine("All security helper tests passed.");return 0;
   }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}finally{try{Directory.Delete(root,true);}catch{}}
  }
 }
}
