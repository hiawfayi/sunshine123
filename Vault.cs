using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Drawing;
using System.Web.Script.Serialization;
using System.Reflection;

namespace RocketSkillDesk {
 // RSDV1: AES-256-CBC + HMAC-SHA256 (encrypt then MAC). Independent keys
 // derived from a random 256-bit master key. Path/context bound to authentication.
 internal sealed class Vault : IDisposable {
  const int Rounds=600000;
  const string HeaderName="vault.json";
  const int Overhead=4+16+32;
  static readonly byte[] Magic=Encoding.ASCII.GetBytes("RSV1");
  byte[] key;
  public static Vault Active;
  public static string HeaderPath(string root){return Path.Combine(root,HeaderName);}
  public class Header {public int version{get;set;} public int rounds{get;set;} public string salt{get;set;} public string passwordWrap{get;set;} public string recoveryWrap{get;set;}}
  public Header Metadata{get;private set;}
  Vault(byte[] master,Header meta){key=master;Metadata=meta;}
  public void Dispose(){if(key!=null){Array.Clear(key,0,key.Length);key=null;}}
  static byte[] Random(int n){var b=new byte[n];using(var r=RandomNumberGenerator.Create())r.GetBytes(b);return b;}
  static byte[] Kdf(string password,byte[] salt) {
   // Use Framework's standard PBKDF2-HMAC-SHA256 constructor if available.
   // Reflection keeps the plain (non-vault) app compatible on older Frameworks.
   var t=typeof(Rfc2898DeriveBytes).Assembly.GetType("System.Security.Cryptography.HashAlgorithmName");
   if(t==null)t=Type.GetType("System.Security.Cryptography.HashAlgorithmName");
   if(t==null)throw new PlatformNotSupportedException("加密库需要 .NET Framework 4.7.2 或更高版本。");
   var ctor=typeof(Rfc2898DeriveBytes).GetConstructor(new[]{typeof(string),typeof(byte[]),typeof(int),t});
   if(ctor==null)throw new PlatformNotSupportedException("加密库需要 .NET Framework 4.7.2 或更高版本。");
   object algo=Activator.CreateInstance(t,new object[]{"SHA256"});
   using(var k=(Rfc2898DeriveBytes)ctor.Invoke(new object[]{password,salt,Rounds,algo}))return k.GetBytes(32);
  }
  static byte[] Subkey(byte[] master,string label){using(var h=new HMACSHA256(master))return h.ComputeHash(Encoding.UTF8.GetBytes("RocketSkillDesk/vault/v1/"+label));}
  static byte[] Associated(string ctx){return Encoding.UTF8.GetBytes("RocketSkillDesk/vault/v1/"+ctx+"\0");}
  static void WriteMac(Stream output,HMACSHA256 h,byte[] data,int off,int len){h.TransformBlock(data,off,len,data,off);output.Write(data,off,len);}
  sealed class MacSink:Stream {
   readonly Stream dst;readonly HMACSHA256 h;
   public MacSink(Stream d,HMACSHA256 mac){dst=d;h=mac;}
   public override bool CanRead{get{return false;}}public override bool CanSeek{get{return false;}}public override bool CanWrite{get{return true;}}
   public override long Length{get{throw new NotSupportedException();}}public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
   public override void Flush(){dst.Flush();}
   public override void Write(byte[] b,int offset,int count){WriteMac(dst,h,b,offset,count);}
   public override int Read(byte[] b,int o,int n){throw new NotSupportedException();}public override long Seek(long o,SeekOrigin s){throw new NotSupportedException();}public override void SetLength(long n){throw new NotSupportedException();}
  }
  public void Seal(Stream output,string context,Action<Stream> plainWriter){
   byte[] enc=Subkey(key,"aes"),mac=Subkey(key,"hmac"),iv=Random(16),ad=Associated(context);
   try{using(var aes=Aes.Create())using(var h=new HMACSHA256(mac)){
    aes.Key=enc;aes.IV=iv;aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;
    h.TransformBlock(ad,0,ad.Length,ad,0);WriteMac(output,h,Magic,0,Magic.Length);WriteMac(output,h,iv,0,iv.Length);
    using(var sink=new MacSink(output,h))using(var crypto=new CryptoStream(sink,aes.CreateEncryptor(),CryptoStreamMode.Write)){plainWriter(crypto);crypto.FlushFinalBlock();}
    h.TransformFinalBlock(new byte[0],0,0);output.Write(h.Hash,0,32);
   }}finally{Array.Clear(enc,0,enc.Length);Array.Clear(mac,0,mac.Length);}
  }
  static byte[] ReadExact(Stream s,int len){var b=new byte[len];int offset=0;while(offset<len){int got=s.Read(b,offset,len-offset);if(got<=0)throw new IOException("加密文件不完整。");offset+=got;}return b;}
  static bool Equal(byte[] a,byte[] b){if(a.Length!=b.Length)return false;int d=0;for(int i=0;i<a.Length;i++)d|=a[i]^b[i];return d==0;}
  // Authenticate the entire ciphertext before giving any plaintext to the caller.
  // A FileShare.Read handle prevents other programs from changing it between the passes.
  public void Open(Stream source,Stream output,string context,long max){
   if(!source.CanSeek)throw new IOException("加密数据必须可随机读取。");
   long start=source.Position,len=source.Length-start,body=len-Overhead;
   if(max<0||body<16||body%16!=0||body-16>max)throw new IOException("加密文件长度无效。");
   byte[] magic=ReadExact(source,4),iv=ReadExact(source,16);
   if(!Equal(magic,Magic))throw new IOException("文件不是有效的加密数据。");
   byte[] enc=Subkey(key,"aes"),mac=Subkey(key,"hmac"),ad=Associated(context),buf=new byte[81920];
   try{using(var h=new HMACSHA256(mac)){
    h.TransformBlock(ad,0,ad.Length,ad,0);h.TransformBlock(magic,0,magic.Length,magic,0);h.TransformBlock(iv,0,iv.Length,iv,0);
    long left=body;while(left>0){int n=source.Read(buf,0,(int)Math.Min(left,buf.Length));if(n<=0)throw new IOException("加密文件不完整。");h.TransformBlock(buf,0,n,buf,0);left-=n;}
    h.TransformFinalBlock(new byte[0],0,0);if(!Equal(h.Hash,ReadExact(source,32)))throw new CryptographicException("密码错误或加密文件已损坏。");
   }
   // Keep the caller's output stream open; decryption via TransformBlock.
   source.Position=start+20;
   using(var aes=Aes.Create()){
    aes.Key=enc;aes.IV=iv;aes.Mode=CipherMode.CBC;aes.Padding=PaddingMode.PKCS7;
    using(var dec=aes.CreateDecryptor()){
     long left=body,written=0;var plain=new byte[buf.Length];try{
      while(left>16){int n=(int)Math.Min(left-16,buf.Length);byte[] block=ReadExact(source,n);int got=dec.TransformBlock(block,0,n,plain,0);written+=got;if(written>max)throw new IOException("数据超过限制。");output.Write(plain,0,got);left-=n;}
      var last=ReadExact(source,16);byte[] tail=dec.TransformFinalBlock(last,0,last.Length);try{written+=tail.Length;if(written>max)throw new IOException("数据超过限制。");output.Write(tail,0,tail.Length);}finally{Array.Clear(tail,0,tail.Length);}
     }finally{Array.Clear(plain,0,plain.Length);}
    }
   }}finally{Array.Clear(enc,0,enc.Length);Array.Clear(mac,0,mac.Length);Array.Clear(buf,0,buf.Length);}
  }
  public void OpenFile(string path,Stream output,string context,long max){
   if(!SecureFiles.ExistsNoLink(path))throw new FileNotFoundException("加密文件不存在。");
   using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))Open(input,output,context,max);
  }
  internal sealed class WipingMemoryStream : MemoryStream {
   readonly byte[] data;
   public WipingMemoryStream(byte[] bytes):base(bytes,false){data=bytes;}
   protected override void Dispose(bool disposing){if(disposing)Array.Clear(data,0,data.Length);base.Dispose(disposing);}
  }
  public byte[] ReadBytes(string path,string context,long max){using(var b=new MemoryStream()){try{OpenFile(path,b,context,max);return b.ToArray();}finally{var buffer=b.GetBuffer();Array.Clear(buffer,0,buffer.Length);}}}
  string Wrap(byte[] wrapping,string ctx){using(var w=new Vault(wrapping,null))using(var outp=new MemoryStream()){w.Seal(outp,ctx,s=>s.Write(key,0,key.Length));return Convert.ToBase64String(outp.ToArray());}}
  static Vault Unwrap(Header h,byte[] wrapping,string value,string ctx){
   using(var w=new Vault(wrapping,null))using(var src=new MemoryStream(Convert.FromBase64String(value)))using(var dst=new MemoryStream()){try{w.Open(src,dst,ctx,32);byte[] master=dst.ToArray();if(master.Length!=32){Array.Clear(master,0,master.Length);throw new CryptographicException("密钥格式无效。");}return new Vault(master,h);}finally{var buffer=dst.GetBuffer();Array.Clear(buffer,0,buffer.Length);}}
  }
  public static Vault Create(string password,out string recovery){
   if(password==null||password.Length<12||password.Length>1024)throw new ArgumentException("密码至少12位，建议使用长而唯一的密码。");
   byte[] salt=Random(24),derived=Kdf(password,salt),r=null;
   var h=new Header{version=1,rounds=Rounds,salt=Convert.ToBase64String(salt)};var instance=new Vault(Random(32),h);
   try{r=Random(32);recovery=Convert.ToBase64String(r);h.passwordWrap=instance.Wrap(derived,"password-key");h.recoveryWrap=instance.Wrap(r,"recovery-key");return instance;}
   catch{instance.Dispose();throw;}finally{Array.Clear(derived,0,derived.Length);if(r!=null)Array.Clear(r,0,r.Length);}
  }
  internal static void ValidateHeader(Header h){
   if(h==null||h.version!=1||h.rounds!=Rounds)throw new CryptographicException("加密库格式无效。");
   try{
    if(h.salt==null||Convert.FromBase64String(h.salt).Length!=24)throw new CryptographicException("加密库盐无效。");
    foreach(string value in new[]{h.passwordWrap,h.recoveryWrap}){
     if(value==null)throw new CryptographicException("加密库密钥封装无效。");
     byte[] blob=Convert.FromBase64String(value);
     if(blob.Length!=100||!blob.Take(4).SequenceEqual(Magic))throw new CryptographicException("加密库密钥封装无效。");
    }
   }catch(FormatException){throw new CryptographicException("加密库编码无效。");}
  }
  internal static void RequireHeaderIfEncrypted(string root){
   string index=Path.Combine(root,"skills.json");
   if(SecureFiles.ExistsNoLink(index)){using(var input=new FileStream(index,FileMode.Open,FileAccess.Read,FileShare.Read)){var prefix=new byte[4];if(input.Read(prefix,0,4)==4&&Equal(prefix,Magic))throw new IOException("加密库缺少 vault.json，请从备份恢复，不要创建新库。");}}
   else {string assets=Path.Combine(root,"assets");if(SecureFiles.ExistsNoLink(assets)){SecureFiles.CheckDirectory(assets);if(Directory.EnumerateFileSystemEntries(assets).Any())throw new IOException("技能库缺少索引且仍有附件，请恢复备份。");}}
  }
  public static Vault Unlock(Header h,string secret,bool recovery){
   ValidateHeader(h);if(String.IsNullOrEmpty(secret)||secret.Length>1024)throw new CryptographicException("密钥或库格式无效。");
   byte[] salt=Convert.FromBase64String(h.salt);if(salt.Length!=24)throw new CryptographicException("库格式无效。");
   byte[] wrapChoice=recovery?Convert.FromBase64String(secret.Trim()):Kdf(secret,salt);
   if(wrapChoice.Length!=32){Array.Clear(wrapChoice,0,wrapChoice.Length);throw new CryptographicException("密钥格式无效。");}
   try{return Unwrap(h,wrapChoice,recovery?h.recoveryWrap:h.passwordWrap,recovery?"recovery-key":"password-key");}finally{Array.Clear(wrapChoice,0,wrapChoice.Length);}
  }
  public string HeaderText(){return new JavaScriptSerializer().Serialize(Metadata);}
  public static bool UnlockIfNeeded(string root){
   string path=HeaderPath(root);if(!SecureFiles.ExistsNoLink(path)){RequireHeaderIfEncrypted(root);return PasswordGate.Unlock(root);}
   var header=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=16}.Deserialize<Header>(SecureFiles.ReadText(path,16384));ValidateHeader(header);
   using(var f=new Form{Text="解锁加密技能库",Size=new Size(480,250),StartPosition=FormStartPosition.CenterScreen,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Paper,Font=Theme.Font(10)}){
    var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20,12,20,8)};f.Controls.Add(p);
    p.Controls.Add(Theme.Label("请输入发布密码",17,true));p.Controls.Add(Theme.Label("技能正文、图片和附件已加密。",10,false,Theme.Muted));
    var secret=Theme.Text();secret.Dock=DockStyle.None;secret.Width=410;secret.UseSystemPasswordChar=true;secret.MaxLength=1024;p.Controls.Add(secret);
    var recovery=new CheckBox{Text="改用恢复密钥",AutoSize=true};p.Controls.Add(recovery);
    var btn=Theme.Button("解锁",(o,e)=>{try{f.UseWaitCursor=true;Active=Unlock(header,secret.Text,recovery.Checked);f.DialogResult=DialogResult.OK;}catch(PlatformNotSupportedException ex){MessageBox.Show(f,ex.Message);}catch(Exception){System.Threading.Thread.Sleep(800);MessageBox.Show(f,"密码或恢复密钥不正确，或库已损坏。");secret.Clear();secret.Focus();}finally{f.UseWaitCursor=false;}},true);p.Controls.Add(btn);f.AcceptButton=btn;
    bool unlocked=f.ShowDialog()==DialogResult.OK;secret.Clear();return unlocked;
   }
  }
  public static Vault PromptNew(Form owner){
   string pw=null;
   using(var f=new Form{Text="设置发布密码",Size=new Size(500,285),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Paper,Font=Theme.Font(10)}){
    var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(18,10,18,8)};f.Controls.Add(p);
    p.Controls.Add(Theme.Label("创建加密发布包",17,true));p.Controls.Add(Theme.Label("设置至少12位的强密码；对方下载后以此解锁。",10,false,Theme.Muted));
    var a=Theme.Text();var b=Theme.Text();foreach(var box in new[]{a,b}){box.Dock=DockStyle.None;box.Width=435;box.MaxLength=1024;box.UseSystemPasswordChar=true;}p.Controls.Add(Theme.Label("发布密码"));p.Controls.Add(a);p.Controls.Add(Theme.Label("再次输入"));p.Controls.Add(b);
    var ok=Theme.Button("生成",(o,e)=>{if(a.Text.Length<12||a.Text!=b.Text){MessageBox.Show(f,"密码至少12位，并确认两次一致。");return;}pw=a.Text;f.DialogResult=DialogResult.OK;},true);p.Controls.Add(ok);f.AcceptButton=ok;bool accepted=f.ShowDialog(owner)==DialogResult.OK;a.Clear();b.Clear();if(!accepted)return null;
   }
   string code;Vault result=Create(pw,out code);pw=null;
   try{using(var f=new Form{Text="请保存恢复密钥",Size=new Size(550,265),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Paper,Font=Theme.Font(10),MaximizeBox=false,MinimizeBox=false}){
    var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(18,13,18,8)};f.Controls.Add(p);
    p.Controls.Add(Theme.Label("恢复密钥（仅本次显示）",16,true));p.Controls.Add(Theme.Label("单独保存，勿放在发布包或发给下载者。",10,false,Theme.Muted));
    var box=Theme.Text(code);box.ReadOnly=true;box.Dock=DockStyle.None;box.Width=485;p.Controls.Add(box);
    var copy=Theme.Button("复制恢复密钥",(o,e)=>{try{Clipboard.SetText(code);}catch(Exception x){MessageBox.Show(f,x.Message);}});p.Controls.Add(copy);
    var check=new CheckBox{Text="我已妥善保存，理解密码和密钥都丢失将无法恢复",AutoSize=true};p.Controls.Add(check);
    var ok=Theme.Button("继续",(o,e)=>{if(check.Checked)f.DialogResult=DialogResult.OK;},true);ok.Enabled=false;check.CheckedChanged+=(o,e)=>ok.Enabled=check.Checked;p.Controls.Add(ok);
    if(f.ShowDialog(owner)==DialogResult.OK)return result;
   }}catch{result.Dispose();throw;}result.Dispose();return null;
  }
 }
}
