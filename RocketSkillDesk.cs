using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace RocketSkillDesk {
 public class Category { public string id {get;set;} public string name {get;set;} public string color {get;set;} public string mark {get;set;} }
 public class Asset { public string name {get;set;} public string path {get;set;} }
 public class Revision { public string name {get;set;} public string category {get;set;} public string version {get;set;} public string content {get;set;} public string notes {get;set;} public string tags {get;set;} public string cloud {get;set;} public string quality {get;set;} public int rating {get;set;} public string updated {get;set;} public List<Asset> images {get;set;} public List<Asset> files {get;set;} public int cover {get;set;} }
 public class Skill : Revision { public string id {get;set;} public string created {get;set;} public bool favorite {get;set;} public bool pinned {get;set;} public string lastUsed {get;set;} public int useCount {get;set;} public List<Revision> history {get;set;} }
 public class LibraryData { public List<Category> categories {get;set;} public List<Skill> skills {get;set;} public int schemaVersion {get;set;} }
 static class SecureFiles {
 public const long MaxIndex=64L*1024*1024, MaxLegacy=128L*1024*1024, MaxAsset=2L*1024*1024*1024, MaxRestore=20L*1024*1024*1024;
 public const int MaxEntries=50000;
 static bool CheckNode(string path){
  try{var a=File.GetAttributes(path);if((a&FileAttributes.ReparsePoint)!=0)throw new IOException("不允许使用重解析点或符号链接："+Path.GetFileName(path));return true;}
  catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
 }
 public static bool ExistsNoLink(string path){
  string full=Path.GetFullPath(path),parent=Path.GetDirectoryName(full);
  while(!String.IsNullOrEmpty(parent)){CheckNode(parent);parent=Path.GetDirectoryName(parent);}
  return CheckNode(full);
 }
 public static void CheckDirectory(string path){if(!ExistsNoLink(path)||(File.GetAttributes(path)&FileAttributes.Directory)==0)throw new IOException("数据目录无效。");}
 public static bool ValidAssetName(string name){return !String.IsNullOrEmpty(name)&&Regex.IsMatch(name,@"\A[0-9a-fA-F]{32}(?:\.[a-zA-Z0-9_-]{1,11})?\z",RegexOptions.CultureInvariant);}
 public static string AssetExtension(string name){string ext=Path.GetExtension(name);return ext!=null&&Regex.IsMatch(ext,@"\A\.[a-zA-Z0-9_-]{1,11}\z")?ext:"";}
 public static string ReadText(string path,long max){
  if(!ExistsNoLink(path))throw new FileNotFoundException("文件不存在。");using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){if(fs.Length>max)throw new IOException("文件超过安全大小限制："+Path.GetFileName(path));using(var ms=new MemoryStream()){CopyBounded(fs,ms,max,fs.Length);ms.Position=0;using(var sr=new StreamReader(ms,Encoding.UTF8,true))return sr.ReadToEnd();}}
 }
 public static void CopyBounded(Stream input,Stream output,long max,long expected){
  if(expected<0||expected>max)throw new IOException("文件超过安全大小限制。");
  var buf=new byte[81920];try{long n=0;int got;while((got=input.Read(buf,0,buf.Length))>0){n+=got;if(n>max||n>expected)throw new IOException("实际文件大小超过声明限制。");output.Write(buf,0,got);}if(n!=expected)throw new IOException("文件实际大小与声明不一致。");}finally{Array.Clear(buf,0,buf.Length);}
 }
 public static void AtomicWrite(string target,Action<string> write,string backup=null){
  string dir=Path.GetDirectoryName(Path.GetFullPath(target));CheckDirectory(dir);ExistsNoLink(target);if(backup!=null)ExistsNoLink(backup);
  string temp=Path.Combine(dir,".rocket-"+Guid.NewGuid().ToString("N")+".tmp");
  try{write(temp);if(!ExistsNoLink(temp))throw new IOException("未生成文件。");if(ExistsNoLink(target))File.Replace(temp,target,backup,true);else File.Move(temp,target);}finally{if(ExistsNoLink(temp))File.Delete(temp);}
 }
 public static void WriteTextNew(string path,string txt,bool bom=false){using(var fs=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var sw=new StreamWriter(fs,new UTF8Encoding(bom)))sw.Write(txt);}
 public static bool IsInside(string dir,string file){string root=Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;return Path.GetFullPath(file).StartsWith(root,StringComparison.OrdinalIgnoreCase);}
 internal static bool SafeExportSyntax(string target){
  if(String.IsNullOrWhiteSpace(target)||target.Any(Char.IsControl))return false;
  string t=target.Replace('/','\\');
  if(t.StartsWith(@"\\?\",StringComparison.Ordinal)||t.StartsWith(@"\\.\",StringComparison.Ordinal))return false;
  bool drive=t.Length>=3&&Char.IsLetter(t[0])&&t[1]==':'&&t[2]=='\\';
  if(!drive&&!t.StartsWith(@"\\",StringComparison.Ordinal))return false;
  string rest=drive?t.Substring(3):t.Substring(2);
  if(rest.IndexOf(':')>=0)return false;
  var segments=rest.Split('\\');
  foreach(var part in segments){
   if(String.IsNullOrEmpty(part)||part=="."||part==".."||part.EndsWith(".")||part.EndsWith(" ")||part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return false;
   string stem=part.Split('.')[0].TrimEnd().ToUpperInvariant();
   if(Regex.IsMatch(stem,@"\A(?:CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|COM[1-9¹²³]|LPT[1-9¹²³])\z"))return false;
  }
  return drive||segments.Length>=3;
 }
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
 static extern uint GetLongPathName(string shortPath,StringBuilder longPath,uint capacity);
 static string CanonicalExisting(string path){
  string full=Path.GetFullPath(path);if(!ExistsNoLink(full))throw new IOException("路径不存在。");
  var buffer=new StringBuilder(32768);uint n=GetLongPathName(full,buffer,(uint)buffer.Capacity);
  if(n==0||n>=buffer.Capacity)throw new IOException("无法安全解析目标路径。");
  string expanded=Path.GetFullPath(buffer.ToString());ExistsNoLink(expanded);return expanded;
 }
 internal static bool IsProgramFile(string filename){
  return new[]{"RocketSkillDesk.cs","UpdateChecker.cs","HolidayRibbon.cs","Vault.cs","SecurityTests.cs","RocketSkillDesk.ico","launch.cmd","test-security.cmd","README.md","使用说明.txt","加密发布说明.txt"}.Contains(filename,StringComparer.OrdinalIgnoreCase)||Regex.IsMatch(filename,@"\ARocketSkillDesk(?:_v[0-9.]+)?\.exe(?:\.config)?\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant)||Path.GetExtension(filename).Equals(".dll",StringComparison.OrdinalIgnoreCase);
 }
 public static void ValidateExport(string root,string target){
  if(!SafeExportSyntax(target))throw new IOException("导出路径无效（禁止设备名、数据流及路径别名）。");
  string full=Path.GetFullPath(target),data=CanonicalExisting(root),folder=CanonicalExisting(Path.GetDirectoryName(full));
  string resolved=ExistsNoLink(full)?CanonicalExisting(full):Path.Combine(folder,Path.GetFileName(full));
  if(IsInside(data,resolved)||String.Equals(data,resolved,StringComparison.OrdinalIgnoreCase))throw new IOException("请导出到技能库数据目录外。");
  string program=CanonicalExisting(AppDomain.CurrentDomain.BaseDirectory);
  if(String.Equals(program.TrimEnd(Path.DirectorySeparatorChar),Path.GetDirectoryName(resolved).TrimEnd(Path.DirectorySeparatorChar),StringComparison.OrdinalIgnoreCase)&&IsProgramFile(Path.GetFileName(resolved)))throw new IOException("不能覆盖火箭技能台程序文件，请选择其他目录。");
 }
 }
 static class Program {
 [STAThread] static void Main() {
  Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
  try { string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"技能库数据");Directory.CreateDirectory(root);SecureFiles.CheckDirectory(root);string lockPath=Path.Combine(root,".running-lock");SecureFiles.ExistsNoLink(lockPath);using(var instance=new FileStream(lockPath,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){if(!Vault.UnlockIfNeeded(root))return;try{Application.Run(new Desk());}finally{if(Vault.Active!=null){Vault.Active.Dispose();Vault.Active=null;}}} } catch(Exception ex) { MessageBox.Show("无法启动火箭技能台：\n"+ex.Message,"火箭技能台",MessageBoxButtons.OK,MessageBoxIcon.Error); }
 }
 }
 // Validate the bounded central-directory structure before ZipArchive creates
 // entry objects. Accept normal single-volume ZIP and ZIP64 without extracting.
 static class ZipPreflight {
  const long MaxDirectory=64L*1024*1024;
  static void Read(Stream s,byte[] b,int count){int pos=0;while(pos<count){int n=s.Read(b,pos,count-pos);if(n<=0)throw new IOException("ZIP 元数据不完整。");pos+=n;}}
  static long UInt64Position(byte[] b,int pos){ulong n=BitConverter.ToUInt64(b,pos);if(n>Int64.MaxValue)throw new IOException("ZIP64 元数据超限。");return (long)n;}
  static void Fail(){throw new IOException("ZIP 目录格式无效或超过安全限制。");}
  internal static void Validate(Stream s){
   if(!s.CanSeek||s.Position!=0||s.Length<22)Fail();
   try{
    int tailSize=(int)Math.Min(s.Length,65557L);long tailStart=s.Length-tailSize;var tail=new byte[tailSize];s.Position=tailStart;Read(s,tail,tailSize);
    int e=-1;for(int i=tailSize-22;i>=0;i--)if(BitConverter.ToUInt32(tail,i)==0x06054b50U){e=i;break;}
    if(e<0||e+22+BitConverter.ToUInt16(tail,e+20)!=tailSize)Fail();
    if(BitConverter.ToUInt16(tail,e+4)!=0||BitConverter.ToUInt16(tail,e+6)!=0)Fail();
    long count=BitConverter.ToUInt16(tail,e+10),diskCount=BitConverter.ToUInt16(tail,e+8),size=BitConverter.ToUInt32(tail,e+12),offset=BitConverter.ToUInt32(tail,e+16),end=tailStart+e;
    bool zip64=count==65535||diskCount==65535||size==UInt32.MaxValue||offset==UInt32.MaxValue;
    if(zip64){
     if(end<20)Fail();var loc=new byte[20];s.Position=end-20;Read(s,loc,20);
     if(BitConverter.ToUInt32(loc,0)!=0x07064b50U||BitConverter.ToUInt32(loc,4)!=0||BitConverter.ToUInt32(loc,16)!=1)Fail();
     long record=UInt64Position(loc,8);if(record>end-20-56)Fail();var z=new byte[56];s.Position=record;Read(s,z,56);
     if(BitConverter.ToUInt32(z,0)!=0x06064b50U||UInt64Position(z,4)<44||UInt64Position(z,4)!=end-20-record-12||BitConverter.ToUInt32(z,16)!=0||BitConverter.ToUInt32(z,20)!=0)Fail();
     long actualCount=UInt64Position(z,32),actualDisk=UInt64Position(z,24),actualSize=UInt64Position(z,40),actualOffset=UInt64Position(z,48);
     if((count!=65535&&count!=actualCount)||(diskCount!=65535&&diskCount!=actualDisk)||(size!=UInt32.MaxValue&&size!=actualSize)||(offset!=UInt32.MaxValue&&offset!=actualOffset))Fail();
     count=actualCount;diskCount=actualDisk;size=actualSize;offset=actualOffset;end=record;
    }
    if(count!=diskCount||count>SecureFiles.MaxEntries||size>MaxDirectory||offset>end||size!=end-offset)Fail();
    long directoryEnd=offset+size;s.Position=offset;var header=new byte[46];long actual=0;
    while(s.Position<directoryEnd){
     long remaining=directoryEnd-s.Position;if(remaining<4)Fail();Read(s,header,4);
     uint sig=BitConverter.ToUInt32(header,0);s.Position-=4;
     if(sig==0x05054b50U){if(remaining<6)Fail();Read(s,header,6);if(6L+BitConverter.ToUInt16(header,4)!=remaining)Fail();s.Position=directoryEnd;break;}
     if(sig!=0x02014b50U||remaining<46||++actual>SecureFiles.MaxEntries||actual>count)Fail();
     Read(s,header,46);long variable=(long)BitConverter.ToUInt16(header,28)+BitConverter.ToUInt16(header,30)+BitConverter.ToUInt16(header,32);
     if(variable>remaining-46||BitConverter.ToUInt16(header,34)!=0)Fail();s.Position+=variable;
    }
    if(actual!=count)Fail();
   }finally{s.Position=0;}
  }
 }
 static class ImagePreflight {
  internal const long MaxPixels=40000000L;
  internal const long MaxBytes=40L*1024*1024;
  static uint BE(byte[] b,int p){return ((uint)b[p]<<24)|((uint)b[p+1]<<16)|((uint)b[p+2]<<8)|b[p+3];}
  static uint LE(byte[] b,int p){return BitConverter.ToUInt32(b,p);}
  static int U16(byte[] b,int p,bool le){return le?b[p]+256*b[p+1]:256*b[p]+b[p+1];}
  static uint U32(byte[] b,int p,bool le){return le?LE(b,p):BE(b,p);}
  static int U24(byte[] b,int p){return b[p]+256*b[p+1]+65536*b[p+2];}
  internal static bool Dimensions(long w,long h){return w>0&&h>0&&w<=MaxPixels&&h<=MaxPixels&&w*h<=MaxPixels;}
  static bool ReadAt(Stream s,long pos,byte[] b,int n){if(pos<0||n<0||pos>s.Length-n)return false;s.Position=pos;int got=0;while(got<n){int r=s.Read(b,got,n-got);if(r<=0)return false;got+=r;}return true;}
  static bool Four(byte[] b,int p,string magic){return b[p]==magic[0]&&b[p+1]==magic[1]&&b[p+2]==magic[2]&&b[p+3]==magic[3];}
  static bool Jpeg(Stream s){
   var b=new byte[8];long p=2;int segments=0;
   while(p<s.Length&&++segments<=65536){
    if(!ReadAt(s,p,b,1)||b[0]!=255)return false;int padding=0;do{p++;if(++padding>4096||!ReadAt(s,p,b,1))return false;}while(b[0]==255);
    int marker=b[0];p++;if(marker==0||marker==0xd9||marker==0xda||marker==0xd8)return false;
    if(marker==1||(marker>=0xd0&&marker<=0xd7))continue;
    if(!ReadAt(s,p,b,2))return false;int size=U16(b,0,false);if(size<2||p>s.Length-size)return false;
    bool sof=marker>=0xc0&&marker<=0xcf&&marker!=0xc4&&marker!=0xc8&&marker!=0xcc;
    if(sof){if(size<8||!ReadAt(s,p+2,b,6))return false;int components=b[5];return components>0&&size>=8+3*components&&Dimensions(U16(b,3,false),U16(b,1,false));}
    p+=size;
   }return false;
  }
  static bool WebP(Stream s,byte[] b){
   long end=8L+LE(b,4);if(end!=s.Length||end<20)return false;
   if(!ReadAt(s,12,b,8))return false;long size=LE(b,4);if(size>end-20)return false;
   bool extended=Four(b,0,"VP8X"),lossless=Four(b,0,"VP8L"),lossy=Four(b,0,"VP8 ");
   if(extended)return size==10&&ReadAt(s,20,b,10)&&Dimensions(1+U24(b,4),1+U24(b,7));
   if(lossless){if(size<5||!ReadAt(s,20,b,5)||b[0]!=0x2f)return false;uint bits=LE(b,1);return Dimensions(1+(bits&0x3fff),1+((bits>>14)&0x3fff));}
   if(lossy)return size>=10&&ReadAt(s,20,b,10)&&(b[0]&1)==0&&b[3]==0x9d&&b[4]==1&&b[5]==0x2a&&Dimensions(U16(b,6,true)&0x3fff,U16(b,8,true)&0x3fff);
   return false;
  }
  static bool Tiff(Stream s,byte[] b,bool le){
   if(U16(b,2,le)!=42)return false;long next=U32(b,4,le);var seen=new HashSet<long>();int pages=0,totalEntries=0;
   while(next!=0){
    if(next<8||!seen.Add(next)||++pages>256||!ReadAt(s,next,b,2))return false;int entries=U16(b,0,le);if(entries<1||entries>4096||(totalEntries+=entries)>32768||next>s.Length-6L-12L*entries)return false;
    long w=0,h=0;for(int i=0;i<entries;i++){if(!ReadAt(s,next+2L+12L*i,b,12))return false;int tag=U16(b,0,le);if(tag!=256&&tag!=257)continue;int type=U16(b,2,le);if(U32(b,4,le)!=1||(type!=3&&type!=4))return false;long dim=type==3?(long)U16(b,8,le):U32(b,8,le);if(tag==256){if(w!=0)return false;w=dim;}else{if(h!=0)return false;h=dim;}}
    if(!Dimensions(w,h)||!ReadAt(s,next+2L+12L*entries,b,4))return false;next=U32(b,0,le);
   }return pages>0;
  }
  internal static bool IsSupported(Stream source,string extension){
   if(!source.CanSeek||source.Length<8||source.Length>MaxBytes)return false;string ext=(extension??"").ToLowerInvariant();var b=new byte[32];int n=(int)Math.Min(source.Length,b.Length);
   try{
    if(!ReadAt(source,0,b,n))return false;
    if(ext==".png")return n>=24&&b[0]==137&&Four(b,1,"PNG\r")&&b[5]==10&&b[6]==26&&b[7]==10&&BE(b,8)==13&&Four(b,12,"IHDR")&&Dimensions(BE(b,16),BE(b,20));
    if(ext==".gif")return n>=10&&Four(b,0,"GIF8")&&(b[4]==55||b[4]==57)&&b[5]==97&&Dimensions(U16(b,6,true),U16(b,8,true));
    if(ext==".bmp"){
     if(n<18||b[0]!=66||b[1]!=77)return false;uint dib=LE(b,14);
     if(dib==12)return n>=22&&Dimensions(U16(b,18,true),U16(b,20,true));
     return dib>=40&&n>=26&&Dimensions(BitConverter.ToInt32(b,18),Math.Abs((long)BitConverter.ToInt32(b,22)));
    }
    if(ext==".jpg"||ext==".jpeg")return b[0]==255&&b[1]==216&&Jpeg(source);
    if(ext==".webp")return n>=20&&Four(b,0,"RIFF")&&Four(b,8,"WEBP")&&WebP(source,b);
    if(ext==".tif"||ext==".tiff")return ((b[0]==73&&b[1]==73)||(b[0]==77&&b[1]==77))&&Tiff(source,b,b[0]==73);
    return false;
   }catch(IOException){return false;}finally{source.Position=0;}
  }
 }
 static class Theme {
 public static Color Pine=ColorTranslator.FromHtml("#1B5146"), PineDark=ColorTranslator.FromHtml("#123B35"), Berry=ColorTranslator.FromHtml("#A43C4F"), Gold=ColorTranslator.FromHtml("#D8B877"), Paper=ColorTranslator.FromHtml("#F7F5EF"), Ink=ColorTranslator.FromHtml("#213D36"), Muted=ColorTranslator.FromHtml("#6C7B74"), Line=ColorTranslator.FromHtml("#DFE5DB"), White=Color.White, Pale=ColorTranslator.FromHtml("#E5F0E9");
 public static Font Font(float sz, bool bold=false){return new Font("Microsoft YaHei UI",sz,bold?FontStyle.Bold:FontStyle.Regular);}
 public static Button Button(string txt,EventHandler click=null,bool primary=false,bool red=false){var b=new Button{Text=txt,FlatStyle=FlatStyle.Flat,BackColor=primary?(red?Berry:Pine):White,ForeColor=primary?White:Ink,Font=Font(10),Cursor=Cursors.Hand,Height=37,AutoSize=true,Padding=new Padding(10,0,10,0),Margin=new Padding(5,3,5,3)};b.FlatAppearance.BorderColor=primary?b.BackColor:Line;b.FlatAppearance.MouseOverBackColor=primary?(red?Color.FromArgb(137,44,57):PineDark):Pale;if(click!=null)b.Click+=click;return b;}
 public static Label Label(string txt,float sz=11,bool bold=false,Color? color=null){return new Label{Text=txt,Font=Font(sz,bold),ForeColor=color??Ink,AutoSize=true,Margin=new Padding(0,4,0,4)};}
 public static TextBox Text(string value="",bool multi=false){return new TextBox{Text=value??"",Multiline=multi,ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None,Font=Font(11),BackColor=White,ForeColor=Ink,BorderStyle=BorderStyle.FixedSingle,Dock=DockStyle.Fill,AcceptsReturn=multi,WordWrap=true};}
 public static Color CategoryColor(Category c){try{return ColorTranslator.FromHtml(c.color);}catch{return Pine;}}
 }
 class RoundedSkillCard : Panel {
  Color tone;
  public RoundedSkillCard(Color accent){tone=accent;DoubleBuffered=true;SetStyle(ControlStyles.ResizeRedraw,true);}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);if(Width<20||Height<20)return;
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var path=new GraphicsPath()){
    int d=14;path.AddArc(1,1,d,d,180,90);path.AddArc(Width-d-2,1,d,d,270,90);path.AddArc(Width-d-2,Height-d-2,d,d,0,90);path.AddArc(1,Height-d-2,d,d,90,90);path.CloseFigure();
    using(var b=new SolidBrush(Color.White))g.FillPath(b,path);using(var p=new Pen(Theme.Line))g.DrawPath(p,path);
   }
   using(var p=new Pen(tone,3)){p.StartCap=LineCap.Round;p.EndCap=LineCap.Round;g.DrawLine(p,4,15,4,Height-16);}
  }
 }
 class RocketLogo : Control {
 public RocketLogo(){DoubleBuffered=true;Size=new Size(52,52);}
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(Width/52f,Height/52f);
  using(var bg=new LinearGradientBrush(new Rectangle(1,1,50,50),Color.FromArgb(237,246,235),Color.FromArgb(190,213,193),LinearGradientMode.ForwardDiagonal))
   g.FillEllipse(bg,1,1,50,50);
  using(var ring=new Pen(Color.FromArgb(217,174,99),1.7f))g.DrawEllipse(ring,2,2,48,48);
  var body=new GraphicsPath();body.AddBezier(16,32,17,19,28,8,41,8);body.AddBezier(41,8,44,21,33,34,23,37);body.AddLine(23,37,16,32);body.CloseFigure();
  using(var ink=new SolidBrush(Color.FromArgb(21,74,63)))g.FillPath(ink,body);body.Dispose();
  using(var bone=new SolidBrush(Color.White)){var inner=new GraphicsPath();inner.AddBezier(18,31,20,20,30,10,40,10);inner.AddBezier(40,10,40,20,31,33,23,35);inner.AddLine(23,35,18,31);inner.CloseFigure();g.FillPath(bone,inner);inner.Dispose();}
  using(var red=new SolidBrush(Theme.Berry)){g.FillPolygon(red,new[]{new PointF(19,24),new PointF(10,27),new PointF(12,35),new PointF(19,32)});g.FillPolygon(red,new[]{new PointF(29,32),new PointF(28,42),new PointF(20,40),new PointF(23,34)});}
  using(var glass=new SolidBrush(Theme.Pine))g.FillEllipse(glass,27,16,8,8);
  using(var line=new Pen(Theme.Gold,1.2f))g.DrawEllipse(line,27,16,8,8);
  using(var flame=new SolidBrush(Color.FromArgb(223,168,76)))g.FillPolygon(flame,new[]{new PointF(16,34),new PointF(7,45),new PointF(20,40)});
  using(var sparkle=new Pen(Color.White,1.2f)){g.DrawLine(sparkle,10,12,10,18);g.DrawLine(sparkle,7,15,13,15);}
 }
 }
 static class PasswordGate {
 const int Rounds=150000;
 static string PasswordPath(string root){return Path.Combine(root,"app-lock.dat");}
 static byte[] Derive(string password,byte[] salt){using(var k=new Rfc2898DeriveBytes(password,salt,Rounds))return k.GetBytes(32);}
 static bool Verify(string root,string password){
  try{if(password==null||password.Length>1024)return false;var lines=SecureFiles.ReadText(PasswordPath(root),512).Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries);if(lines.Length!=2)return false;
   byte[] expected=Convert.FromBase64String(lines[1]),salt=Convert.FromBase64String(lines[0]);if(expected.Length!=32||salt.Length!=24)return false;byte[] actual=Derive(password,salt);int diff=expected.Length^actual.Length;
   try{for(int i=0;i<Math.Min(expected.Length,actual.Length);i++)diff|=expected[i]^actual[i];return diff==0;}finally{Array.Clear(actual,0,actual.Length);Array.Clear(expected,0,expected.Length);}
  }catch{return false;}
 }
 static void SavePassword(string root,string password){
  var salt=new byte[24];using(var rng=new RNGCryptoServiceProvider())rng.GetBytes(salt);
  byte[] verifier=Derive(password,salt);try{string path=PasswordPath(root);SecureFiles.AtomicWrite(path,temp=>SecureFiles.WriteTextNew(temp,Convert.ToBase64String(salt)+"\r\n"+Convert.ToBase64String(verifier)+"\r\n"));}finally{Array.Clear(verifier,0,verifier.Length);}
 }
 static TextBox Box(){var tb=Theme.Text();tb.UseSystemPasswordChar=true;tb.MaxLength=1024;tb.Dock=DockStyle.Top;tb.Height=34;return tb;}
 static Form Dialog(string title,int height){return new Form{Text=title,StartPosition=FormStartPosition.CenterScreen,Size=new Size(470,height),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Paper};}
 public static bool Unlock(string root){
  if(!SecureFiles.ExistsNoLink(PasswordPath(root)))return true;
  using(var f=Dialog("火箭技能台 · 解锁",250)){
   var lay=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(24,18,20,12)};f.Controls.Add(lay);
   lay.Controls.Add(Theme.Label("请输入启动密码",17,true));lay.Controls.Add(Theme.Label("本地技能库已启用启动锁",10,false,Theme.Muted));var tb=Box();tb.Dock=DockStyle.None;tb.Width=390;lay.Controls.Add(tb);
   var b=Theme.Button("解锁",(o,e)=>{if(Verify(root,tb.Text)){f.DialogResult=DialogResult.OK;}else{System.Threading.Thread.Sleep(1500);MessageBox.Show(f,"密码不正确，请重新输入。");tb.Clear();tb.Focus();}},true,true);
   lay.Controls.Add(b);f.AcceptButton=b;return f.ShowDialog()==DialogResult.OK;
  }
 }
 public static void Settings(Form owner,string root){
  bool has=SecureFiles.ExistsNoLink(PasswordPath(root));
  using(var f=Dialog("启动密码设置",415)){
   f.StartPosition=FormStartPosition.CenterParent;
   var lay=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(23,14,20,12)};f.Controls.Add(lay);
   lay.Controls.Add(Theme.Label(has?"更改或取消启动密码":"设置启动密码",17,true));
   lay.Controls.Add(Theme.Label("启动锁仅保护软件界面，不加密本地文件。",10,false,Theme.Muted));
   var old=Box();old.Dock=DockStyle.None;old.Width=390;var pw=Box();pw.Dock=DockStyle.None;pw.Width=390;var again=Box();again.Dock=DockStyle.None;again.Width=390;
   if(has){lay.Controls.Add(Theme.Label("当前密码",10,true));lay.Controls.Add(old);}
   lay.Controls.Add(Theme.Label("新密码（至少 6 位）",10,true));lay.Controls.Add(pw);lay.Controls.Add(Theme.Label("再次输入新密码",10,true));lay.Controls.Add(again);
   var row=new FlowLayoutPanel{AutoSize=true,WrapContents=false};var b=Theme.Button("保存密码",(o,e)=>{
    try{if(has&&!Verify(root,old.Text)){System.Threading.Thread.Sleep(1500);MessageBox.Show(f,"当前密码不正确。");return;}if(pw.Text.Length<6||pw.Text!=again.Text){MessageBox.Show(f,"请确认两次密码一致且至少 6 位。");return;}SavePassword(root,pw.Text);MessageBox.Show(f,"已设置，下次启动时需要输入密码。");f.DialogResult=DialogResult.OK;}catch(Exception x){MessageBox.Show(f,x.Message);}
   },true,true);row.Controls.Add(b);
   if(has)row.Controls.Add(Theme.Button("取消密码",(o,e)=>{if(!Verify(root,old.Text)){System.Threading.Thread.Sleep(1500);MessageBox.Show(f,"当前密码不正确。");return;}if(MessageBox.Show(f,"确定关闭启动密码？","确认",MessageBoxButtons.YesNo)==DialogResult.Yes){try{SecureFiles.ExistsNoLink(PasswordPath(root));File.Delete(PasswordPath(root));f.DialogResult=DialogResult.OK;}catch(Exception x){MessageBox.Show(f,x.Message);}}}));
   lay.Controls.Add(row);f.AcceptButton=b;f.ShowDialog(owner);
  }
 }
 }
 // Keep one menu for the form lifetime. Never dispose a drop-down in its
 // Closed event or rebuild its source card during WinForms item dispatch.
 internal sealed class SkillActionsMenu : ContextMenuStrip {
  readonly Control owner;
  readonly ToolStripItem pinItem;
  Skill target;
  internal SkillActionsMenu(Control owner,Action<Skill> pin,Action<Skill> edit,Action<Skill> export,Action<Skill> detail){
   this.owner=owner;
   pinItem=AddAction("置顶常用",pin);
   AddAction("编辑 / 更新技能",edit);
   AddAction("下载技能包 ZIP",export);
   AddAction("查看详情 / 历史",detail);
  }
  ToolStripItem AddAction(string text,Action<Skill> action){
   return Items.Add(text,null,(o,e)=>{
    // Capture the selected skill now, not when the queued callback runs.
    var selected=target;
    if(selected==null||owner.IsDisposed||owner.Disposing||!owner.IsHandleCreated)return;
    owner.BeginInvoke((MethodInvoker)delegate{
     if(!owner.IsDisposed&&!owner.Disposing)action(selected);
    });
   });
  }
  internal void SetTarget(Skill skill){
   target=skill;
   pinItem.Text=skill.pinned?"取消置顶":"置顶常用";
  }
  internal void ShowFor(Control anchor,Skill skill){
   SetTarget(skill);
   // Screen coordinates avoid retaining the transient card button as SourceControl.
   Show(anchor.PointToScreen(new Point(0,anchor.Height)));
  }
 }
 class Desk : Form {
 public readonly string Root, DataPath, AssetsPath;
 public LibraryData Data;
 JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=(int)SecureFiles.MaxLegacy,RecursionLimit=64};
 string view="all", editingCategory=null;
 TextBox search; ComboBox sort,qualityFilter,prefixFilter,topicFilter,viewMode,columnMode; Label pageLabel; Button pagePrev,pageNext; int page=0;
 ToolTip hints=new ToolTip{AutoPopDelay=12000,InitialDelay=300,ReshowDelay=100}; System.Windows.Forms.Timer refreshTimer; Panel cardScroll; TableLayoutPanel cardLayout; bool filtersUpdating=false;
 int PageSize {get{return viewMode!=null&&viewMode.SelectedIndex==2?36:20;}}
 FlowLayoutPanel nav, cards, categoryCards;
 Label title, subtitle, status, count;
 Panel categoryPanel, contentPanel;
 bool rendering=false; UpdateController updates; SkillActionsMenu skillActionsMenu;
 public Desk(){
  Text="火箭技能台  v"+ReleaseCheck.CurrentVersion+"  ·  个人技能预设库"; Font=Theme.Font(10); BackColor=Theme.Paper; ForeColor=Theme.Ink;
  StartPosition=FormStartPosition.CenterScreen; MinimumSize=new Size(960,650); Size=new Size(1450,900); AutoScaleMode=AutoScaleMode.Dpi;
  Root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"技能库数据"); DataPath=Path.Combine(Root,"skills.json"); AssetsPath=Path.Combine(Root,"assets"); Directory.CreateDirectory(AssetsPath);SecureFiles.CheckDirectory(Root);SecureFiles.CheckDirectory(AssetsPath);
  updates=new UpdateController(this);Data=LoadData(); BuildUI(); bool migrated=RenameLegacyDesignCategory(Data);if(EnsureStoryboard(Data))migrated=true; if(Data.schemaVersion<130){EnsureAnimation(Data);Data.schemaVersion=130;migrated=true;} if(OrderCategories(Data))migrated=true; if(migrated&&!Save())throw new IOException("无法保存分类迁移，请检查磁盘或权限。"); Render();Shown+=(o,e)=>{Render();updates.Startup();};
 }
 LibraryData DefaultData(){return new LibraryData{categories=new List<Category>{
 new Category{id="speech",name="口播技能",color="#A43C4F",mark="口"},new Category{id="reel",name="Reel 技能",color="#26705C",mark="R"},new Category{id="format",name="设计类技能",color="#BA8948",mark="设"},new Category{id="animation",name="动画技能",color="#92724E",mark="动"},new Category{id="storyboard",name="分镜技能",color="#6D647D",mark="镜"},new Category{id="other",name="其他技能",color="#637D75",mark="技"},new Category{id="work",name="实用工作",color="#8B5963",mark="工"}},skills=new List<Skill>()};}
 LibraryData LoadData(){
  if(!SecureFiles.ExistsNoLink(DataPath)){if(Vault.Active!=null)throw new IOException("加密库缺少索引，已停止启动。");return DefaultData();}
  try{var d=json.Deserialize<LibraryData>(ReadProtectedText(DataPath,"index",SecureFiles.MaxIndex)); Validate(d); return d;}
  catch(Exception e){MessageBox.Show("本地技能库无法读取。为避免覆盖旧数据，软件将退出。\n"+e.Message);throw;}
 }
 void Validate(LibraryData d){
  if(d==null||d.categories==null||d.categories.Count==0||d.skills==null)throw new Exception("技能库格式无效。");
  if(d.categories.Any(c=>c==null||String.IsNullOrWhiteSpace(c.id)||String.IsNullOrWhiteSpace(c.name))||d.categories.Select(c=>c.id).Distinct().Count()!=d.categories.Count)throw new Exception("分类数据无效。");
  var categoryIds=new HashSet<string>(d.categories.Select(c=>c.id),StringComparer.Ordinal);
  if(d.skills.Any(s=>s==null||String.IsNullOrWhiteSpace(s.id)||String.IsNullOrWhiteSpace(s.name)||!categoryIds.Contains(s.category))||d.skills.Select(s=>s.id).Distinct().Count()!=d.skills.Count)throw new Exception("技能数据无效。");
  foreach(var s in d.skills){Normalize(s); if(s.history==null)s.history=new List<Revision>();foreach(var h in s.history){if(h==null)throw new IOException("历史版本无效。");Normalize(h);}} foreach(var a in AllAssets(d)){if(a==null||String.IsNullOrWhiteSpace(a.name)||!SecureFiles.ValidAssetName(a.path))throw new IOException("存在非法附件文件名。");}
 }
 IEnumerable<Asset> AllAssets(LibraryData d){return d.skills.SelectMany(x=>new Revision[]{x}.Concat(x.history??new List<Revision>())).SelectMany(r=>r.images.Concat(r.files));}
 internal static bool RenameLegacyDesignCategory(LibraryData d){bool changed=false;foreach(var c in d.categories){if(c.name=="形式化技能"){c.name="设计类技能";if(c.mark=="形")c.mark="设";changed=true;}}return changed;}
 internal static bool EnsureStoryboard(LibraryData d){if(d.categories.Any(c=>c.id=="storyboard"||c.name=="分镜技能"))return false;d.categories.Add(new Category{id="storyboard",name="分镜技能",color="#6D647D",mark="镜"});return true;}
 internal static bool OrderCategories(LibraryData d){
  var cats=d.categories;bool changed=false;
  var speech=cats.FirstOrDefault(c=>c.name=="口播技能")??cats.FirstOrDefault(c=>c.id=="speech");
  if(speech!=null&&cats.IndexOf(speech)>0){cats.Remove(speech);cats.Insert(0,speech);changed=true;}
  var animation=cats.FirstOrDefault(c=>c.name=="动画技能")??cats.FirstOrDefault(c=>c.id=="animation");
  var storyboard=cats.FirstOrDefault(c=>c.name=="分镜技能")??cats.FirstOrDefault(c=>c.id=="storyboard");
  if(animation!=null&&storyboard!=null&&animation!=storyboard&&cats.IndexOf(storyboard)!=cats.IndexOf(animation)+1){cats.Remove(storyboard);cats.Insert(cats.IndexOf(animation)+1,storyboard);changed=true;}
  return changed;
 }
 void EnsureAnimation(LibraryData d){if(!d.categories.Any(c=>c.id=="animation"||c.name=="动画技能"))d.categories.Add(new Category{id="animation",name="动画技能",color="#92724E",mark="动"});}
 void Normalize(Revision s){if(String.IsNullOrEmpty(s.quality))s.quality="待测试";if(s.rating<0||s.rating>10)s.rating=0;if(s.images==null)s.images=new List<Asset>(); if(s.files==null)s.files=new List<Asset>(); if(s.version==null)s.version="v1.0";}
 public bool Save(){
  try{SecureFiles.CheckDirectory(Root);SaveDailyIndex();string data=json.Serialize(Data);if(Encoding.UTF8.GetByteCount(data)>SecureFiles.MaxIndex)throw new IOException("索引超过 64MB；请拆分过大的技能库。");SecureFiles.AtomicWrite(DataPath,tmp=>WriteProtectedText(tmp,"index",data),DataPath+".bak");status.Text=Vault.Active==null?"●  已保存到本地":"●  已加密保存";return true;}
  catch(Exception e){status.Text="保存失败";MessageBox.Show(this,"保存失败，请不要关闭软件：\n"+e.Message,"火箭技能台",MessageBoxButtons.OK,MessageBoxIcon.Error);return false;}
 }
 void SaveDailyIndex(){
  try{if(!File.Exists(DataPath))return;string dir=Path.Combine(Root,"index-backups");Directory.CreateDirectory(dir);SecureFiles.CheckDirectory(dir);string f=Path.Combine(dir,DateTime.Today.ToString("yyyyMMdd")+".json");if(!SecureFiles.ExistsNoLink(f))File.Copy(DataPath,f,false);foreach(var old in Directory.GetFiles(dir,"*.json").Where(x=>Regex.IsMatch(Path.GetFileName(x),@"\A[0-9]{8}\.json\z")).OrderByDescending(x=>x).Skip(7)){if(SecureFiles.ExistsNoLink(old))File.Delete(old);}}catch{}
 }
 public bool QuickCopy(Skill s){try{if(String.IsNullOrWhiteSpace(s.content)){MessageBox.Show(this,"此技能包没有可复制的文字，请查看附件。");return false;}Clipboard.SetText(s.content);s.lastUsed=Now();s.useCount++;if(Save())status.Text="●  已复制："+s.name;return true;}catch(Exception ex){MessageBox.Show(this,ex.Message);return false;}}
 string Quality(Revision s){return String.IsNullOrEmpty(s.quality)?"待测试":s.quality;}
 public Image Thumbnail(Asset a,int w,int h){using(var im=GetImage(a)){if(im==null)return null;double scale=Math.Min((double)w/im.Width,(double)h/im.Height);var result=new Bitmap(Math.Max(1,(int)(im.Width*scale)),Math.Max(1,(int)(im.Height*scale)));using(var g=Graphics.FromImage(result)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(im,0,0,result.Width,result.Height);}return result;}}
 public Category Cat(string id){return Data.categories.FirstOrDefault(c=>c.id==id);}
 public string NewId(){return Guid.NewGuid().ToString("N");}
 public string Now(){return DateTime.Now.ToString("yyyy-MM-dd HH:mm");}
 public string AssetPath(Asset a){if(a==null||String.IsNullOrWhiteSpace(a.name)||!SecureFiles.ValidAssetName(a.path))return null;SecureFiles.CheckDirectory(AssetsPath);string path=Path.Combine(AssetsPath,a.path);SecureFiles.ExistsNoLink(path);return path;}
 // All persistent vault data goes through this boundary. Settings with no private
 // skill content (motion toggle) remain ordinary local preferences.
 string AssetContext(string path){return "asset/"+Path.GetFileName(path);}
 void WriteProtected(string path,string ctx,Action<Stream> writer){
  using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){if(Vault.Active==null)writer(output);else Vault.Active.Seal(output,ctx,writer);}
 }
 void WriteProtectedText(string path,string ctx,string text){byte[] data=Encoding.UTF8.GetBytes(text);try{WriteProtected(path,ctx,o=>o.Write(data,0,data.Length));}finally{Array.Clear(data,0,data.Length);}}
 void CopyProtected(string path,string ctx,Stream output,long max){
  if(Vault.Active!=null){Vault.Active.OpenFile(path,output,ctx,max);return;}
  if(!SecureFiles.ExistsNoLink(path))throw new FileNotFoundException("文件不存在。");using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))SecureFiles.CopyBounded(input,output,max,input.Length);
 }
 string ReadProtectedText(string path,string ctx,long max){if(Vault.Active==null)return SecureFiles.ReadText(path,max);using(var ms=new Vault.WipingMemoryStream(Vault.Active.ReadBytes(path,ctx,max)))using(var reader=new StreamReader(ms,Encoding.UTF8,true))return reader.ReadToEnd();}
 Stream ReadProtectedImage(string path){if(Vault.Active==null)return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);return new Vault.WipingMemoryStream(Vault.Active.ReadBytes(path,AssetContext(path),40L*1024*1024));}
 void WriteAssetZip(ZipArchive z,string name,string path){using(var output=z.CreateEntry(name,CompressionLevel.Optimal).Open())CopyProtected(path,AssetContext(path),output,SecureFiles.MaxAsset);}
 public Image GetImage(Asset a){
  try{string p=AssetPath(a);if(p==null||!File.Exists(p)||!IsImage(p)||new FileInfo(p).Length>40L*1024*1024+64)return null;
   using(var fs=ReadProtectedImage(p)){
    if(!ImagePreflight.IsSupported(fs,Path.GetExtension(p)))return null;fs.Position=0;
    try{using(var im=Image.FromStream(fs,false,false)){if(im.Width<=0||im.Height<=0||(long)im.Width*im.Height>40000000L)return null;return new Bitmap(im);}}
    catch{fs.Position=0;var decoder=System.Windows.Media.Imaging.BitmapDecoder.Create(fs,System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,System.Windows.Media.Imaging.BitmapCacheOption.None);var frame=decoder.Frames[0];if(frame.PixelWidth<=0||frame.PixelHeight<=0||(long)frame.PixelWidth*frame.PixelHeight>40000000L)return null;var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(frame);using(var ms=new MemoryStream()){encoder.Save(ms);ms.Position=0;using(var bmp=new Bitmap(ms)){return new Bitmap(bmp);}}}
   }
  }catch{return null;}
 }
 public Asset AddAsset(string filename){
  if(!File.Exists(filename))throw new Exception("找不到文件。");
  using(var input=new FileStream(filename,FileMode.Open,FileAccess.Read,FileShare.Read))return AddAssetStream(filename,input);
 }
 Asset AddAssetStream(string filename,Stream input){
  SecureFiles.CheckDirectory(AssetsPath);long size=input.Length-input.Position;if(size<0||size>SecureFiles.MaxAsset)throw new IOException("单个文件不能超过 2GB。");
  string target=NewId()+SecureFiles.AssetExtension(filename),dest=Path.Combine(AssetsPath,target);
  try{WriteProtected(dest,AssetContext(dest),output=>SecureFiles.CopyBounded(input,output,SecureFiles.MaxAsset,size));}catch{if(SecureFiles.ExistsNoLink(dest))File.Delete(dest);throw;}
  return new Asset{name=Path.GetFileName(filename),path=target};
 }
 public void DownloadAsset(Asset a){if(!ConfirmPlainExport())return;try{string p=AssetPath(a);if(!File.Exists(p))throw new Exception("本地附件不存在。");using(var dlg=new SaveFileDialog{FileName=SafeName(Path.GetFileName(a.name)),Filter="所有文件|*.*"}){if(dlg.ShowDialog(this)==DialogResult.OK){SecureFiles.ValidateExport(Root,dlg.FileName);SecureFiles.AtomicWrite(dlg.FileName,temp=>{using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))CopyProtected(p,AssetContext(p),output,SecureFiles.MaxAsset);});}}}catch(Exception e){MessageBox.Show(this,e.Message);}}
 public void Preview(Asset a){var im=GetImage(a);if(im==null){MessageBox.Show(this,"此图片无法预览或文件不存在。");return;}using(var f=new Form{Text=a.name,Size=new Size(1050,780),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.PineDark}){var pb=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=im};f.Controls.Add(pb);f.ShowDialog(this);pb.Image=null;}im.Dispose();}
 public Revision Snapshot(Revision s){return json.Deserialize<Revision>(json.Serialize(s));}
 public Skill SnapshotSkill(Skill s){return json.Deserialize<Skill>(json.Serialize(s));}
 Button NavButton(string text,string id,Color? color=null){var b=new Button{Text=text,Tag=id,TextAlign=ContentAlignment.MiddleLeft,Width=Math.Max(160,nav.ClientSize.Width-20),Height=36,Margin=new Padding(0,2,0,2),FlatStyle=FlatStyle.Flat,Font=Theme.Font(11,view==id),ForeColor=view==id?Theme.PineDark:(color??Color.FromArgb(225,239,230)),BackColor=view==id?Color.FromArgb(224,238,227):Theme.PineDark,Padding=new Padding(11,0,6,0),Cursor=Cursors.Hand};b.FlatAppearance.BorderSize=0;b.FlatAppearance.MouseOverBackColor=view==id?Theme.Pale:Theme.Pine;b.Click+=(o,e)=>{view=id;page=0;ResetFilters(false);Render();};return b;}
 void BuildUI(){
  var root=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0),Padding=new Padding(0)};root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,250));root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));Controls.Add(root);
  var sidebar=new Panel{Dock=DockStyle.Fill,BackColor=Theme.PineDark,Padding=new Padding(12,0,12,0)};root.Controls.Add(sidebar,0,0);
  var sb=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,BackColor=Theme.PineDark};sb.RowStyles.Add(new RowStyle(SizeType.Absolute,86));sb.RowStyles.Add(new RowStyle(SizeType.Percent,100));sb.RowStyles.Add(new RowStyle(SizeType.Absolute,242));sidebar.Controls.Add(sb);
  var brand=new Panel{Dock=DockStyle.Fill};var logo=new RocketLogo{Location=new Point(4,23)};brand.Controls.Add(logo);var brandName=Theme.Label("火箭技能台",17,true,Color.White);brandName.Location=new Point(64,22);brand.Controls.Add(brandName);var brandSub=Theme.Label("离线技能库  v"+ReleaseCheck.CurrentVersion,8,false,Color.FromArgb(195,220,204));brandSub.Location=new Point(65,55);brand.Controls.Add(brandSub);sb.Controls.Add(brand,0,0);
  nav=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,BackColor=Theme.PineDark,Padding=new Padding(0,0,0,5)};sb.Controls.Add(nav,0,1);
  var bottom=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(0,6,0,0)};
  foreach(var pair in new[]{new[]{ "导出完整备份","backup"},new[]{"恢复备份 / 导入旧版","restore"},new[]{"打开本地数据目录","folder"},new[]{"安全 / 加密发布","password"},new[]{"检查更新","update"}}){var b=Theme.Button(pair[0]);b.Width=218;b.Height=35;b.BackColor=Theme.Pine;b.ForeColor=Color.White;b.FlatAppearance.BorderSize=0;string act=pair[1];b.Click+=(o,e)=>{if(act=="backup")Backup();else if(act=="restore")Restore();else if(act=="password")SecurityMenu();else if(act=="update")updates.Check(true);else Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\""+Root+"\"");};if(act=="update")updates.StatusChanged+=text=>b.Text=text;bottom.Controls.Add(b);}
  status=Theme.Label(Vault.Active==null?"●  本地未加密":"●  加密库已解锁",9,false,Color.FromArgb(182,216,193));status.Margin=new Padding(8,10,0,0);bottom.Controls.Add(status);sb.Controls.Add(bottom,0,2);
  var main=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,BackColor=Theme.Paper};main.RowStyles.Add(new RowStyle(SizeType.Absolute,54));main.RowStyles.Add(new RowStyle(SizeType.Absolute,62));main.RowStyles.Add(new RowStyle(SizeType.Absolute,104));main.RowStyles.Add(new RowStyle(SizeType.Percent,100));main.RowStyles.Add(new RowStyle(SizeType.Absolute,28));root.Controls.Add(main,1,0);
  var holidayBar=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,BackColor=Theme.PineDark,Margin=new Padding(0),Padding=new Padding(0)};
  holidayBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));holidayBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,120));holidayBar.RowStyles.Add(new RowStyle(SizeType.Percent,100));
  var ribbon=new HolidayRibbon{Dock=DockStyle.Fill,Margin=new Padding(0)};string motionFile=Path.Combine(Root,"holiday-motion.txt");
  try{if(SecureFiles.ExistsNoLink(motionFile))ribbon.MotionEnabled=SecureFiles.ReadText(motionFile,32).Trim()!="off";}catch{}
  holidayBar.Controls.Add(ribbon,0,0);
  var motionButton=Theme.Button(ribbon.MotionEnabled?"动效：开启":"动效：关闭");motionButton.AutoSize=false;motionButton.Dock=DockStyle.Fill;motionButton.Margin=new Padding(6,9,9,9);motionButton.Padding=new Padding(0);motionButton.BackColor=Theme.Pine;motionButton.ForeColor=Color.White;motionButton.FlatAppearance.BorderColor=Theme.Gold;
  motionButton.AccessibleName="切换圣诞彩灯与飘雪动效";motionButton.Click+=(o,e)=>{ribbon.MotionEnabled=!ribbon.MotionEnabled;motionButton.Text=ribbon.MotionEnabled?"动效：开启":"动效：关闭";try{SecureFiles.AtomicWrite(motionFile,t=>SecureFiles.WriteTextNew(t,ribbon.MotionEnabled?"on":"off"));}catch{MessageBox.Show(this,"动效已切换，本次设置无法保存。");}};
  holidayBar.Controls.Add(motionButton,1,0);main.Controls.Add(holidayBar,0,0);
  var header=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,BackColor=Color.FromArgb(253,252,248),Padding=new Padding(23,11,19,11),Margin=new Padding(0)};header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
  var hb=Theme.Label("技能工作台",13,true);hb.Anchor=AnchorStyles.Left;header.Controls.Add(hb,0,0);
  var topActions=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Anchor=AnchorStyles.Right,FlowDirection=FlowDirection.LeftToRight};topActions.Controls.Add(Theme.Button("批量导入",(o,e)=>ImportSkills(),true));topActions.Controls.Add(Theme.Button("导入文件夹",(o,e)=>ImportFolder()));topActions.Controls.Add(Theme.Button("批量管理",(o,e)=>BatchManage()));topActions.Controls.Add(Theme.Button("＋ 新建",(o,e)=>EditSkill(null),true,true));header.Controls.Add(topActions,1,0);main.Controls.Add(header,0,1);
  // Fixed search and filters, independent from the scrolling card area.
  var tool=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=2,ColumnCount=1,Padding=new Padding(18,6,18,6),Margin=new Padding(0),BackColor=Color.FromArgb(253,252,248)};
  tool.RowStyles.Add(new RowStyle(SizeType.Percent,50));tool.RowStyles.Add(new RowStyle(SizeType.Percent,50));
  var first=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,Margin=new Padding(0),RowCount=1};first.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,64));first.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));first.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,124));first.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,100));first.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,78));
  var sl=Theme.Label("搜索",11,true);sl.Anchor=AnchorStyles.Left;first.Controls.Add(sl,0,0);
  search=Theme.Text();search.AccessibleName="搜索技能名称、正文、标签";search.Margin=new Padding(0,7,8,6);search.TextChanged+=(o,e)=>FilterChanged();first.Controls.Add(search,1,0);hints.SetToolTip(search,"输入关键词；空格分隔多个词。 Ctrl+F");
  sort=FilterBox(new[]{"最新更新","名称排序","最新创建","使用最多","评分最高","最近使用"});first.Controls.Add(sort,2,0);
  qualityFilter=FilterBox(new[]{"全部状态","待测试","已验证","待优化"});first.Controls.Add(qualityFilter,3,0);
  var reset=Theme.Button("重置",(o,e)=>{ResetFilters(true);});reset.Dock=DockStyle.Fill;reset.AutoSize=false;first.Controls.Add(reset,4,0);tool.Controls.Add(first,0,0);
  var second=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=5,RowCount=1,Margin=new Padding(0)};second.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,28));second.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,32));second.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,22));second.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,18));second.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,96));
  prefixFilter=FilterBox(new[]{"全部前缀"});second.Controls.Add(prefixFilter,0,0);
  topicFilter=FilterBox(new[]{"全部主题"});second.Controls.Add(topicFilter,1,0);
  viewMode=FilterBox(new[]{"简洁卡片","图片卡片","紧凑列表"});second.Controls.Add(viewMode,2,0);hints.SetToolTip(viewMode,"选择三种浏览模式");
  columnMode=FilterBox(new[]{"自动列数","4 列","5 列","6 列"});second.Controls.Add(columnMode,3,0);hints.SetToolTip(columnMode,"屏幕宽度不足时自动减少列数");
  count=Theme.Label("技能包",10,true);count.Anchor=AnchorStyles.Right;second.Controls.Add(count,4,0);tool.Controls.Add(second,0,1);main.Controls.Add(tool,0,2);
  var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(18,10,18,12)};cardScroll=scroll;main.Controls.Add(scroll,0,3);
  var layout=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1,RowCount=4,BackColor=Theme.Paper,Margin=new Padding(0),Padding=new Padding(0)};layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));for(int i=0;i<4;i++)layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));cardLayout=layout;
  var intro=new Panel{Dock=DockStyle.Top,Height=57,Margin=new Padding(0,0,0,6)};title=Theme.Label("全部技能",20,true);title.Location=new Point(0,0);intro.Controls.Add(title);subtitle=Theme.Label("",10,false,Theme.Muted);subtitle.Location=new Point(1,32);intro.Controls.Add(subtitle);layout.Controls.Add(intro,0,0);
  categoryPanel=new Panel{Dock=DockStyle.Top,Height=42,Margin=new Padding(0,0,0,8)};
  categoryCards=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false,AutoScroll=false};categoryPanel.Controls.Add(categoryCards);layout.Controls.Add(categoryPanel,0,1);
  cards=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,WrapContents=true,FlowDirection=FlowDirection.LeftToRight,Margin=new Padding(0),Padding=new Padding(0,2,0,8),BackColor=Theme.Paper};layout.Controls.Add(cards,0,2);
  var pager=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.LeftToRight,WrapContents=false};pagePrev=Theme.Button("上一页",(o,e)=>{page=Math.Max(0,page-1);cardScroll.AutoScrollPosition=new Point(0,0);RenderCards();});pageNext=Theme.Button("下一页",(o,e)=>{page++;cardScroll.AutoScrollPosition=new Point(0,0);RenderCards();});pageLabel=Theme.Label("第 1 页",10,false,Theme.Muted);pager.Controls.Add(pagePrev);pager.Controls.Add(pageLabel);pager.Controls.Add(pageNext);layout.Controls.Add(pager,0,3);
  scroll.Controls.Add(layout);AllowDrop=true;cards.AllowDrop=true;scroll.AllowDrop=true;foreach(Control target in new Control[]{this,cards,scroll}){target.DragEnter+=(o,e)=>{if(e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};target.DragDrop+=(o,e)=>{var paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null)PreviewImport(ExpandPaths(paths));};}
  KeyPreview=true;KeyDown+=(o,e)=>{if(e.Control&&e.KeyCode==Keys.F){search.Focus();search.SelectAll();e.SuppressKeyPress=true;}else if(e.Control&&e.KeyCode==Keys.I){ImportSkills();e.SuppressKeyPress=true;}else if(e.Control&&e.KeyCode==Keys.N){EditSkill(null);e.SuppressKeyPress=true;}};
  refreshTimer=new System.Windows.Forms.Timer{Interval=160};refreshTimer.Tick+=(o,e)=>{refreshTimer.Stop();RenderCards();};scroll.Resize+=(o,e)=>{if(refreshTimer!=null){refreshTimer.Stop();refreshTimer.Start();}};FormClosed+=(o,e)=>{refreshTimer.Stop();refreshTimer.Dispose();refreshTimer=null;if(skillActionsMenu!=null){skillActionsMenu.Dispose();skillActionsMenu=null;}hints.Dispose();};
  var foot=new Panel{Dock=DockStyle.Fill,BackColor=Color.FromArgb(238,241,232)};var ft=Theme.Label("  本地离线 · 拖入文件导入 · Ctrl+F 搜索 · Ctrl+I 导入 · Ctrl+N 新建",9,false,Theme.Muted);ft.Location=new Point(14,3);foot.Controls.Add(ft);main.Controls.Add(foot,0,4);
 }
 void ClearControls(Control container){while(container.Controls.Count>0){var c=container.Controls[0];container.Controls.RemoveAt(0);DisposeImages(c);c.Dispose();}}
 void DisposeImages(Control c){foreach(Control x in c.Controls)DisposeImages(x);var p=c as PictureBox;if(p!=null&&p.Image!=null){var im=p.Image;p.Image=null;im.Dispose();}}
 public void Render(){
  if(rendering)return;rendering=true;nav.SuspendLayout();categoryCards.SuspendLayout();
  ClearControls(nav);var l=Theme.Label("工作台",9,true,Color.FromArgb(172,201,183));l.Margin=new Padding(12,8,0,5);nav.Controls.Add(l);nav.Controls.Add(NavButton("全部技能   "+Data.skills.Count,"all"));nav.Controls.Add(NavButton("置顶常用   "+Data.skills.Count(s=>s.pinned),"pin"));nav.Controls.Add(NavButton("我的收藏   "+Data.skills.Count(s=>s.favorite),"fav"));nav.Controls.Add(NavButton("最近更新","recent"));nav.Controls.Add(NavButton("最近使用","used"));
  l=Theme.Label("技能分类",9,true,Color.FromArgb(172,201,183));l.Margin=new Padding(12,19,0,4);nav.Controls.Add(l);
  foreach(var c in Data.categories)nav.Controls.Add(NavButton(c.name+"   "+Data.skills.Count(s=>s.category==c.id),c.id));
  var add=Theme.Button("＋ 新建分类",(o,e)=>EditCategory(null));add.Width=Math.Max(160,nav.ClientSize.Width-20);add.BackColor=Theme.Pine;add.ForeColor=Color.White;add.FlatAppearance.BorderSize=0;nav.Controls.Add(add);
  var active=Cat(view);if(view!="all"&&view!="pin"&&view!="recent"&&view!="fav"&&view!="used"&&active==null)view="all";
  title.Text=view=="all"?"全部技能":view=="pin"?"置顶常用":view=="fav"?"我的收藏":view=="recent"?"最近更新":view=="used"?"最近使用":active.name;
  subtitle.Text=view=="all"?"全部 "+Data.skills.Count+" 个技能 · 通过前缀和主题快速查找。":view=="pin"?"把高频使用的技能放在这里。":view=="fav"?"常用的技能包，随时打开。":view=="recent"?"按最后修改时间查看技能包。":view=="used"?"最近复制使用的技能预设。":"此分类的技能预设与效果图片";
  categoryPanel.Visible=active!=null;ClearControls(categoryCards);
  if(active!=null){categoryCards.Controls.Add(Theme.Button("编辑分类",(o,e)=>EditCategory(active)));categoryCards.Controls.Add(Theme.Button("删除空分类",(o,e)=>DeleteCategory(active)));}
  UpdateFilters();
  nav.ResumeLayout();categoryCards.ResumeLayout();rendering=false;RenderCards();
 }
 ComboBox FilterBox(string[] values){
  var box=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Font=Theme.Font(10),Dock=DockStyle.Fill,Margin=new Padding(2,7,6,5)};
  box.Items.AddRange(values);box.SelectedIndex=0;box.SelectedIndexChanged+=(o,e)=>FilterChanged();return box;
 }
 void FilterChanged(){if(filtersUpdating||rendering||cards==null)return;page=0;if(cardScroll!=null)cardScroll.AutoScrollPosition=new Point(0,0);if(refreshTimer!=null){refreshTimer.Stop();refreshTimer.Start();}else RenderCards();}
 void ResetFilters(bool refresh){filtersUpdating=true;try{search.Clear();foreach(var box in new[]{prefixFilter,topicFilter,qualityFilter})if(box!=null&&box.Items.Count>0)box.SelectedIndex=0;}finally{filtersUpdating=false;}page=0;if(refresh)RenderCards();}
 internal static string PrefixOf(string name){var m=Regex.Match(name??"",@"^[A-Za-z]{1,12}(?=[^A-Za-z]|$)");return m.Success?m.Value.ToUpperInvariant():"无前缀";}
 static readonly string[][] Themes=new[]{new[]{"人物与IP","人物","口播","真人","IP"},new[]{"教会舞台","舞台","教会","敬拜","讲道"},new[]{"天使系列","天使"},new[]{"生活与扩场景","生活","扩场景","扩充","职业"},new[]{"祷告","祷告"},new[]{"灾难场景","灾难","地狱","血月"},new[]{"风景与天气","风景","天气","暴雪"},new[]{"封面与设计","封面","设计","花艺","钩织","作图"},new[]{"综合与导演","总包","导演","分镜","九宫格","翻版"}};
 static string[] SkillTags(Skill s){return Regex.Split(s.tags??"",@"[\s,，;；、]+").Where(t=>t.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();}
 internal static bool MatchesTopic(Skill s,string topic){
  if(String.IsNullOrEmpty(topic)||topic=="全部主题")return true;
  if(SkillTags(s).Any(t=>String.Equals(t,topic,StringComparison.OrdinalIgnoreCase)))return true;
  var rule=Themes.FirstOrDefault(t=>t[0]==topic);return rule!=null&&rule.Skip(1).Any(t=>(s.name+" "+s.tags).IndexOf(t,StringComparison.OrdinalIgnoreCase)>=0);
 }
 void UpdateFilters(){
  if(prefixFilter==null||topicFilter==null)return;filtersUpdating=true;
  try{
   var scope=Data.skills.Where(s=>Cat(view)==null||s.category==view).ToList();
   FillFilter(prefixFilter,"全部前缀",scope.Select(s=>PrefixOf(s.name)).Distinct().OrderBy(t=>t));
   FillFilter(topicFilter,"全部主题",Themes.Where(t=>scope.Any(s=>MatchesTopic(s,t[0]))).Select(t=>t[0]).Concat(scope.SelectMany(SkillTags)).Distinct());
  }finally{filtersUpdating=false;}
 }
 void FillFilter(ComboBox box,string all,IEnumerable<string> values){string previous=box.Text;box.Items.Clear();box.Items.Add(all);foreach(string v in values)if(v!=all)box.Items.Add(v);int idx=box.Items.IndexOf(previous);box.SelectedIndex=idx>=0?idx:0;}
 List<Skill> CurrentSkills(){
  string q=search==null?"":search.Text.Trim();string filter=qualityFilter==null||qualityFilter.SelectedIndex<=0?"":qualityFilter.Text;
  string pref=prefixFilter==null||prefixFilter.SelectedIndex<=0?"":prefixFilter.Text,topic=topicFilter==null||topicFilter.SelectedIndex<=0?"":topicFilter.Text;
  var words=Regex.Split(q,@"\s+").Where(t=>t.Length>0).ToArray();
  IEnumerable<Skill> ss=Data.skills.Where(s=>(view=="all"||view=="recent"||view=="pin"&&s.pinned||view=="used"&&!String.IsNullOrEmpty(s.lastUsed)||view=="fav"&&s.favorite||s.category==view)&&(filter==""||Quality(s)==filter)&&(pref==""||PrefixOf(s.name)==pref)&&MatchesTopic(s,topic)&&words.All(w=>(s.name+" "+s.content+" "+s.notes+" "+s.tags+" "+s.version+" "+s.cloud).IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0));
  int order=sort==null?0:sort.SelectedIndex;
  var ordered=ss.OrderByDescending(x=>x.pinned);
  if(view=="used"||order==5)return ordered.ThenByDescending(x=>x.lastUsed).ToList();
  return (view=="recent"||order==0?ordered.ThenByDescending(x=>x.updated):order==1?ordered.ThenBy(x=>x.name):order==2?ordered.ThenByDescending(x=>x.created):order==3?ordered.ThenByDescending(x=>x.useCount):ordered.ThenByDescending(x=>x.rating)).ToList();
 }
 internal static int GridColumns(int width,int mode,int preferred){if(mode==2)return 1;int max=preferred>0?preferred:(mode==1?4:5);return Math.Max(1,Math.Min(max,width/(mode==1?304:270)));}
 void RenderCards(){
  if(cards==null||rendering)return;cards.SuspendLayout();ClearControls(cards);
  try{
   var list=CurrentSkills();int per=PageSize,pages=Math.Max(1,(list.Count+per-1)/per);page=Math.Max(0,Math.Min(page,pages-1));count.Text=list.Count+" 个技能";
   int mode=viewMode.SelectedIndex,available=Math.Max(235,cardScroll.Width-cardScroll.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth-8);
   cardLayout.MaximumSize=new Size(available,0);cardLayout.Width=available;cards.MaximumSize=new Size(available,0);cards.Width=available;
   int pref=columnMode.SelectedIndex>0?columnMode.SelectedIndex+3:0,cols=GridColumns(available,mode,pref),width=(available-12*cols)/cols;
   if(list.Count==0){var empty=new Panel{BackColor=Color.White,Width=Math.Max(220,available-12),Height=130,Margin=new Padding(0,5,0,0)};var txt=Theme.Label("没有符合条件的技能",15,true);txt.Location=new Point(20,20);empty.Controls.Add(txt);var b=Theme.Button("重置筛选",(o,e)=>ResetFilters(true));b.Location=new Point(15,65);empty.Controls.Add(b);cards.Controls.Add(empty);}
   foreach(var skill in list.Skip(page*per).Take(per))cards.Controls.Add(MakeCard(skill,width,mode));
   if(pageLabel!=null){pageLabel.Text="第 "+(page+1)+" / "+pages+" 页";pagePrev.Enabled=page>0;pageNext.Enabled=page<pages-1;}
  }finally{cards.ResumeLayout();}
 }
 Button SmallButton(string text,int x,int y,int w,EventHandler action,bool primary=false){var b=Theme.Button(text,action,primary);b.AutoSize=false;b.Padding=new Padding(0);b.Margin=new Padding(0);b.Size=new Size(w,30);b.Location=new Point(x,y);return b;}
 void TogglePin(Skill s){
  if(!Data.skills.Contains(s))return;
  s.pinned=!s.pinned;
  if(!Save())s.pinned=!s.pinned;
  Render();
 }
 void SkillMenu(Control anchor,Skill s){
  if(skillActionsMenu==null)skillActionsMenu=new SkillActionsMenu(this,TogglePin,
   selected=>{if(Data.skills.Contains(selected))EditSkill(selected);},
   selected=>{if(Data.skills.Contains(selected))ExportRevision(selected);},
   selected=>{if(Data.skills.Contains(selected))Detail(selected);});
  skillActionsMenu.ShowFor(anchor,s);
 }
 Control MakeCard(Skill s,int w,int mode){
  var c=Cat(s.category);Color tone=Theme.CategoryColor(c);bool big=mode==1&&s.images.Count>0,list=mode==2;
  int h=list?90:big?306:174;
  var card=new RoundedSkillCard(tone){Width=w,Height=h,Margin=new Padding(0,0,12,12),BackColor=Theme.Paper};
  int nameX=list?15:big?13:77,nameY=list?8:big?168:12,nameW=list?Math.Max(120,w-365):big?w-26:w-90;
  if(!list){
   int pw=big?w-24:50,ph=big?148:52;
   var pic=new PictureBox{Location=new Point(big?12:13,big?10:15),Size=new Size(pw,ph),BackColor=Color.FromArgb((tone.R+255*7)/8,(tone.G+255*7)/8,(tone.B+255*7)/8),SizeMode=PictureBoxSizeMode.Zoom,Cursor=Cursors.Hand};
   if(s.images.Count>0)pic.Image=Thumbnail(s.images[Math.Max(0,Math.Min(s.cover,s.images.Count-1))],pw,ph);
   card.Controls.Add(pic);pic.Click+=(o,e)=>Detail(s);
   if(pic.Image==null){var icon=Theme.Label(c==null?"技":c.mark,19,true,tone);icon.AutoSize=false;icon.TextAlign=ContentAlignment.MiddleCenter;icon.BackColor=pic.BackColor;icon.Bounds=pic.Bounds;icon.Cursor=Cursors.Hand;icon.Click+=(o,e)=>Detail(s);card.Controls.Add(icon);icon.BringToFront();}
  }
  var name=Theme.Label(s.name,list?12:11,true);name.AutoSize=false;name.Size=new Size(Math.Max(70,nameW),list?46:51);name.Location=new Point(nameX,nameY);name.AutoEllipsis=true;name.BackColor=Color.Transparent;for(float size=list?12:11;size>=9;size-=1){var f=Theme.Font(size,true);if(TextRenderer.MeasureText(s.name??"",f,name.Size,TextFormatFlags.WordBreak|TextFormatFlags.NoPadding).Height<=name.Height||size==9){name.Font=f;break;}f.Dispose();}name.Cursor=Cursors.Hand;name.Click+=(o,e)=>Detail(s);card.Controls.Add(name);hints.SetToolTip(name,s.name);
  var star=SmallButton(s.favorite?"★":"☆",w-64,list?7:big?216:72,28,(o,e)=>{s.favorite=!s.favorite;if(!Save())s.favorite=!s.favorite;Render();});star.FlatAppearance.BorderSize=0;star.ForeColor=s.favorite?Theme.Gold:Theme.Muted;star.Font=Theme.Font(14,true);card.Controls.Add(star);hints.SetToolTip(star,"收藏");
  var more=SmallButton("···",w-35,list?7:big?216:72,28,(o,e)=>SkillMenu((Control)o,s));more.FlatAppearance.BorderSize=0;more.Font=Theme.Font(13,true);card.Controls.Add(more);hints.SetToolTip(more,"置顶、编辑、导出和历史");
  string tags=String.Join(" · ",SkillTags(s).Take(2).ToArray());
  var meta=Theme.Label((s.pinned?"置顶 · ":"")+(c==null?"":c.name)+"  "+s.version,9,true,tone);meta.AutoSize=false;meta.BackColor=Color.Transparent;meta.AutoEllipsis=true;meta.Location=new Point(list?15:13,list?56:big?220:78);meta.Size=new Size(list?Math.Max(120,w-365):w-83,23);card.Controls.Add(meta);
  var info=Theme.Label((tags.Length>0?tags+"  ·  ":"")+(s.images.Count>0?s.images.Count+" 图  ·  ":"")+s.files.Count+" 附件",9,false,Theme.Muted);info.AutoSize=false;info.BackColor=Color.Transparent;info.AutoEllipsis=true;info.Location=new Point(list?w-335:13,list?17:big?244:101);info.Size=new Size(list?130:w-25,22);card.Controls.Add(info);hints.SetToolTip(info,Quality(s)+" · 使用 "+s.useCount+" 次 · "+tags);
  int btnY=list?50:h-39,openX=list?w-114:w-115,copyX=list?w-217:13,copyW=list?96:Math.Max(74,w-145);
  card.Controls.Add(SmallButton("复制技能",copyX,btnY,copyW,(o,e)=>{if(QuickCopy(s))((Button)o).Text="已复制";}));
  card.Controls.Add(SmallButton("查看详情",openX,btnY,102,(o,e)=>Detail(s),true));
  return card;
 }
 void EditCategory(Category c){
  using(var d=new Form{Text=c==null?"新建分类":"编辑分类",StartPosition=FormStartPosition.CenterParent,Size=new Size(440,245),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Paper}){
   var lay=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),ColumnCount=1,RowCount=4};d.Controls.Add(lay);lay.Controls.Add(Theme.Label("分类名称",11,true));var tb=Theme.Text(c==null?"":c.name);lay.Controls.Add(tb);
   Color col=c==null?Theme.Pine:Theme.CategoryColor(c);var pick=Theme.Button("选择分类颜色",(o,e)=>{});pick.BackColor=col;pick.ForeColor=Color.White;pick.Click+=(o,e)=>{using(var cd=new ColorDialog{Color=col}){if(cd.ShowDialog(d)==DialogResult.OK){col=cd.Color;pick.BackColor=col;}}};lay.Controls.Add(pick);
   var ok=Theme.Button("保存分类",(o,e)=>{string n=tb.Text.Trim();if(n.Length==0||Data.categories.Any(x=>x.name==n&&x!=c)){MessageBox.Show(d,"请输入不重复的分类名称。");return;}if(c==null){c=new Category{id=NewId(),mark=n.Substring(0,1)};Data.categories.Add(c);}c.name=n;c.color=ColorTranslator.ToHtml(col);if(Save()){view=c.id;d.DialogResult=DialogResult.OK;}} ,true);lay.Controls.Add(ok);d.AcceptButton=ok;d.ShowDialog(this);Render();
  }
 }
 void DeleteCategory(Category c){if(Data.categories.Count<=1){MessageBox.Show(this,"至少保留一个分类。");return;}if(Data.skills.Any(s=>s.category==c.id)){MessageBox.Show(this,"请先编辑技能包并移动到其他分类。");return;}if(MessageBox.Show(this,"删除空分类「"+c.name+"」？","确认",MessageBoxButtons.YesNo)==DialogResult.Yes){Data.categories.Remove(c);view="all";Save();Render();}}
 public void EditSkill(Skill original){
  var category=Cat(view)??Data.categories[0];var s=original==null?new Skill{id=NewId(),category=category.id,name="",version="v1.0",notes="",content="",tags="",created=Now(),updated=Now(),images=new List<Asset>(),files=new List<Asset>(),history=new List<Revision>()}:SnapshotSkill(original);
  using(var ed=new Editor(this,s,original!=null)){if(ed.ShowDialog(this)==DialogResult.OK){if(original!=null){s.history.Insert(0,Snapshot(original));Data.skills[Data.skills.FindIndex(x=>x.id==s.id)]=s;}else Data.skills.Add(s);s.updated=Now();view=s.category;ResetFilters(false);Save();Render();}}
 }
 void Detail(Skill s){
  using(var d=new DetailDialog(this,s)){var r=d.ShowDialog(this);if(r==DialogResult.Retry)EditSkill(s);else if(r==DialogResult.Abort&&MessageBox.Show(this,"删除此技能包和历史记录？建议先备份。","确认删除",MessageBoxButtons.YesNo)==DialogResult.Yes){Data.skills.RemoveAll(x=>x.id==s.id);Save();Render();}else Render();}
 }
 public void Copy(string s){try{if(!String.IsNullOrEmpty(s)){Clipboard.SetText(s);MessageBox.Show(this,"技能内容已复制。","火箭技能台");}else MessageBox.Show(this,"此技能没有文字内容。");}catch(Exception e){MessageBox.Show(this,e.Message);}}
 public void ExportSkill(Skill s){if(!ConfirmPlainExport())return;try{using(var d=new SaveFileDialog{Filter="技能说明 TXT|*.txt",FileName=SafeName(s.name)+"_"+SafeName(s.version)+".txt"}){if(d.ShowDialog(this)==DialogResult.OK){SecureFiles.ValidateExport(Root,d.FileName);SecureFiles.AtomicWrite(d.FileName,tmp=>SecureFiles.WriteTextNew(tmp,"技能："+s.name+"\r\n版本："+s.version+"\r\n分类："+Cat(s.category).name+"\r\n\r\n"+s.content+"\r\n\r\n使用说明：\r\n"+s.notes,true));}}}catch(Exception ex){MessageBox.Show(this,"导出失败："+ex.Message);}}
 public void ExportRevision(Revision v){if(!ConfirmPlainExport())return;
  using(var dlg=new SaveFileDialog{Filter="技能预设包 ZIP|*.zip",FileName=SafeName(v.name)+"_"+SafeName(v.version)+".zip"}){
   if(dlg.ShowDialog(this)!=DialogResult.OK)return;
   try{
    SecureFiles.ValidateExport(Root,dlg.FileName);SecureFiles.AtomicWrite(dlg.FileName,temp=>WriteRevisionZip(v,temp));
    MessageBox.Show(this,"已导出版本 "+v.version+" 的技能包。");
   }catch(Exception e){MessageBox.Show(this,"导出失败："+e.Message);}
  }
 }
 void WriteRevisionZip(Revision v,string dest){
    using(var zip=ZipFile.Open(dest,ZipArchiveMode.Create)){
     WriteZipText(zip,"SKILL.md",v.content??"");
     WriteZipText(zip,"说明.txt","名称："+v.name+"\r\n版本："+v.version+"\r\n分类："+(Cat(v.category)==null?"":Cat(v.category).name)+"\r\n云端链接："+v.cloud+"\r\n更新："+v.updated+"\r\n\r\n"+v.notes);
     WriteZipText(zip,"版本信息.json",json.Serialize(new{v.name,v.version,v.tags,v.cloud,v.updated,v.quality,v.rating}));
     int index=0;foreach(var a in v.images){string path=AssetPath(a);if(File.Exists(path))WriteAssetZip(zip,"效果图/"+(++index).ToString("D3")+"_"+SafeName(Path.GetFileName(a.name)),path);}
     index=0;foreach(var a in v.files){string path=AssetPath(a);if(File.Exists(path))WriteAssetZip(zip,"附件/"+(++index).ToString("D3")+"_"+SafeName(Path.GetFileName(a.name)),path);}
    }
 }
 void WriteZipText(ZipArchive z,string path,string txt){using(var w=new StreamWriter(z.CreateEntry(path).Open(),new UTF8Encoding(false)))w.Write(txt??"");}
 string SafeName(string n){n=n??"skill";foreach(char c in Path.GetInvalidFileNameChars())n=n.Replace(c,'_');n=Regex.Replace(n,@"[\u202A-\u202E\u2066-\u2069]","");n=n.Trim().TrimEnd('.');if(n.Length>100)n=n.Substring(0,100).TrimEnd(' ','.');if(n.Length==0)n="skill";return n;}
 public bool ValidWeb(string url){Uri u;return !String.IsNullOrWhiteSpace(url)&&url.Length<=4096&&!url.Any(Char.IsControl)&&Uri.TryCreate(url,UriKind.Absolute,out u)&&(u.Scheme==Uri.UriSchemeHttp||u.Scheme==Uri.UriSchemeHttps)&&!String.IsNullOrEmpty(u.Host)&&String.IsNullOrEmpty(u.UserInfo);}
 public void OpenCloud(string url){if(!ValidWeb(url)){MessageBox.Show(this,"链接无效。");return;}try{var u=new Uri(url);if(MessageBox.Show(this,"即将打开外部网站：\r\n"+u.DnsSafeHost+"\r\n请确认这是你信任的网站。","外部链接",MessageBoxButtons.OKCancel)==DialogResult.OK)Process.Start(new ProcessStartInfo(u.AbsoluteUri){UseShellExecute=true});}catch(Exception e){MessageBox.Show(this,e.Message);}}
 public string NextVersion(string value){var m=Regex.Match(value??"","^(v?)([0-9]+)(?:\\.([0-9]+))?(?:\\.([0-9]+))?$",RegexOptions.IgnoreCase);if(!m.Success)return "v1.1";int n;if(m.Groups[4].Success&&Int32.TryParse(m.Groups[4].Value,out n)&&n<999999)return "v"+m.Groups[2].Value+"."+m.Groups[3].Value+"."+(n+1);if(m.Groups[3].Success&&Int32.TryParse(m.Groups[3].Value,out n)&&n<999999)return "v"+m.Groups[2].Value+"."+(n+1);return "v"+m.Groups[2].Value+".1";}
 bool IsText(string path){return new[]{".txt",".md",".markdown",".json",".yaml",".yml",".csv",".ini"}.Contains(Path.GetExtension(path).ToLowerInvariant());}
 internal static bool SafeArchiveName(string value){
  if(String.IsNullOrWhiteSpace(value)||value.Length>1024||value.Any(Char.IsControl)||value.IndexOf(':')>=0)return false;
  string path=value.Replace('\\','/');if(path.StartsWith("/"))return false;
  return path.Split('/').All(part=>part.Length>0&&part!="."&&part!="..");
 }
 bool IsSafeArchiveAsset(string path){return IsImage(path)||IsText(path)||new[]{".pdf",".docx",".xlsx",".pptx"}.Contains(Path.GetExtension(path).ToLowerInvariant());}
 public Skill NewImported(string file,string catId){return new Skill{id=NewId(),category=catId,name=Path.GetFileNameWithoutExtension(file),version="v1.0",content="",notes="",tags="",cloud="",created=Now(),updated=Now(),images=new List<Asset>(),files=new List<Asset>(),history=new List<Revision>()};}
 public List<Asset> ReadPackage(Skill target,string file,bool replaceText){
  var created=new List<Asset>();var imgs=new List<Asset>();var attachments=new List<Asset>();var snippets=new List<Asset>();long snippetLimit=3L*1024*1024;
  try{
   using(var source=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
   bool isZip=Path.GetExtension(file).Equals(".zip",StringComparison.OrdinalIgnoreCase);if(isZip){if(source.Length>SecureFiles.MaxAsset)throw new IOException("ZIP 文件超过 2GB。");ZipPreflight.Validate(source);}
   Asset original=AddAssetStream(file,source);created.Add(original);source.Position=0;
   if(isZip){
    attachments.Add(original);snippetLimit=512*1024;
    using(var zip=new ZipArchive(source,ZipArchiveMode.Read,true)){
     if(zip.Entries.Count>SecureFiles.MaxEntries)throw new IOException("压缩包条目过多。");long total=0;int skipped=0,accepted=0;
     foreach(var en in zip.Entries){
      if(!SafeArchiveName(en.FullName)||String.IsNullOrEmpty(en.Name)||en.FullName.StartsWith("__MACOSX/")||!IsSafeArchiveAsset(en.Name)){skipped++;continue;}
      if(++accepted>500||en.Length>25L*1024*1024||total+en.Length>200L*1024*1024){skipped++;continue;}
      total+=en.Length;string ext=SecureFiles.AssetExtension(en.Name);
      var asset=new Asset{name=en.FullName.Replace('\\','/'),path=NewId()+ext};string dest=AssetPath(asset);created.Add(asset);
      using(var input=en.Open())WriteProtected(dest,AssetContext(dest),output=>SecureFiles.CopyBounded(input,output,25L*1024*1024,en.Length));
      if(IsImage(en.Name))imgs.Add(asset);else attachments.Add(asset);
      if(IsText(en.Name)&&en.Length<=snippetLimit)snippets.Add(asset);
     }
     target.notes=(target.notes??"").Trim()+"\r\nZIP 导入："+Path.GetFileName(file)+"，识别 "+imgs.Count+" 张图、"+snippets.Count+" 个文本，跳过 "+skipped+" 个目录或不支持/超限条目。";
    }
   }else if(IsImage(file)){imgs.Add(original);}else{attachments.Add(original);if(IsText(file)&&source.Length<=3L*1024*1024)snippets.Add(original);}
   }
   if(snippets.Count>0){
    Func<Asset,string> readSnippet=a=>ReadProtectedText(AssetPath(a),AssetContext(a.path),snippetLimit);
    var ordered=snippets.OrderBy(a=>Path.GetFileName(a.name).Equals("SKILL.md",StringComparison.OrdinalIgnoreCase)?0:Path.GetFileName(a.name).Equals("README.md",StringComparison.OrdinalIgnoreCase)?1:2).ThenBy(a=>a.name).ToList();
    var primary=ordered.FirstOrDefault(a=>Path.GetFileName(a.name).Equals("SKILL.md",StringComparison.OrdinalIgnoreCase));var texts=primary!=null?new List<Asset>{primary}:ordered.Where(a=>Path.GetFileName(a.name)!="版本信息.json").ToList();
    var b=new StringBuilder();string firstText=readSnippet(ordered[0]);foreach(var a in texts){string value=Object.ReferenceEquals(a,ordered[0])?firstText:readSnippet(a);if(b.Length+value.Length>3000000)break;if(texts.Count>1)b.Append("\r\n===== "+a.name+" =====\r\n");b.Append(value);b.Append("\r\n");}
    string text=b.ToString().Trim();if(text.Length>0)target.content=replaceText?text:((target.content??"").Trim()+"\r\n"+text).Trim();
    var versionManifest=snippets.FirstOrDefault(a=>Path.GetFileName(a.name)=="版本信息.json");if(versionManifest!=null){try{var meta=json.DeserializeObject(Object.ReferenceEquals(versionManifest,ordered[0])?firstText:readSnippet(versionManifest)) as Dictionary<string,object>;if(meta!=null){if(meta.ContainsKey("version"))target.version=Convert.ToString(meta["version"]);if(meta.ContainsKey("quality")&&new[]{"待测试","已验证","待优化"}.Contains(Convert.ToString(meta["quality"])))target.quality=Convert.ToString(meta["quality"]);int score;if(meta.ContainsKey("rating")&&Int32.TryParse(Convert.ToString(meta["rating"]),out score)&&score>=0&&score<=10)target.rating=score;if(String.IsNullOrEmpty(target.cloud)&&meta.ContainsKey("cloud")&&ValidWeb(Convert.ToString(meta["cloud"])))target.cloud=Convert.ToString(meta["cloud"]);}}catch{}}
    var match=Regex.Match(firstText,@"(?im)^version\s*:\s*[""']?(v?[0-9][0-9.a-zA-Z-]*)");if(match.Success)target.version=match.Groups[1].Value;
   }
   target.images.AddRange(imgs);target.files.AddRange(attachments);target.updated=Now();return created;
  }catch{foreach(var a in created){try{File.Delete(AssetPath(a));}catch{}}throw;}
 }
 List<string> ExpandPaths(IEnumerable<string> paths){
  var result=new List<string>();foreach(var path in paths){try{if(File.Exists(path))result.Add(path);else if(Directory.Exists(path))result.AddRange(Directory.GetFiles(path).Where(x=>new[]{".zip",".txt",".md",".json",".yaml",".yml"}.Contains(Path.GetExtension(x).ToLowerInvariant())));}catch(Exception ex){MessageBox.Show(this,ex.Message);}}
  return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
 }
 void ImportSkills(){using(var d=new OpenFileDialog{Multiselect=true,Filter="技能包及文件|*.txt;*.md;*.json;*.zip;*.yaml;*.yml;*.pdf;*.docx;*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|所有文件|*.*"}){if(d.ShowDialog(this)==DialogResult.OK)PreviewImport(d.FileNames.ToList());}}
 void ImportFolder(){using(var d=new FolderBrowserDialog{Description="选择含 ZIP / MD / TXT / JSON 的文件夹（仅扫描当前层）",ShowNewFolderButton=false}){if(d.ShowDialog(this)==DialogResult.OK)PreviewImport(ExpandPaths(new[]{d.SelectedPath}));}}
 void PreviewImport(List<string> paths){
  if(paths.Count==0){MessageBox.Show(this,"未找到可导入的技能文件。");return;}
  List<string> selectedFinal=null;string catFinal=null;int modeFinal=0;
  using(var dlg=new Form{Text="批量导入 · 确认分类与重复处理",StartPosition=FormStartPosition.CenterParent,Size=new Size(820,590),MinimumSize=new Size(700,470),BackColor=Theme.Paper,Font=Theme.Font(10)}){
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Padding=new Padding(16)};layout.RowStyles.Add(new RowStyle(SizeType.Absolute,108));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,55));dlg.Controls.Add(layout);
   var controls=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=true};controls.Controls.Add(Theme.Label("导入目标分类",12,true));var category=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=180,Font=Theme.Font(11)};foreach(var c in Data.categories)category.Items.Add(c.name);category.SelectedIndex=Math.Max(0,Data.categories.FindIndex(c=>c.id==view));controls.Controls.Add(category);
   controls.Controls.Add(Theme.Label("同名技能处理",12,true));var duplicates=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=143,Font=Theme.Font(11)};duplicates.Items.AddRange(new[]{"跳过重复（推荐）","更新旧技能","仍然新建"});duplicates.SelectedIndex=0;controls.Controls.Add(duplicates);
   controls.Controls.Add(Theme.Label("勾选想要导入的文件；同名检查仅针对所选分类。",10,false,Theme.Muted));layout.Controls.Add(controls,0,0);
   var list=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,HorizontalScrollbar=true,Font=Theme.Font(10),BackColor=Color.White};foreach(var p in paths)list.Items.Add(p,true);layout.Controls.Add(list,0,1);
   var foot=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,WrapContents=false};layout.Controls.Add(foot,0,2);foot.Controls.Add(Theme.Button("确认批量导入",(o,e)=>{
    var selected=list.CheckedItems.Cast<string>().ToList();if(selected.Count==0){MessageBox.Show(dlg,"至少选择一个文件。");return;}
    catFinal=Data.categories[category.SelectedIndex].id;modeFinal=duplicates.SelectedIndex;selectedFinal=selected;dlg.DialogResult=DialogResult.OK;dlg.Close();
   },true,true));foot.Controls.Add(Theme.Button("取消",(o,e)=>dlg.Close()));foot.Controls.Add(Theme.Button("全不选",(o,e)=>{for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,false);}));foot.Controls.Add(Theme.Button("全选",(o,e)=>{for(int i=0;i<list.Items.Count;i++)list.SetItemChecked(i,true);}));dlg.ShowDialog(this);
  }
  if(selectedFinal!=null)ExecuteImport(selectedFinal,catFinal,modeFinal);
 }
 void ExecuteImport(List<string> paths,string catId,int duplicateMode){
  int n=0,updated=0,skipped=0;var failures=new List<string>();
  using(var progress=new Form{Text="正在导入技能包",Size=new Size(540,145),StartPosition=FormStartPosition.CenterParent,ControlBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,BackColor=Theme.Paper}){
   var label=Theme.Label("准备导入…",11,true);label.Location=new Point(17,16);progress.Controls.Add(label);var bar=new ProgressBar{Location=new Point(17,52),Size=new Size(490,25),Maximum=paths.Count};progress.Controls.Add(bar);progress.Show(this);progress.Refresh();int done=0;UseWaitCursor=true;
   try{foreach(var f in paths){label.Text=(done+1)+"/"+paths.Count+"  "+Path.GetFileName(f);progress.Refresh();try{
    var incoming=NewImported(f,catId);var existing=Data.skills.FirstOrDefault(x=>x.category==catId&&String.Equals(x.name,incoming.name,StringComparison.OrdinalIgnoreCase));
    if(existing!=null&&duplicateMode==0){skipped++;}
    else if(existing!=null&&duplicateMode==1){incoming=SnapshotSkill(existing);incoming.history.Insert(0,Snapshot(existing));incoming.version=NextVersion(existing.version);ReadPackage(incoming,f,true);Data.skills[Data.skills.FindIndex(x=>x.id==existing.id)]=incoming;updated++;}
    else{incoming.quality="待测试";ReadPackage(incoming,f,true);Data.skills.Add(incoming);n++;}
   }catch(Exception ex){failures.Add(Path.GetFileName(f)+"："+ex.Message);}done++;bar.Value=done;progress.Refresh();}}
   finally{UseWaitCursor=false;progress.Close();}
  }
  view=catId;page=0;search.Clear();bool saved=Save();Render();if(!saved){MessageBox.Show(this,"导入结果尚未保存到磁盘，请保留程序打开并备份数据。");return;}string msg="新建 "+n+" 个，更新 "+updated+" 个，跳过 "+skipped+" 个，失败 "+failures.Count+" 个。";if(failures.Count>0)msg+="\r\n"+String.Join("\r\n",failures.Take(8));MessageBox.Show(this,msg,"导入结果");
 }
 void BatchManage(){
  var skills=CurrentSkills();if(skills.Count==0){MessageBox.Show(this,"当前筛选下没有技能包。");return;}
  using(var dlg=new Form{Text="批量管理 · "+skills.Count+" 个技能包",Size=new Size(890,570),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Paper,Font=Theme.Font(10)}){
   var grid=new CheckedListBox{Dock=DockStyle.Fill,CheckOnClick=true,HorizontalScrollbar=true};foreach(var x in skills)grid.Items.Add(x.name+"  |  "+Cat(x.category).name+"  |  "+x.version+"  |  "+Quality(x),false);dlg.Controls.Add(grid);
   var tool=new FlowLayoutPanel{Dock=DockStyle.Top,Height=90,WrapContents=true,Padding=new Padding(8)};dlg.Controls.Add(tool);tool.BringToFront();
   Func<List<Skill>> chosen=()=>grid.CheckedIndices.Cast<int>().Select(i=>skills[i]).ToList();
   tool.Controls.Add(Theme.Button("全选",(o,e)=>{for(int i=0;i<grid.Items.Count;i++)grid.SetItemChecked(i,true);}));
   tool.Controls.Add(Theme.Button("清空选择",(o,e)=>{for(int i=0;i<grid.Items.Count;i++)grid.SetItemChecked(i,false);}));
   tool.Controls.Add(Theme.Button("批量移动分类",(o,e)=>{var sel=chosen();if(sel.Count==0){MessageBox.Show(dlg,"请勾选技能。");return;}using(var c=new Form{Text="移动到分类",Size=new Size(430,175),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Paper}){var cb=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Top,Font=Theme.Font(12)};foreach(var x in Data.categories)cb.Items.Add(x.name);cb.SelectedIndex=0;c.Controls.Add(cb);var b=Theme.Button("移动 "+sel.Count+" 项",(z,y)=>{foreach(var x in sel)x.category=Data.categories[cb.SelectedIndex].id;Save();c.DialogResult=DialogResult.OK;},true);b.Dock=DockStyle.Bottom;c.Controls.Add(b);if(c.ShowDialog(dlg)==DialogResult.OK){dlg.Close();Render();}}}));
   foreach(var state in new[]{"待测试","已验证","待优化"}){string value=state;tool.Controls.Add(Theme.Button("标记"+value,(o,e)=>{var sel=chosen();if(sel.Count==0){MessageBox.Show(dlg,"请勾选技能。");return;}foreach(var x in sel)x.quality=value;Save();dlg.Close();Render();}));}
   tool.Controls.Add(Theme.Button("批量收藏",(o,e)=>{var sel=chosen();if(sel.Count==0)return;foreach(var x in sel)x.favorite=true;Save();dlg.Close();Render();}));
   tool.Controls.Add(Theme.Button("导出选中 ZIP",(o,e)=>{var sel=chosen();if(sel.Count==0){MessageBox.Show(dlg,"请勾选技能。");return;}ExportBatch(sel);},true,true));dlg.ShowDialog(this);
  }
 }
 void ExportBatch(List<Skill> skills){
  if(!ConfirmPlainExport())return;
  using(var dlg=new FolderBrowserDialog{Description="选择导出选中技能包的目标文件夹",ShowNewFolderButton=true}){if(dlg.ShowDialog(this)!=DialogResult.OK)return;int ok=0;var errors=new List<string>();foreach(var x in skills){try{string dest=Path.Combine(dlg.SelectedPath,SafeName(x.name)+"_"+SafeName(x.version)+".zip");int i=2;while(File.Exists(dest))dest=Path.Combine(dlg.SelectedPath,SafeName(x.name)+"_"+SafeName(x.version)+"_"+(i++)+".zip");SecureFiles.ValidateExport(Root,dest);SecureFiles.AtomicWrite(dest,temp=>WriteRevisionZip(x,temp));ok++;}catch(Exception ex){errors.Add(x.name+"："+ex.Message);}}MessageBox.Show(this,"已导出 "+ok+" 个技能包，失败 "+errors.Count+" 个。"+(errors.Count>0?"\r\n"+String.Join("\r\n",errors.Take(5)):""));}
 }
 public bool IsImage(string p){return new[]{".png",".jpg",".jpeg",".gif",".bmp",".tif",".tiff",".webp"}.Contains(Path.GetExtension(p).ToLowerInvariant());}
 bool ConfirmPlainExport(){return Vault.Active==null||MessageBox.Show(this,"导出的文件将是明文，接收者不需要密码。确认导出？","明文导出提示",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes;}
 void SecurityMenu(){
  bool generate=false,lockNow=false;using(var f=new Form{Text="安全与加密发布",StartPosition=FormStartPosition.CenterParent,Size=new Size(560,300),BackColor=Theme.Paper,Font=Theme.Font(10)}){
   var p=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(18,12,12,8)};f.Controls.Add(p);
   p.Controls.Add(Theme.Label(Vault.Active==null?"当前库：未加密":"当前库：已加密并解锁",17,true));
   p.Controls.Add(Theme.Label("创建新发布包：下载无需密码，打开必须解锁。",11,false,Theme.Muted));
   p.Controls.Add(Theme.Button("生成加密发布包",(o,e)=>{generate=true;f.DialogResult=DialogResult.OK;},true));
   if(Vault.Active==null){p.Controls.Add(Theme.Button("旧版界面启动锁（不加密）",(o,e)=>PasswordGate.Settings(f,Root)));p.Controls.Add(Theme.Label("原库不覆盖。测试新包后再自行保管旧库。",10,false,Theme.Muted));}
   else{p.Controls.Add(Theme.Button("立即退出并锁定",(o,e)=>{lockNow=true;f.DialogResult=DialogResult.OK;}));p.Controls.Add(Theme.Label("用新密码再次生成发布包，不会撤销旧包。",10,false,Theme.Muted));}
   f.ShowDialog(this);
  }
  if(generate)CreateEncryptedRelease();else if(lockNow)Close();
 }
 void CreateEncryptedRelease(){
  try{if(!Save())return;using(var d=new SaveFileDialog{FileName="火箭技能台_加密发布_"+DateTime.Now.ToString("yyyyMMdd_HHmm")+".zip",Filter="加密发布 ZIP|*.zip"}){
   if(d.ShowDialog(this)!=DialogResult.OK)return;SecureFiles.ValidateExport(Root,d.FileName);
   using(var v=Vault.PromptNew(this)){if(v==null)return;UseWaitCursor=true;try{ExportEncryptedRelease(d.FileName,v);}finally{UseWaitCursor=false;}}
   MessageBox.Show(this,"加密发布包已生成。请解压到新文件夹并先测试密码及恢复密钥。仅分享这个新包；原库及旧版下载包没有被加密或删除。");
  }}catch(Exception ex){MessageBox.Show(this,"生成加密包失败，原库未改动："+ex.Message);}
 }
 void ExportEncryptedRelease(string target,Vault destVault){
  const string basePath="火箭技能台/",dataPath="火箭技能台/技能库数据/";
  // Whitelist app files, never copy the original data directory or unrelated files.
  string folder=AppDomain.CurrentDomain.BaseDirectory;
  SecureFiles.AtomicWrite(target,temp=>{
   using(var zip=ZipFile.Open(temp,ZipArchiveMode.Create)){
    string[] appFiles={"RocketSkillDesk.cs","UpdateChecker.cs","HolidayRibbon.cs","Vault.cs","SecurityTests.cs","RocketSkillDesk.ico","launch.cmd","test-security.cmd","README.md","使用说明.txt"};
    foreach(string name in appFiles){string f=Path.Combine(folder,name);if(!SecureFiles.ExistsNoLink(f))throw new IOException("缺少程序文件："+name);zip.CreateEntryFromFile(f,basePath+name,CompressionLevel.Optimal);}
    WriteZipText(zip,dataPath+"vault.json",destVault.HeaderText());
    WriteZipText(zip,basePath+"加密发布说明.txt","本发布包含加密技能库。完整解压，双击 launch.cmd。必须输入管理员发布密码或恢复密钥；明文导出将不受密码保护。需 .NET Framework 4.7.2 或更高。");
    byte[] index=Encoding.UTF8.GetBytes(json.Serialize(Data));
    try{using(var o=zip.CreateEntry(dataPath+"skills.json",CompressionLevel.NoCompression).Open())destVault.Seal(o,"index",s=>s.Write(index,0,index.Length));}finally{Array.Clear(index,0,index.Length);}
    foreach(var a in AllAssets(Data).GroupBy(x=>x.path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())){
     string f=AssetPath(a);if(f==null||!SecureFiles.ExistsNoLink(f))throw new IOException("附件缺失："+a.name);
     using(var o=zip.CreateEntry(dataPath+"assets/"+a.path,CompressionLevel.NoCompression).Open())destVault.Seal(o,AssetContext(f),s=>CopyProtected(f,AssetContext(f),s,SecureFiles.MaxAsset));
    }
   }
  });
 }
 void BackupEncrypted(){if(!Save())return;using(var d=new SaveFileDialog{FileName="火箭技能台_加密备份_"+DateTime.Now.ToString("yyyyMMdd_HHmm")+".zip",Filter="加密完整备份|*.zip"}){
   if(d.ShowDialog(this)!=DialogResult.OK)return;try{SecureFiles.ValidateExport(Root,d.FileName);UseWaitCursor=true;ExportEncryptedRelease(d.FileName,Vault.Active);MessageBox.Show(this,"加密完整备份已生成。恢复时请解压到新文件夹并输入原密码。");}catch(Exception ex){MessageBox.Show(this,ex.Message);}finally{UseWaitCursor=false;}
  }}
 void Backup(){
  if(Vault.Active!=null){BackupEncrypted();return;}
  if(!Save())return;using(var d=new SaveFileDialog{FileName="火箭技能台备份_"+DateTime.Now.ToString("yyyyMMdd_HHmm")+".zip",Filter="技能库完整备份|*.zip"}){if(d.ShowDialog(this)!=DialogResult.OK)return;
   try{SecureFiles.ValidateExport(Root,d.FileName);SecureFiles.AtomicWrite(d.FileName,temp=>{
    using(var z=ZipFile.Open(temp,ZipArchiveMode.Create)){z.CreateEntryFromFile(DataPath,"skills.json",CompressionLevel.Optimal);foreach(var a in AllAssets(Data).GroupBy(x=>x.path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First())){string path=AssetPath(a);if(path==null||!File.Exists(path))throw new IOException("附件缺失，无法生成完整备份："+a.name);z.CreateEntryFromFile(path,"assets/"+a.path,CompressionLevel.Optimal);}}
   });MessageBox.Show(this,"已备份技能内容、关联效果图、附件及历史版本。不包含启动锁密码校验文件。");}catch(Exception e){MessageBox.Show(this,e.Message);}
  }
 }
 void Restore(){
  using(var d=new OpenFileDialog{Filter="技能库备份|*.zip;*.json|桌面版 ZIP|*.zip|旧网页 JSON|*.json"}){
   if(d.ShowDialog(this)!=DialogResult.OK)return;
   if(MessageBox.Show(this,"导入完整备份将替换当前技能库。请先确认已备份当前数据。继续？","恢复备份",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
   var before=Data;var created=new List<Asset>();bool committed=false;
   try{
    if(Path.GetExtension(d.FileName).Equals(".json",StringComparison.OrdinalIgnoreCase)){ImportLegacy(d.FileName,created);committed=true;view="all";Render();MessageBox.Show(this,"旧版网页技能库已迁移到桌面版。");return;}
    LibraryData incoming;
    using(var source=new FileStream(d.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){
    if(source.Length>SecureFiles.MaxRestore)throw new IOException("备份文件超过 20GB。");ZipPreflight.Validate(source);
    using(var z=new ZipArchive(source,ZipArchiveMode.Read,true)){
     if(z.Entries.Count>SecureFiles.MaxEntries)throw new IOException("备份条目超过限制。");
     if(z.Entries.Any(e=>e.FullName.Replace('\\','/').EndsWith("/vault.json",StringComparison.OrdinalIgnoreCase)||e.FullName.Equals("vault.json",StringComparison.OrdinalIgnoreCase)))throw new IOException("这是加密完整备份。请将整个ZIP解压到新文件夹，双击 launch.cmd 并输入原密码；不会替换当前库。");
     var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
     foreach(var e in z.Entries){string key=e.FullName.Replace('\\','/');if(key=="skills.json"||key.StartsWith("assets/",StringComparison.OrdinalIgnoreCase)&&SecureFiles.ValidAssetName(key.Substring(7))){if(entries.ContainsKey(key))throw new IOException("备份包含重复的索引或资产名称。");entries.Add(key,e);}}
     ZipArchiveEntry idx;if(!entries.TryGetValue("skills.json",out idx)||idx.Length>SecureFiles.MaxIndex)throw new IOException("缺少有效技能索引。");
     string text;using(var input=idx.Open())using(var ms=new MemoryStream()){SecureFiles.CopyBounded(input,ms,SecureFiles.MaxIndex,idx.Length);ms.Position=0;using(var sr=new StreamReader(ms,Encoding.UTF8,true))text=sr.ReadToEnd();}
     incoming=json.Deserialize<LibraryData>(text);Validate(incoming);
     var all=AllAssets(incoming).ToList();var map=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);long total=0;
     foreach(var group in all.GroupBy(a=>a.path,StringComparer.OrdinalIgnoreCase)){ZipArchiveEntry e;if(!entries.TryGetValue("assets/"+group.Key,out e))throw new IOException("备份缺少附件："+group.Key);
      if(e.Length>SecureFiles.MaxAsset||total>SecureFiles.MaxRestore-e.Length)throw new IOException("备份解压容量超过安全限制。");total+=e.Length;}
     foreach(var group in all.GroupBy(a=>a.path,StringComparer.OrdinalIgnoreCase)){var e=entries["assets/"+group.Key];var a=new Asset{name=group.First().name,path=NewId()+SecureFiles.AssetExtension(group.Key)};created.Add(a);string dest=AssetPath(a);using(var input=e.Open())WriteProtected(dest,AssetContext(dest),output=>SecureFiles.CopyBounded(input,output,SecureFiles.MaxAsset,e.Length));map[group.Key]=a.path;}
     foreach(var a in all)a.path=map[a.path];
    }}
    Data=incoming;RenameLegacyDesignCategory(Data);EnsureStoryboard(Data);if(Data.schemaVersion<130){EnsureAnimation(Data);Data.schemaVersion=130;}OrderCategories(Data);if(!Save())throw new IOException("无法保存恢复结果。");committed=true;created.Clear();view="all";Render();MessageBox.Show(this,"完整技能库已恢复。");
   }catch(Exception ex){if(committed){MessageBox.Show(this,"数据已恢复并保存，但界面刷新失败，请重新启动："+ex.Message);return;}Data=before;foreach(var a in created){try{File.Delete(AssetPath(a));}catch{}}Render();MessageBox.Show(this,"恢复失败；原技能库未被替换："+ex.Message);}
  }
 }
 void ImportLegacy(string path,List<Asset> created){
  var obj=json.DeserializeObject(SecureFiles.ReadText(path,SecureFiles.MaxLegacy)) as Dictionary<string,object>;if(obj==null||!obj.ContainsKey("categories")||!obj.ContainsKey("skills"))throw new Exception("不是旧版技能库备份。");
  var incoming=new LibraryData{categories=new List<Category>(),skills=new List<Skill>()};
  foreach(var v in Arr(obj["categories"])){var c=(Dictionary<string,object>)v;incoming.categories.Add(new Category{id=Str(c,"id"),name=Str(c,"name"),color=Str(c,"color"),mark=Str(c,"mark")});}
  foreach(var v in Arr(obj["skills"])){var x=(Dictionary<string,object>)v;var s=new Skill{id=Str(x,"id"),created=Now(),favorite=x.ContainsKey("favorite")&&Convert.ToBoolean(x["favorite"]),history=new List<Revision>()};ReadLegacyRevision(s,x,created);if(x.ContainsKey("history"))foreach(var h in Arr(x["history"])){var r=new Revision();ReadLegacyRevision(r,(Dictionary<string,object>)h,created);s.history.Add(r);}incoming.skills.Add(s);}
  Validate(incoming);RenameLegacyDesignCategory(incoming);EnsureStoryboard(incoming);EnsureAnimation(incoming);OrderCategories(incoming);incoming.schemaVersion=130;Data=incoming;if(!Save())throw new IOException("无法保存迁移结果。");created.Clear();
 }
 static object[] Arr(object o){var a=o as object[];return a??new object[0];}
 static string Str(Dictionary<string,object> d,string key){return d.ContainsKey(key)?Convert.ToString(d[key]):"";}
 void ReadLegacyRevision(Revision r,Dictionary<string,object> x,List<Asset> created){r.name=Str(x,"name");r.category=Str(x,"category");r.version=Str(x,"version");r.content=Str(x,"content");r.notes=Str(x,"notes");r.tags=Str(x,"tags");r.quality=Str(x,"quality");r.cloud=Str(x,"cloud");r.updated=Now();r.cover=x.ContainsKey("cover")?Convert.ToInt32(x["cover"]):0;r.images=LegacyAssets(x,"images",created);r.files=LegacyAssets(x,"files",created);}
 List<Asset> LegacyAssets(Dictionary<string,object> d,string key,List<Asset> created){var list=new List<Asset>();if(!d.ContainsKey(key))return list;foreach(var v in Arr(d[key])){var a=(Dictionary<string,object>)v;string raw=Str(a,"data"),name=Str(a,"name");int i=raw.IndexOf(',');if(i<0||!raw.Substring(0,i).EndsWith(";base64"))continue;if(raw.Length>36L*1024*1024)throw new IOException("旧版单个附件超过 25MB。");var ext=SecureFiles.AssetExtension(name);string file=NewId()+ext;byte[] bytes=Convert.FromBase64String(raw.Substring(i+1));if(bytes.LongLength>25L*1024*1024){Array.Clear(bytes,0,bytes.Length);throw new IOException("旧版附件超过安全限制。");}var asset=new Asset{name=Path.GetFileName(name),path=file};created.Add(asset);string dest=AssetPath(asset);try{WriteProtected(dest,AssetContext(dest),fs=>fs.Write(bytes,0,bytes.Length));}finally{Array.Clear(bytes,0,bytes.Length);}list.Add(asset);}return list;}
 }
 class Editor:Form{
  Desk desk; Skill s; TextBox name,version,tags,content,notes,cloud;ComboBox category,quality;NumericUpDown rating;FlowLayoutPanel images,files;List<Asset> added=new List<Asset>();bool committed=false;
  public Editor(Desk owner,Skill skill,bool updating){desk=owner;s=skill;Text=updating?"编辑 / 更新技能包":"新建技能包";BackColor=Theme.Paper;Font=Theme.Font(10);Size=new Size(1050,850);MinimumSize=new Size(800,650);StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.Dpi;
   var table=new TableLayoutPanel{Dock=DockStyle.Fill,RowCount=3,ColumnCount=1};table.RowStyles.Add(new RowStyle(SizeType.Absolute,66));table.RowStyles.Add(new RowStyle(SizeType.Percent,100));table.RowStyles.Add(new RowStyle(SizeType.Absolute,64));Controls.Add(table);
   var heading=new Panel{BackColor=Theme.Pine,Dock=DockStyle.Fill};var h=Theme.Label(updating?"更新技能预设":"新建技能预设",18,true,Color.White);h.Location=new Point(22,15);heading.Controls.Add(h);table.Controls.Add(heading,0,0);
   var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(20,14,20,15)};table.Controls.Add(scroll,0,1);
   var form=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,GrowStyle=TableLayoutPanelGrowStyle.AddRows,Padding=new Padding(0,0,0,10)};scroll.Controls.Add(form);
   var meta=new TableLayoutPanel{Dock=DockStyle.Top,Height=88,ColumnCount=3,RowCount=2};meta.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,51));meta.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,31));meta.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,18));meta.RowStyles.Add(new RowStyle(SizeType.Absolute,29));meta.RowStyles.Add(new RowStyle(SizeType.Absolute,38));meta.Controls.Add(Theme.Label("技能名称",11,true),0,0);meta.Controls.Add(Theme.Label("所属分类",11,true),1,0);meta.Controls.Add(Theme.Label("版本号",11,true),2,0);
   name=Theme.Text(s.name);meta.Controls.Add(name,0,1);category=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill,Font=Theme.Font(11)};foreach(var c in desk.Data.categories)category.Items.Add(c.name);category.SelectedIndex=Math.Max(0,desk.Data.categories.FindIndex(c=>c.id==s.category));meta.Controls.Add(category,1,1);version=Theme.Text(updating?desk.NextVersion(s.version):s.version);meta.Controls.Add(version,2,1);form.Controls.Add(meta);
   var testRow=new FlowLayoutPanel{Dock=DockStyle.Top,Height=48,WrapContents=false};testRow.Controls.Add(Theme.Label("技能状态",11,true));quality=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Width=145,Font=Theme.Font(11)};quality.Items.AddRange(new[]{"待测试","已验证","待优化"});quality.SelectedIndex=Math.Max(0,quality.Items.IndexOf(s.quality??"待测试"));testRow.Controls.Add(quality);testRow.Controls.Add(Theme.Label("自评（0=未评分）",11,true));rating=new NumericUpDown{Minimum=0,Maximum=10,Value=Math.Max(0,Math.Min(s.rating,10)),Width=70,Font=Theme.Font(11)};testRow.Controls.Add(rating);form.Controls.Add(testRow);
   form.Controls.Add(Theme.Label("主题标签（用逗号分隔，可在主页筛选）",11,true));tags=Theme.Text(s.tags);tags.Height=33;tags.Dock=DockStyle.Top;form.Controls.Add(tags);
   form.Controls.Add(Theme.Label("云端链接（选填）",11,true));cloud=Theme.Text(s.cloud);cloud.Height=33;cloud.Dock=DockStyle.Top;form.Controls.Add(cloud);
   form.Controls.Add(Theme.Label("技能内容 / 完整预设指令",11,true));content=Theme.Text(s.content,true);content.Height=235;content.Dock=DockStyle.Top;form.Controls.Add(content);
   form.Controls.Add(Theme.Label("使用说明 / 更新记录",11,true));notes=Theme.Text(s.notes,true);notes.Height=95;notes.Dock=DockStyle.Top;form.Controls.Add(notes);
   var imgHead=new FlowLayoutPanel{Dock=DockStyle.Top,Height=45,WrapContents=false};imgHead.Controls.Add(Theme.Label("制作效果图",12,true));imgHead.Controls.Add(Theme.Button("＋ 添加图片",(o,e)=>Add(true)));imgHead.Controls.Add(Theme.Label("支持多图、点击预览、设置封面",10,false,Theme.Muted));form.Controls.Add(imgHead);
   images=new FlowLayoutPanel{Dock=DockStyle.Top,Height=190,AutoScroll=true,WrapContents=false,BackColor=Color.White,Padding=new Padding(8)};form.Controls.Add(images);
   var fileHead=new FlowLayoutPanel{Dock=DockStyle.Top,Height=45,WrapContents=false};fileHead.Controls.Add(Theme.Label("技能包附件",12,true));fileHead.Controls.Add(Theme.Button("＋ 添加文件",(o,e)=>Add(false)));fileHead.Controls.Add(Theme.Label("ZIP、TXT、MD、JSON 等",10,false,Theme.Muted));form.Controls.Add(fileHead);
   files=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,BackColor=Color.White,Padding=new Padding(8)};form.Controls.Add(files);
   var footer=new FlowLayoutPanel{Dock=DockStyle.Fill,BackColor=Color.White,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(12,10,12,5)};var save=Theme.Button(updating?"保存更新":"保存技能包",(o,e)=>Commit(),true,true);footer.Controls.Add(save);footer.Controls.Add(Theme.Button("取消",(o,e)=>Close()));footer.Controls.Add(Theme.Button("导入 ZIP / 更新文件",(o,e)=>UpdateFromFile()));table.Controls.Add(footer,0,2);
   form.AutoSize=true;form.GrowStyle=TableLayoutPanelGrowStyle.AddRows;ReloadAssets();
   FormClosed+=(o,e)=>{if(!committed)foreach(var a in added){try{File.Delete(desk.AssetPath(a));}catch{}}};
  }
  void Add(bool img){using(var d=new OpenFileDialog{Multiselect=true,Filter=img?"图片|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff;*.webp":"所有文件|*.*"}){if(d.ShowDialog(this)!=DialogResult.OK)return;foreach(var f in d.FileNames){try{var a=desk.AddAsset(f);added.Add(a);if(img)s.images.Add(a);else s.files.Add(a);}catch(Exception ex){MessageBox.Show(this,ex.Message);}}ReloadAssets();}}
  void Clear(Control c){while(c.Controls.Count>0){var x=c.Controls[0];c.Controls.RemoveAt(0);DisposeTree(x);x.Dispose();}}
  static void DisposeTree(Control c){foreach(Control x in c.Controls)DisposeTree(x);var p=c as PictureBox;if(p!=null&&p.Image!=null){p.Image.Dispose();p.Image=null;}}
  void ReloadAssets(){
   Clear(images);Clear(files);
   if(s.images.Count==0)images.Controls.Add(Theme.Label("尚未添加效果图",10,false,Theme.Muted));
   for(int i=0;i<s.images.Count;i++){int idx=i;var a=s.images[i];var tile=new Panel{Size=new Size(164,150),Margin=new Padding(3,0,8,0),BackColor=Theme.Pale};var p=new PictureBox{Size=new Size(164,111),Location=new Point(0,0),SizeMode=PictureBoxSizeMode.Zoom,Image=desk.Thumbnail(a,164,111),Cursor=Cursors.Hand};p.Click+=(o,e)=>desk.Preview(a);tile.Controls.Add(p);var cover=Theme.Button(idx==s.cover?"✓ 封面":"设封面",(o,e)=>{s.cover=idx;ReloadAssets();});cover.AutoSize=false;cover.Size=new Size(83,30);cover.Location=new Point(3,116);tile.Controls.Add(cover);var rm=Theme.Button("移除",(o,e)=>{s.images.RemoveAt(idx);if(s.cover>idx)s.cover--;s.cover=Math.Max(0,Math.Min(s.cover,s.images.Count-1));ReloadAssets();});rm.AutoSize=false;rm.Size=new Size(70,30);rm.Location=new Point(90,116);tile.Controls.Add(rm);images.Controls.Add(tile);}
   if(s.files.Count==0)files.Controls.Add(Theme.Label("尚未添加附件",10,false,Theme.Muted));
   foreach(var a in s.files.ToList()){var row=new FlowLayoutPanel{AutoSize=true,WrapContents=false,BackColor=Color.White};var l=Theme.Label(a.name,10,false);l.AutoSize=false;l.Width=440;l.Height=34;row.Controls.Add(l);row.Controls.Add(Theme.Button("另存",(o,e)=>desk.DownloadAsset(a)));row.Controls.Add(Theme.Button("移除",(o,e)=>{s.files.Remove(a);ReloadAssets();}));files.Controls.Add(row);}
  }
  void UpdateFromFile(){
   using(var d=new OpenFileDialog{Multiselect=false,Filter="技能包 / ZIP / 文本|*.zip;*.md;*.txt;*.json;*.yaml;*.yml|所有文件|*.*"}){
    if(d.ShowDialog(this)!=DialogResult.OK)return;
    if(MessageBox.Show(this,"导入将更新当前文字指令（如果文件含可读取文字），同时追加附件和效果图。保存后原版本会保留。继续？","更新当前技能",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    try{s.content=content.Text;s.notes=notes.Text;s.version=version.Text;var assets=desk.ReadPackage(s,d.FileName,true);added.AddRange(assets);content.Text=s.content;notes.Text=s.notes;version.Text=s.version;ReloadAssets();}catch(Exception ex){MessageBox.Show(this,ex.Message);}
   }
  }
  void Commit(){if(String.IsNullOrWhiteSpace(name.Text)){MessageBox.Show(this,"请输入技能名称。");return;}s.name=name.Text.Trim();s.category=desk.Data.categories[category.SelectedIndex].id;s.version=String.IsNullOrWhiteSpace(version.Text)?"v1.0":version.Text.Trim();s.tags=tags.Text.Trim();s.quality=quality.Text;s.rating=(int)rating.Value;s.cloud=cloud.Text.Trim();if(s.cloud.Length>0&&!desk.ValidWeb(s.cloud)){MessageBox.Show(this,"请输入 http:// 或 https:// 开头的云端链接。");return;}s.notes=notes.Text;s.content=content.Text;foreach(var a in added.Where(x=>!s.images.Contains(x)&&!s.files.Contains(x))){try{File.Delete(desk.AssetPath(a));}catch{}}committed=true;DialogResult=DialogResult.OK;Close();}
  protected override void Dispose(bool disposing){if(disposing){if(images!=null)Clear(images);}base.Dispose(disposing);}
 }
 class DetailDialog:Form{
  Desk desk;Skill s;FlowLayoutPanel gallery;Revision shown;
  public DetailDialog(Desk owner,Skill skill){desk=owner;s=skill;shown=s;Text="火箭技能台 · "+s.name;Size=new Size(1050,830);MinimumSize=new Size(800,620);StartPosition=FormStartPosition.CenterParent;BackColor=Theme.Paper;Font=Theme.Font(10);Build(s);}
  void Build(Revision v){
   foreach(Control c in Controls.Cast<Control>().ToList()){DisposeTree(c);Controls.Remove(c);c.Dispose();}
   shown=v;
   var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3};shell.RowStyles.Add(new RowStyle(SizeType.Absolute,86));shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));shell.RowStyles.Add(new RowStyle(SizeType.Absolute,62));Controls.Add(shell);
   var h=new Panel{BackColor=Theme.Pine,Dock=DockStyle.Fill};var lbl=Theme.Label(v.name,19,true,Color.White);lbl.Location=new Point(23,10);h.Controls.Add(lbl);var m=Theme.Label((desk.Cat(v.category)==null?"":desk.Cat(v.category).name)+"   ·   "+v.version+"   ·   "+v.updated,10,false,Color.FromArgb(214,235,218));m.Location=new Point(24,49);h.Controls.Add(m);shell.Controls.Add(h,0,0);
   var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(23,15,22,15)};shell.Controls.Add(scroll,0,1);
   var lay=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,GrowStyle=TableLayoutPanelGrowStyle.AddRows};scroll.Controls.Add(lay);
   if(!String.IsNullOrWhiteSpace(v.cloud)){var linkRow=new FlowLayoutPanel{AutoSize=true,WrapContents=false};var linkText=Theme.Label(v.cloud,10,false,Theme.Muted);linkText.AutoSize=false;linkText.Size=new Size(610,32);linkText.AutoEllipsis=true;linkRow.Controls.Add(linkText);linkRow.Controls.Add(Theme.Button("打开云端链接",(o,e)=>desk.OpenCloud(v.cloud)));lay.Controls.Add(linkRow);}
   lay.Controls.Add(Theme.Label("技能内容 / 完整预设",13,true));
   var body=Theme.Text(v.content,true);body.ReadOnly=true;body.Height=220;body.Dock=DockStyle.Top;lay.Controls.Add(body);
   lay.Controls.Add(Theme.Label("使用说明 / 更新记录",12,true));var notes=Theme.Text(v.notes,true);notes.ReadOnly=true;notes.Height=90;notes.Dock=DockStyle.Top;lay.Controls.Add(notes);
   var cap=Theme.Label("效果图预览  ·  "+v.images.Count+" 张  （点击放大）",12,true);lay.Controls.Add(cap);
   gallery=new FlowLayoutPanel{Dock=DockStyle.Top,AutoScroll=true,WrapContents=false,Height=210,Padding=new Padding(8),BackColor=Color.White};if(v.images.Count==0)gallery.Controls.Add(Theme.Label("暂无效果图",10,false,Theme.Muted));
   foreach(var a in v.images){var tile=new Panel{Size=new Size(170,175),Margin=new Padding(2,0,10,0),BackColor=Theme.Pale};var p=new PictureBox{Size=new Size(170,145),Location=new Point(0,0),Image=desk.Thumbnail(a,170,145),SizeMode=PictureBoxSizeMode.Zoom,Cursor=Cursors.Hand};p.Click+=(o,e)=>desk.Preview(a);tile.Controls.Add(p);var l=Theme.Label(a.name,9,false,Theme.Muted);l.AutoSize=false;l.Size=new Size(163,24);l.AutoEllipsis=true;l.Location=new Point(4,149);tile.Controls.Add(l);gallery.Controls.Add(tile);}lay.Controls.Add(gallery);
   lay.Controls.Add(Theme.Label("技能附件",12,true));if(v.files.Count==0)lay.Controls.Add(Theme.Label("暂无附件",10,false,Theme.Muted));foreach(var a in v.files){var row=new FlowLayoutPanel{AutoSize=true,WrapContents=false};row.Controls.Add(Theme.Label(a.name,10));row.Controls.Add(Theme.Button("保存附件",(o,e)=>desk.DownloadAsset(a)));lay.Controls.Add(row);}
   if(Object.ReferenceEquals(v,s)){lay.Controls.Add(Theme.Label("历史版本  ·  "+s.history.Count+" 条",12,true));if(s.history.Count==0)lay.Controls.Add(Theme.Label("每次更新将自动保留旧版本。",10,false,Theme.Muted));foreach(var rev in s.history){var row=new FlowLayoutPanel{AutoSize=true,WrapContents=false};row.Controls.Add(Theme.Label(rev.version+"  ·  "+rev.updated,10));row.Controls.Add(Theme.Button("查看历史版本",(o,e)=>Build(rev)));row.Controls.Add(Theme.Button("对比当前版",(o,e)=>Compare(rev)));lay.Controls.Add(row);}}
   var foot=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft,Padding=new Padding(9,10,9,5),BackColor=Color.White};shell.Controls.Add(foot,0,2);
   if(Object.ReferenceEquals(v,s)){foot.Controls.Add(Theme.Button("编辑 / 更新",(o,e)=>{DialogResult=DialogResult.Retry;Close();},true,true));foot.Controls.Add(Theme.Button("复制技能内容",(o,e)=>{if(desk.QuickCopy(s))((Button)o).Text="已复制";},true));foot.Controls.Add(Theme.Button("下载此版本 ZIP",(o,e)=>desk.ExportRevision(v)));foot.Controls.Add(Theme.Button("删除",(o,e)=>{DialogResult=DialogResult.Abort;Close();}));}
   else{foot.Controls.Add(Theme.Button("返回最新版本",(o,e)=>Build(s)));foot.Controls.Add(Theme.Button("复制历史内容",(o,e)=>desk.Copy(v.content),true));foot.Controls.Add(Theme.Button("下载此版本 ZIP",(o,e)=>desk.ExportRevision(v)));foot.Controls.Add(Theme.Button("恢复此版本",(o,e)=>{if(MessageBox.Show(this,"恢复此版本？当前版本也会保留到历史。","恢复",MessageBoxButtons.YesNo)==DialogResult.Yes){s.history.Insert(0,desk.Snapshot(s));s.name=v.name;s.category=desk.Cat(v.category)==null?s.category:v.category;s.version=v.version;s.content=v.content;s.notes=v.notes;s.tags=v.tags;s.quality=v.quality;s.rating=v.rating;s.cloud=v.cloud;s.images=v.images.Select(a=>new Asset{name=a.name,path=a.path}).ToList();s.files=v.files.Select(a=>new Asset{name=a.name,path=a.path}).ToList();s.cover=v.cover;s.updated=desk.Now();desk.Save();Build(s);}},true,true));}
   lay.PerformLayout();
  }
  void Compare(Revision old){
   using(var f=new Form{Text="版本对比  ·  "+s.name,StartPosition=FormStartPosition.CenterParent,Size=new Size(1160,730),BackColor=Theme.Paper}){
    var split=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Padding=new Padding(12)};split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));split.RowStyles.Add(new RowStyle(SizeType.Absolute,35));split.RowStyles.Add(new RowStyle(SizeType.Percent,100));f.Controls.Add(split);split.Controls.Add(Theme.Label("历史版本  "+old.version,13,true,Theme.Berry),0,0);split.Controls.Add(Theme.Label("当前版本  "+s.version,13,true,Theme.Pine),1,0);var a=Theme.Text(old.content,true);a.ReadOnly=true;var b=Theme.Text(s.content,true);b.ReadOnly=true;split.Controls.Add(a,0,1);split.Controls.Add(b,1,1);f.ShowDialog(this);
   }
  }
  static void DisposeTree(Control c){foreach(Control x in c.Controls)DisposeTree(x);var p=c as PictureBox;if(p!=null&&p.Image!=null){p.Image.Dispose();p.Image=null;}}
  protected override void Dispose(bool disposing){if(disposing)foreach(Control c in Controls)DisposeTree(c);base.Dispose(disposing);}
 }
}
