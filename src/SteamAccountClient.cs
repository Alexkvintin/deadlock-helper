using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

namespace DeadlockOverlay {
 public sealed class ConfirmedSteam {
  public long Account,Expires;
  internal string Credential;
 }
 public sealed class SteamAccountClient {
  public const string SteamEndpoint="https://steamcommunity.com/openid/login";
  readonly Uri origin;
  readonly string path;
  readonly object sessionGate=new object();
  readonly Func<string,string,CancellationToken,Dictionary<string,object>> request;
  public bool Ready{get{return origin!=null;}}
  public SteamAccountClient(string baseUrl,string root,Func<string,string,CancellationToken,Dictionary<string,object>> transport=null){
   Uri uri;
   if(Uri.TryCreate(baseUrl,UriKind.Absolute,out uri)&&uri.Scheme=="https"&&uri.UserInfo==""&&uri.AbsolutePath=="/"&&uri.Query==""&&uri.Fragment=="")origin=uri;
   path=Path.Combine(root,"steam-confirmed-session.json");request=transport??Send;
  }
  string Body(string key,string value){return key+"="+Uri.EscapeDataString(value??"");}
  static bool Token(string value){
   if(value==null||value.Length!=43)return false;
   foreach(char c in value)if(!(c>='A'&&c<='Z'||c>='a'&&c<='z'||c>='0'&&c<='9'||c=='_'||c=='-'))return false;
   return true;
  }
  Dictionary<string,object> Send(string endpoint,string form,CancellationToken token){
   var bytes=ArchiveTransport.Download(new Uri(origin,endpoint),token,32768,false,form);
   return Json.Obj(ArchiveTransport.Serializer().DeserializeObject(Encoding.UTF8.GetString(bytes)));
  }
  public async Task<ConfirmedSteam> SignIn(Action<string> browser,CancellationToken token,int pollDelay=2000){
   if(!Ready)throw new InvalidOperationException("Steam authentication requires a configured HTTPS backend.");
   var start=await Task.Run(()=>request("start","",token),token);
   string id=Json.Str(start,"transaction"),secret=Json.Str(start,"secret"),url=Json.Str(start,"browser");
   if(!Token(id)||!Token(secret)||Json.Str(start,"status")!="pending"||!BrowserUrl(url,id))throw new IOException("Invalid authentication response.");
   token.ThrowIfCancellationRequested();browser(url);
   var timeout=DateTime.UtcNow.AddMinutes(5);
   int checkedCount=0;
   while(DateTime.UtcNow<timeout&&checkedCount++<152){
    await Task.Delay(pollDelay,token);
    var result=await Task.Run(()=>request("poll",Body("transaction",id)+"&"+Body("secret",secret),token),token);
    var status=Json.Str(result,"status");
    if(status=="pending")continue;
    if(status=="cancelled"||status=="expired")return null;
    var verified=Parse(result,Json.Str(result,"credential"));
    if(verified==null)throw new IOException("Steam did not confirm this session.");
    token.ThrowIfCancellationRequested();return verified;
   }
   return null;
  }
  bool BrowserUrl(string value,string id){
   Uri uri;
   if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||uri.GetLeftPart(UriPartial.Path)!=SteamEndpoint||uri.Fragment.Length>0||uri.UserInfo.Length>0)return false;
   var p=HttpUtility.ParseQueryString(uri.Query);
   return p.GetValues("openid.return_to")!=null&&p.GetValues("openid.return_to").Length==1&&
    p["openid.return_to"]==new Uri(origin,"callback?state="+id).AbsoluteUri&&p["openid.realm"]==origin.AbsoluteUri&&
    p["openid.mode"]=="checkid_setup"&&p["openid.ns"]=="http://specs.openid.net/auth/2.0"&&
    p["openid.identity"]=="http://specs.openid.net/auth/2.0/identifier_select"&&p["openid.claimed_id"]==p["openid.identity"];
  }
  static ConfirmedSteam Parse(Dictionary<string,object> data,string token){
   long account=Json.Number(data,"account")??0,expiry=Json.Number(data,"expires")??0;
   long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
   if(!Token(token)||Json.Str(data,"status")!="verified"||account<=0||account>uint.MaxValue||expiry<=now||expiry>now+31*86400)return null;
   return new ConfirmedSteam{Account=account,Expires=expiry,Credential=token};
  }
  byte[] Entropy(){return Encoding.UTF8.GetBytes("Deadlock Helper Steam account "+origin.AbsoluteUri);}
  public void Remember(ConfirmedSteam verified){
   if(!Ready||verified==null||!Token(verified.Credential))return;
   var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(verified.Credential),Entropy(),DataProtectionScope.CurrentUser);
   lock(sessionGate)ArchiveTransport.Write(path,Convert.ToBase64String(bytes));
  }
  public ConfirmedSteam Restore(CancellationToken token){
   if(!Ready)return null;
   string credential,encrypted;
   try{
    lock(sessionGate)encrypted=ArchiveTransport.Read<string>(path,8192);
    if(string.IsNullOrEmpty(encrypted))return null;
    credential=Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(encrypted),Entropy(),DataProtectionScope.CurrentUser));
   }catch(CryptographicException){return null;}catch(FormatException){return null;}
   if(!Token(credential))return null;
   var reply=request("session",Body("credential",credential),token);
   token.ThrowIfCancellationRequested();
   if(Json.Str(reply,"status")=="expired"){
    lock(sessionGate)if(ArchiveTransport.Read<string>(path,8192)==encrypted)Forget();
    return null;
   }
   var verified=Parse(reply,credential);
   if(verified==null)throw new IOException("Invalid Steam session response.");
   return verified;
  }
  public void Forget(){lock(sessionGate)if(File.Exists(path))File.Delete(path);}
  public void Revoke(ConfirmedSteam account,CancellationToken token){
   if(Ready&&account!=null&&Token(account.Credential))request("logout",Body("credential",account.Credential),token);
  }
  public long ResolveVanity(string alias,CancellationToken token){
   if(!Ready)return 0;
   var reply=request("resolve-vanity",Body("vanity",alias),token);
   long account=Json.Number(reply,"account")??0;
   return Json.Str(reply,"status")=="resolved"&&account>0&&account<=uint.MaxValue?account:0;
  }
 }
}
