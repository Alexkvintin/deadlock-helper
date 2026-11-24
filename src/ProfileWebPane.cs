#if WEBVIEW2
using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace DeadlockOverlay {
 sealed class ProfileWebPane:IDisposable {
  const string Origin="https://profile.deadlock-helper.invalid/";
  const string Page=Origin+"index.html";
  readonly ScoutView owner;
  readonly Timer timer=new Timer{Interval=230};
  readonly System.Web.Script.Serialization.JavaScriptSerializer json=ArchiveTransport.Serializer();
  WebView2 view;
  bool started,ready,failed,disposed,requested;
  string last="";
  public bool Visible{set{
   requested=value;
   if(view!=null&&!view.IsDisposed)view.Visible=value&&ready;
   if(!value){timer.Stop();last="";}
  }}
  public ProfileWebPane(ScoutView owner){this.owner=owner;timer.Tick+=(s,e)=>{timer.Stop();Publish();};}
  public void Queue(){
   if(failed||disposed)return;
   requested=true;
   if(!started){Initialize();return;}
   if(ready&&!timer.Enabled)timer.Start();
  }
  async void Initialize(){
   started=true;
   try{
    string files=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","profile-web");
    if(!File.Exists(Path.Combine(files,"index.html")))throw new FileNotFoundException("Profile web assets are missing");
    CoreWebView2Environment.GetAvailableBrowserVersionString();
    var environment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(SettingsManager.Folder,"profile-web-runtime"));
    if(disposed||owner.IsDisposed)return;
    view=new WebView2{Dock=DockStyle.Fill,Visible=false,DefaultBackgroundColor=Color.FromArgb(15,20,24)};
    owner.Controls.Add(view);
    await view.EnsureCoreWebView2Async(environment);
    if(disposed||owner.IsDisposed)return;
    view.AllowExternalDrop=false;
    var core=view.CoreWebView2;
    core.Settings.AreHostObjectsAllowed=false;
    core.Settings.AreDevToolsEnabled=false;
    core.Settings.AreDefaultContextMenusEnabled=false;
    core.Settings.AreBrowserAcceleratorKeysEnabled=false;
    core.Settings.AreDefaultScriptDialogsEnabled=false;
    core.Settings.IsPasswordAutosaveEnabled=false;
    core.Settings.IsGeneralAutofillEnabled=false;
    core.NavigationStarting+=(s,e)=>e.Cancel=!string.Equals(e.Uri,Page,StringComparison.Ordinal);
    core.FrameNavigationStarting+=(s,e)=>e.Cancel=true;
    core.NewWindowRequested+=(s,e)=>e.Handled=true;
    core.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
    core.DownloadStarting+=(s,e)=>{e.Cancel=true;e.Handled=true;};
    core.ProcessFailed+=(s,e)=>{
     if(e.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
      e.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)Fallback("The embedded browser stopped");
    };
    core.NavigationCompleted+=(s,e)=>{if(!e.IsSuccess&&!ready)Fallback("The local profile did not load");};
    core.AddWebResourceRequestedFilter(Origin+"*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.Document);
    core.WebResourceRequested+=(s,e)=>{
     Uri uri;string path=null,mime="application/octet-stream";
     if(Uri.TryCreate(e.Request.Uri,UriKind.Absolute,out uri)&&uri.Scheme=="https"&&uri.Host=="profile.deadlock-helper.invalid"&&
      uri.IsDefaultPort&&uri.UserInfo.Length==0&&e.Request.Method=="GET"){
      var match=Regex.Match(uri.AbsolutePath,@"^/media/(avatar|city|art|[0-9]{1,4}|item-[0-9]{1,10})\.png$");
      if(match.Success){path=owner.WebImage(match.Groups[1].Value);mime="image/png";}
      else switch(uri.AbsolutePath){
       case "/index.html":path=Path.Combine(files,"index.html");mime="text/html; charset=utf-8";break;
       case "/tokens.css":case "/profile.css":path=Path.Combine(files,uri.AbsolutePath.Substring(1));mime="text/css; charset=utf-8";break;
       case "/charts.js":case "/notes.js":case "/profile.js":path=Path.Combine(files,uri.AbsolutePath.Substring(1));mime="text/javascript; charset=utf-8";break;
      }
     }
     Stream content=null;
     try{if(path!=null&&File.Exists(path)&&new FileInfo(path).Length<=16*1024*1024)content=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);}
     catch(IOException){}catch(UnauthorizedAccessException){}
     e.Response=environment.CreateWebResourceResponse(content,content==null?404:200,content==null?"Not Found":"OK",
      "Content-Type: "+mime+"\r\nX-Content-Type-Options: nosniff\r\nCache-Control: no-store");
    };
    core.WebMessageReceived+=(s,e)=>{
     if(!string.Equals(e.Source,Page,StringComparison.Ordinal)||e.WebMessageAsJson.Length>16384)return;
     try{
      var command=Json.Obj(json.DeserializeObject(e.WebMessageAsJson));
      if(Json.Str(command,"action")=="ready"){ready=true;Publish();return;}
      if(ready&&requested&&view.Visible)owner.WebCommand(command);
     }catch(Exception error){Log.Write("Local profile command",error);}
    };
    core.Navigate(Page);
   }catch(Exception error){if(!disposed){Log.Write("Local profile initialization",error);Fallback("WebView2 unavailable");}}
  }
  void Publish(){
   if(disposed||failed||!ready||!requested||!owner.Visible||view.IsDisposed)return;
   try{
    var state=owner.WebSnapshot();
    if(state==null){Visible=false;return;}
    var serialized=json.Serialize(state);
    if(last!=serialized){
     view.CoreWebView2.PostWebMessageAsJson(serialized);
     last=serialized;
    }
    if(!view.Visible){view.BringToFront();view.Visible=true;}
   }catch(Exception error){Log.Write("Local player profile",error);Fallback("The local profile could not render");}
  }
  void Fallback(string reason){
   if(failed||disposed)return;
   failed=true;Visible=false;
   Log.Write(reason,null);
   owner.Invalidate();
  }
  public void Dispose(){if(disposed)return;disposed=true;timer.Dispose();if(view!=null)view.Dispose();}
 }
}
#endif
