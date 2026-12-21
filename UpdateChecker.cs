using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace RocketSkillDesk {
 // One public GitHub API request per launch; optional manual checks (30-second result cache).
 // No authentication, automatic installation, or executable download.
 static class ReleaseCheck {
  public const string CurrentVersion="1.3.5";
  public const int CacheSeconds=30;
  static readonly Regex RepoPattern=new Regex(@"\A([A-Za-z0-9][A-Za-z0-9-]{0,38})/([A-Za-z0-9_.-]{1,100})\z",RegexOptions.CultureInvariant);
  static readonly Regex VersionPattern=new Regex(@"\A[vV]?[0-9]{1,19}(?:\.[0-9]{1,19}){0,7}\z",RegexOptions.CultureInvariant);
  public static string NormalizeRepo(string input){
   string s=(input??"").Trim();if(s.StartsWith("https://github.com/",StringComparison.OrdinalIgnoreCase))s=s.Substring("https://github.com/".Length);
   s=s.TrimEnd('/');if(s.EndsWith(".git",StringComparison.OrdinalIgnoreCase))s=s.Substring(0,s.Length-4);
   var m=RepoPattern.Match(s);if(!m.Success||m.Groups[2].Value=="."||m.Groups[2].Value=="..")return null;
   return m.Groups[1].Value+"/"+m.Groups[2].Value;
  }
  static ulong[] ParseVersion(string value){
   if(value==null||!VersionPattern.IsMatch(value))throw new FormatException("版本标签不是纯数字版本。");
   if(value[0]=='v'||value[0]=='V')value=value.Substring(1);
   var parts=value.Split('.');var result=new ulong[parts.Length];
   for(int i=0;i<parts.Length;i++)if(!UInt64.TryParse(parts[i],NumberStyles.None,CultureInfo.InvariantCulture,out result[i]))throw new FormatException("版本字段无效。");
   return result;
  }
  public static int Compare(string a,string b){
   var x=ParseVersion(a);var y=ParseVersion(b);
   for(int i=0;i<Math.Max(x.Length,y.Length);i++){ulong p=i<x.Length?x[i]:0;ulong q=i<y.Length?y[i]:0;if(p!=q)return p>q?1:-1;}return 0;
  }
  public static string ReleaseUrl(string repo,string tag){
   string name=NormalizeRepo(repo);if(name==null)throw new ArgumentException("仓库地址无效。");
   ParseVersion(tag);return "https://github.com/"+name+"/releases/tag/"+Uri.EscapeDataString(tag);
  }
  public static string ExtractTag(string response){
   var j=new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=32};
   var d=j.DeserializeObject(response) as Dictionary<string,object>;
   if(d==null||!d.ContainsKey("tag_name"))throw new FormatException("响应缺少发布版本。");
   object draft,pre;if(d.TryGetValue("draft",out draft)&&!Object.Equals(draft,false))throw new FormatException("草稿发布。");
   if(d.TryGetValue("prerelease",out pre)&&!Object.Equals(pre,false))throw new FormatException("预发布版本。");
   string tag=d["tag_name"] as string;ParseVersion(tag);return tag;
  }
  public static string GetLatest(string repo){
   string name=NormalizeRepo(repo);if(name==null)throw new ArgumentException("仓库地址无效。");
   // Older .NET Framework defaults can lack TLS 1.2; certificate validation remains enabled.
   ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
   var req=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/"+name+"/releases/latest");
   req.Method="GET";req.UserAgent="RocketSkillDesk/"+CurrentVersion;req.Accept="application/vnd.github+json";
   req.Timeout=8000;req.ReadWriteTimeout=8000;req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.Credentials=null;
   using(var resp=(HttpWebResponse)req.GetResponse()){
    if(resp.StatusCode!=HttpStatusCode.OK||resp.ContentLength>2097152)throw new IOException("发布查询失败。");
    using(var input=resp.GetResponseStream())using(var mem=new MemoryStream()){
     var buf=new byte[8192];int n;while((n=input.Read(buf,0,buf.Length))>0){if(mem.Length+n>2097152)throw new IOException("发布信息过大。");mem.Write(buf,0,n);}
     return ExtractTag(Encoding.UTF8.GetString(mem.ToArray()));
    }
   }
  }
 }
 sealed class UpdateController {
  readonly Form owner;readonly string config; public event Action<string> StatusChanged;
  void SetStatus(string text){if(StatusChanged!=null)StatusChanged(text);}
  string repo="hiawfayi/sunshine123",latest,cachedRepo;bool busy,manualRequested,started,cacheFailed;
  DateTime lastCompleted=DateTime.MinValue;
  public UpdateController(Form form,string root){owner=form;config=Path.Combine(root,"update-repo.txt");try{if(SecureFiles.ExistsNoLink(config))repo=ReleaseCheck.NormalizeRepo(SecureFiles.ReadText(config,1024));}catch{}}
  public void Startup(){if(started)return;started=true;if(repo!=null)Check(false);}
  public void Settings(){
   if(busy){MessageBox.Show(owner,"正在检查更新，请稍后再设置仓库。");return;}
   using(var f=new Form{Text="软件更新设置",Size=new Size(570,270),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=Theme.Font(10),BackColor=Theme.Paper}){
    var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(18)};f.Controls.Add(panel);
    var guidance=Theme.Label("填写你的公开 GitHub 仓库。可输入 用户名/仓库名 或完整仓库网址。留空关闭自动检查。",11,true);guidance.MaximumSize=new Size(510,0);panel.Controls.Add(guidance);
    var tb=new TextBox{Text=repo??"",Width=510,MaxLength=200};panel.Controls.Add(tb);
    panel.Controls.Add(Theme.Label("当前软件版本：v"+ReleaseCheck.CurrentVersion+"　仅查询 Releases，不上传技能。",10,false,Theme.Muted));
    var ok=Theme.Button("保存设置",(o,e)=>{
     string val=ReleaseCheck.NormalizeRepo(tb.Text);
     if(!String.IsNullOrWhiteSpace(tb.Text)&&val==null){MessageBox.Show(f,"请输入有效的公开 GitHub 仓库地址。");return;}
     try{SecureFiles.AtomicWrite(config,t=>SecureFiles.WriteTextNew(t,val??""));repo=val;cachedRepo=null;SetStatus("检查更新");f.DialogResult=DialogResult.OK;}catch(Exception){MessageBox.Show(f,"无法保存更新设置，请检查文件夹权限。");}
    },true);panel.Controls.Add(ok);f.AcceptButton=ok;
    f.ShowDialog(owner);
   }
  }
  public void Check(bool manual){
   if(repo==null){if(manual){Settings();if(repo==null)return;}else return;}
   if(busy){if(manual)manualRequested=true;return;}
   if(String.Equals(repo,cachedRepo,StringComparison.OrdinalIgnoreCase)&&DateTime.UtcNow-lastCompleted<TimeSpan.FromSeconds(ReleaseCheck.CacheSeconds)){
    if(manual)ShowResult(true,cacheFailed,latest,repo);return;
   }
   string target=repo;busy=true;manualRequested=manual;SetStatus("正在检查更新…");
   var worker=new BackgroundWorker();
   worker.DoWork+=(o,e)=>{e.Result=ReleaseCheck.GetLatest(target);};
   worker.RunWorkerCompleted+=(o,e)=>{
    bool requested=manualRequested;busy=false;manualRequested=false;cacheFailed=e.Error!=null||e.Cancelled;latest=cacheFailed?null:(string)e.Result;cachedRepo=target;lastCompleted=DateTime.UtcNow;worker.Dispose();
    if(owner.IsDisposed||owner.Disposing||!owner.IsHandleCreated)return;
    ShowResult(requested,cacheFailed,latest,target);
   };
   worker.RunWorkerAsync();
  }
  void ShowResult(bool manual,bool failed,string tag,string target){
   if(owner.IsDisposed||owner.Disposing)return;
   if(failed){SetStatus("检查更新");if(manual)MessageBox.Show(owner,"检查失败，请稍后再试。","软件更新",MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
   if(ReleaseCheck.Compare(tag,ReleaseCheck.CurrentVersion)<=0){SetStatus("检查更新 · 已是最新版");if(manual)MessageBox.Show(owner,"当前版本 v"+ReleaseCheck.CurrentVersion+" 已是最新版。","软件更新",MessageBoxButtons.OK,MessageBoxIcon.Information);return;}
   SetStatus("检查更新 · 有新版本");
   using(var f=new Form{Text="发现软件新版本",Size=new Size(500,255),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,Font=Theme.Font(11),BackColor=Theme.Paper}){
    var panel=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20)};f.Controls.Add(panel);
    panel.Controls.Add(Theme.Label("发现新版本 "+tag,17,true,Theme.Pine));panel.Controls.Add(Theme.Label("当前版本：v"+ReleaseCheck.CurrentVersion,11));
    var hint=Theme.Label("下载前请备份技能库。点击下载将打开 GitHub 发布页，由你选择安装包。",10,false,Theme.Muted);hint.MaximumSize=new Size(430,0);panel.Controls.Add(hint);
    var row=new FlowLayoutPanel{AutoSize=true,WrapContents=false};row.Controls.Add(Theme.Button("前往下载",(o,e)=>{try{Process.Start(new ProcessStartInfo(ReleaseCheck.ReleaseUrl(target,tag)){UseShellExecute=true});f.Close();}catch{MessageBox.Show(f,"无法打开浏览器，请稍后再试。");}},true,true));row.Controls.Add(Theme.Button("稍后",(o,e)=>f.Close()));panel.Controls.Add(row);f.ShowDialog(owner);
   }
  }
 }
}
