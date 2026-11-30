using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
namespace DeadlockOverlay {
 public sealed class ReviewItem {public long Id;public int Hero;string name;public string Name{get{return ItemPresentation.Name(Id,name,Shop);}set{name=value;}}public string Kind,Image,ClassName;public bool Shop,Ability;}
 public sealed class ReviewAssets:IDisposable {
  readonly CancellationTokenSource cancel=new CancellationTokenSource();Task worker;public event Action Changed;
  readonly object iconGate=new object();
  static readonly SemaphoreSlim downloads=new SemaphoreSlim(2,2);
  readonly Dictionary<string,DateTime> requested=new Dictionary<string,DateTime>();
  bool closed,onlineAssets;
  volatile Dictionary<long,ReviewItem> items=new Dictionary<long,ReviewItem>();
  public ReviewAssets(){ItemPresentation.Changed+=Notify;}
  int catalogueRevision;
  public int CatalogueRevision{get{return Volatile.Read(ref catalogueRevision);}}
  public ReviewItem Get(long id){ReviewItem item;return items.TryGetValue(id,out item)?item:null;}
  public ReviewItem[] DamageAbilities(ReviewParticipant player,MatchIntelligence data){
   if(player==null||data==null||data.NamedDamageSources==null)return new ReviewItem[0];
   var names=new HashSet<string>(data.NamedDamageSources.Where(s=>s.Slot==player.Slot&&s.Amount>0).Select(s=>s.Category),StringComparer.Ordinal);
   return items.Values.Where(a=>a.Ability&&names.Contains(a.ClassName)&&(a.Hero==player.Hero||player.AbilityIds.Contains(a.Id)))
    .GroupBy(a=>a.ClassName,StringComparer.Ordinal).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
  }
  public void Load(long[] ids,bool online,string language="en"){if(worker!=null)return;onlineAssets=online;var shared=ItemPresentation.Ensure(online);worker=Task.Run(()=>{try{
   shared.Wait(cancel.Token);Notify();if(online)DownloadIcons(ids.Distinct().Take(64).ToArray());
  }catch(OperationCanceledException){}catch(Exception e){Log.Write("Review item assets",e);}});}
  public void RequestIcons(IEnumerable<long> ids,bool requestedByPlayer=false){RequestIcons(ids,null);}
  public void RequestIcons(IEnumerable<long> ids,ReplayDemoData demo){
   lock(iconGate){
    if(closed||!onlineAssets||worker==null)return;
    var now=DateTime.UtcNow;foreach(var id in requested.Where(p=>p.Value<=now).Select(p=>p.Key).ToArray())requested.Remove(id);
    var next=ids.Where(id=>id>0).Distinct().Select(id=>new{Id=id,Path=demo==null?Path.Combine(HudAdvice.IconFolder,id+".png"):demo.ItemIconPath(id,this)}).Where(p=>p.Path!=null&&!File.Exists(p.Path)&&!requested.ContainsKey(p.Path)).Take(Math.Max(0,256-requested.Count)).ToArray();
    foreach(var id in next)requested[id.Path]=now.AddMinutes(5);
    if(next.Length>0)worker=worker.ContinueWith(_=>{
     try{DownloadIcons(next.Select(x=>x.Id).ToArray(),demo);}catch(OperationCanceledException){}catch(Exception e){Log.Write("Profile item icons",e);}
    },TaskScheduler.Default);
   }
  }
  void DownloadIcons(long[] ids,ReplayDemoData demo=null){
   if(ids.Length==0)return;
   Directory.CreateDirectory(HudAdvice.IconFolder);
   int changed=0,failures=0;foreach(long id in ids){
    cancel.Token.ThrowIfCancellationRequested();
    var item=demo==null?Get(id):demo.RecordedItem(id,this);string file=demo==null?Path.Combine(HudAdvice.IconFolder,id+".png"):demo.ItemIconPath(id,this);
    Uri uri;
    if(item==null||file==null||(!item.Shop&&!item.Ability)||File.Exists(file)||!Uri.TryCreate(item.Image,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="assets-bucket.deadlock-api.com")continue;
    try{downloads.Wait(cancel.Token);try{if(File.Exists(file))continue;
     using(var stream=new MemoryStream(Download(item.Image,4*1024*1024)))using(var image=Image.FromStream(stream)){
      if(image.Width>2048||image.Height>2048)continue;
      Directory.CreateDirectory(Path.GetDirectoryName(file));string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
      try{using(var bitmap=new Bitmap(64,64))using(var g=Graphics.FromImage(bitmap)){float scale=Math.Min(64f/image.Width,64f/image.Height);g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(image,(64-image.Width*scale)/2,(64-image.Height*scale)/2,image.Width*scale,image.Height*scale);bitmap.Save(temp,System.Drawing.Imaging.ImageFormat.Png);}if(!File.Exists(file))File.Move(temp,file);}finally{if(File.Exists(temp))File.Delete(temp);}
     }failures=0;if(++changed%8==0)Notify();
    }finally{downloads.Release();}}catch(WebException e){cancel.Token.ThrowIfCancellationRequested();var response=e.Response as HttpWebResponse;if(response==null||(int)response.StatusCode==429||(int)response.StatusCode>=500){if(++failures>=3)break;}}catch(IOException){}catch(ArgumentException){}
   }if(changed%8!=0)Notify();
  }
  byte[] Download(string url,int limit){var request=(HttpWebRequest)WebRequest.Create(url);request.AllowAutoRedirect=false;request.Timeout=10000;request.ReadWriteTimeout=10000;ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;using(cancel.Token.Register(()=>request.Abort()))using(var response=(HttpWebResponse)request.GetResponse())using(var stream=response.GetResponseStream())using(var memory=new MemoryStream()){if((int)response.StatusCode!=200)throw new InvalidDataException();byte[] buffer=new byte[8192];int count;while((count=stream.Read(buffer,0,buffer.Length))>0){cancel.Token.ThrowIfCancellationRequested();if(memory.Length+count>limit)throw new InvalidDataException("Asset too large");memory.Write(buffer,0,count);}return memory.ToArray();}}
  void Notify(){if(cancel.IsCancellationRequested)return;var next=ItemPresentation.Catalogue;if(!ReferenceEquals(items,next)){items=next;Interlocked.Increment(ref catalogueRevision);}var handler=Changed;if(handler!=null)handler();}
  public void Dispose(){lock(iconGate){if(closed)return;closed=true;ItemPresentation.Changed-=Notify;Changed=null;cancel.Cancel();if(worker!=null)worker.ContinueWith(_=>cancel.Dispose());else cancel.Dispose();}}
 }
}
