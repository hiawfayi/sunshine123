using System;
using System.IO;
using System.Text;
using System.IO.Compression;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
namespace RocketSkillDesk {
 static class SecurityTests {
  static void Check(bool c,string name){if(!c)throw new Exception("FAIL: "+name);Console.WriteLine("PASS: "+name);}
  static void Reject(Action a,string name){bool rejected=false;try{a();}catch(IOException){rejected=true;}Check(rejected,name);}
  static void ArchiveTests(){
   byte[] normal;using(var m=new MemoryStream()){using(var z=new ZipArchive(m,ZipArchiveMode.Create,true)){using(var entry=z.CreateEntry("SKILL.md").Open())entry.WriteByte(65);}normal=m.ToArray();}
   using(var m=new MemoryStream(normal)){ZipPreflight.Validate(m);Check(m.Position==0,"valid ZIP preflight resets stream");using(var z=new ZipArchive(m,ZipArchiveMode.Read,true))Check(z.Entries.Count==1,"valid ZIP remains readable");}
   var forged=(byte[])normal.Clone();int end=forged.Length-22;forged[end+8]=0;forged[end+10]=0;using(var m=new MemoryStream(forged))Reject(()=>ZipPreflight.Validate(m),"reject falsely declared ZIP entry count");
   forged=(byte[])normal.Clone();forged[end+4]=1;using(var m=new MemoryStream(forged))Reject(()=>ZipPreflight.Validate(m),"reject multi-volume ZIP");
   using(var m=new MemoryStream(normal,0,normal.Length-1))Reject(()=>ZipPreflight.Validate(m),"reject truncated ZIP tail");
   // Tiny valid ZIP64 central directory, with standard ZIP64 EOCD and locator.
   using(var m=new MemoryStream()){
    m.Write(normal,0,end);
    using(var w=new BinaryWriter(m,Encoding.UTF8,true)){
     w.Write(0x06064b50U);w.Write(44UL);w.Write((ushort)45);w.Write((ushort)45);w.Write(0U);w.Write(0U);w.Write(1UL);w.Write(1UL);w.Write((ulong)BitConverter.ToUInt32(normal,end+12));w.Write((ulong)BitConverter.ToUInt32(normal,end+16));
     w.Write(0x07064b50U);w.Write(0U);w.Write((ulong)end);w.Write(1U);
     w.Write(0x06054b50U);w.Write((ushort)0);w.Write((ushort)0);w.Write(UInt16.MaxValue);w.Write(UInt16.MaxValue);w.Write(UInt32.MaxValue);w.Write(UInt32.MaxValue);w.Write((ushort)0);
    }
    m.Position=0;ZipPreflight.Validate(m);Check(m.Position==0,"valid ZIP64 directory");
   }
  }
  static void ImageTests(){
   using(var bmp=new Bitmap(16,20)){
    foreach(var pair in new[]{new KeyValuePair<ImageFormat,string>(ImageFormat.Png,".png"),new KeyValuePair<ImageFormat,string>(ImageFormat.Jpeg,".jpg"),new KeyValuePair<ImageFormat,string>(ImageFormat.Gif,".gif"),new KeyValuePair<ImageFormat,string>(ImageFormat.Bmp,".bmp"),new KeyValuePair<ImageFormat,string>(ImageFormat.Tiff,".tiff")}){
     using(var m=new MemoryStream()){bmp.Save(m,pair.Key);m.Position=0;Check(ImagePreflight.IsSupported(m,pair.Value),"valid image "+pair.Value);Check(!ImagePreflight.IsSupported(m,".webp"),"reject mismatched image "+pair.Value);}
    }
   }
   byte[] jpg={255,216,255,192,0,11,8,255,255,255,255,1,1,17,0,255,217};
   using(var m=new MemoryStream(jpg))Check(!ImagePreflight.IsSupported(m,".jpg"),"reject oversized JPEG");
   byte[] webp={82,73,70,70,22,0,0,0,87,69,66,80,86,80,56,88,10,0,0,0,0,0,0,0,255,255,0,255,255,0};
   using(var m=new MemoryStream(webp)){Check(!ImagePreflight.IsSupported(m,".webp"),"reject oversized WebP");webp[24]=15;webp[25]=0;webp[27]=19;webp[28]=0;Check(ImagePreflight.IsSupported(m,".webp"),"valid WebP canvas header");}
  }
  [STAThread] public static int Main(){
   string root=Path.Combine(Path.GetTempPath(),"rocket-selftest-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
   try{
    ArchiveTests();ImageTests();
    var data=new LibraryData{categories=new System.Collections.Generic.List<Category>{new Category{id="format",name="形式化技能",mark="形"},new Category{id="custom",name="自定义分类",mark="自"}},skills=new System.Collections.Generic.List<Skill>{new Skill{id="test",category="format",history=new System.Collections.Generic.List<Revision>{new Revision{category="format"}}}}};
    Check(Desk.RenameLegacyDesignCategory(data),"rename legacy design category");
    Check(data.categories[0].name=="设计类技能"&&data.categories[0].id=="format"&&data.categories[0].mark=="设"&&data.categories[1].name=="自定义分类","preserve category identity and custom names");
    Check(data.skills[0].category=="format"&&data.skills[0].history[0].category=="format"&&!Desk.RenameLegacyDesignCategory(data),"preserve skill and history references; idempotent");
    Check(Desk.EnsureStoryboard(data)&&data.categories[2].name=="分镜技能"&&data.categories[2].id=="storyboard"&&!Desk.EnsureStoryboard(data),"create storyboard category once");
    var reel=new Category{id="reel",name="Reel 技能"};var speech=new Category{id="speech",name="口播技能"};var animation=new Category{id="animation",name="动画技能"};var storyboard=new Category{id="storyboard",name="分镜技能"};var extra=new Category{id="extra",name="自定义"};var ordered=new LibraryData{categories=new System.Collections.Generic.List<Category>{reel,speech,animation,extra,storyboard}};
    Check(Desk.OrderCategories(ordered)&&ordered.categories[0]==speech&&ordered.categories[1]==reel&&ordered.categories[2]==animation&&ordered.categories[3]==storyboard&&ordered.categories[4]==extra&&!Desk.OrderCategories(ordered),"category ordering is stable and idempotent");
    Check(Desk.PrefixOf("wy-天使")=="WY"&&Desk.PrefixOf("IG各类技能总包")=="IG"&&Desk.PrefixOf("美国生活")=="无前缀","prefix filter");
    var tagged=new Skill{name="ZQ-英国舞台",tags="自定义标签, 摄影"};
    Check(Desk.MatchesTopic(tagged,"教会舞台")&&Desk.MatchesTopic(tagged,"自定义标签")&&!Desk.MatchesTopic(tagged,"灾难场景"),"topic and custom tags");
    Check(Desk.GridColumns(1080,0,0)==4&&Desk.GridColumns(1800,0,0)==5&&Desk.GridColumns(1800,0,6)==6&&Desk.GridColumns(600,1,6)==1&&Desk.GridColumns(1800,2,6)==1,"responsive columns");
    var js=new System.Web.Script.Serialization.JavaScriptSerializer();var existing=js.Deserialize<Skill>("{\"name\":\"旧技能\"}");Check(!existing.pinned,"legacy index default pin");existing.pinned=true;Check(js.Deserialize<Skill>(js.Serialize(existing)).pinned,"pin persists");
    // Menu actions must execute after WinForms dispatch; changing the current
    // menu target cannot change an already queued operation.
    using(var owner=new System.Windows.Forms.Form()){
     var handle=owner.Handle;
     var first=new Skill{name="first"};var second=new Skill{name="second"};
     int edits=0,exports=0,details=0;
     using(var menu=new SkillActionsMenu(owner,s=>s.pinned=!s.pinned,s=>edits++,s=>exports++,s=>details++)){
      menu.SetTarget(first);
      menu.Items[0].PerformClick();
      menu.SetTarget(second);
      Check(!first.pinned&&!second.pinned,"pin action is deferred");
      System.Windows.Forms.Application.DoEvents();
      Check(first.pinned&&!second.pinned&&!menu.IsDisposed,"pin captured skill and keep reusable menu");
      menu.SetTarget(first);
      Check(menu.Items[0].Text=="取消置顶","pin menu changes to unpin");
      menu.Items[0].PerformClick();
      menu.Items[1].PerformClick();
      menu.Items[2].PerformClick();
      menu.Items[3].PerformClick();
      Check(first.pinned&&edits==0&&exports==0&&details==0,"all menu actions deferred");
      System.Windows.Forms.Application.DoEvents();
      Check(!first.pinned&&edits==1&&exports==1&&details==1&&!menu.IsDisposed,"unpin and other menu actions execute once");
     }
    }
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
    Reject(()=>SecureFiles.ValidateExport(root,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"launch.cmd")),"reject program overwrite");
    SecureFiles.ValidateExport(root,Path.Combine(Path.GetDirectoryName(root),Guid.NewGuid().ToString("N")+".zip"));Check(true,"allow ordinary export outside data");
    Check(SecureFiles.SafeExportSyntax(@"C:\temp\normal.zip"),"normal export path");
    foreach(var bad in new[]{@"C:\temp\a.zip:stream",@"C:\temp\CON.txt",@"C:\temp\a. ",@"C:\temp\..\a.zip",@"\\?\C:\temp\a.zip"})Check(!SecureFiles.SafeExportSyntax(bad),"reject path alias/device "+bad);
    Check(Desk.SafeArchiveName("folder/SKILL.md"),"valid archive path");
    foreach(var bad in new[]{"../SKILL.md","/SKILL.md","C:/SKILL.md","folder/../SKILL.md","folder//SKILL.md"})Check(!Desk.SafeArchiveName(bad),"reject malformed archive path "+bad);
    bool malformed=false;try{Vault.ValidateHeader(new Vault.Header{version=1,rounds=600000,salt="bad"});}catch(System.Security.Cryptography.CryptographicException){malformed=true;}Check(malformed,"invalid vault header");
    File.WriteAllBytes(Path.Combine(root,"skills.json"),Encoding.ASCII.GetBytes("RSV1"));Reject(()=>Vault.RequireHeaderIfEncrypted(root),"reject missing vault header");File.Delete(Path.Combine(root,"skills.json"));
    byte[] raw={1,2,3};using(var wipe=new Vault.WipingMemoryStream(raw)){}Check(raw[0]==0&&raw[1]==0&&raw[2]==0,"wipe decrypted buffer");
    byte[] png={137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82,0,1,0,0,0,1,0,0};using(var image=new MemoryStream(png))Check(!ImagePreflight.IsSupported(image,".png"),"reject oversized PNG header");
    // Vault integration test: standard library crypto, password/recovery wrapping,
    // authentication before output, different IVs, tampering and path substitution.
    string secret="test-only-password-"+Guid.NewGuid().ToString("N"),recovery;
    using(var vault=Vault.Create(secret,out recovery)){
     byte[] payload=Encoding.UTF8.GetBytes("测试技能"+new string('x',100000));byte[] encrypted,second;
     using(var m=new MemoryStream()){vault.Seal(m,"index",o=>o.Write(payload,0,payload.Length));encrypted=m.ToArray();}
     using(var m=new MemoryStream()){vault.Seal(m,"index",o=>o.Write(payload,0,payload.Length));second=m.ToArray();}
     Check(Convert.ToBase64String(encrypted)!=Convert.ToBase64String(second),"random IV");
     foreach(bool recover in new[]{false,true})using(var unlocked=Vault.Unlock(vault.Metadata,recover?recovery:secret,recover))using(var src=new MemoryStream(encrypted))using(var dst=new MemoryStream()){
      unlocked.Open(src,dst,"index",payload.Length);Check(Convert.ToBase64String(dst.ToArray())==Convert.ToBase64String(payload),"unlock and decrypt "+recover);
     }
     bool bad=false;try{using(var unlocked=Vault.Unlock(vault.Metadata,"bad password",false)){} }catch(System.Security.Cryptography.CryptographicException){bad=true;}Check(bad,"reject wrong password");
     foreach(bool wrongPath in new[]{false,true}){
      byte[] damaged=(byte[])encrypted.Clone();if(!wrongPath)damaged[40]^=1;
      using(var src=new MemoryStream(damaged))using(var dst=new MemoryStream()){bad=false;try{vault.Open(src,dst,wrongPath?"asset/other":"index",payload.Length);}catch(System.Security.Cryptography.CryptographicException){bad=true;}Check(bad&&dst.Length==0,"reject changed ciphertext/context before output");}
     }
     using(var m=new MemoryStream()){vault.Seal(m,"empty",o=>{});m.Position=0;using(var dst=new MemoryStream()){vault.Open(m,dst,"empty",0);Check(dst.Length==0,"empty encrypted file");}}
    }
    Console.WriteLine("All security helper tests passed.");return 0;
   }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}finally{try{Directory.Delete(root,true);}catch{}}
  }
 }
}
