using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
namespace DeadlockOverlay {
 public sealed class ReviewItem {public long Id;public int Hero;public string Name,Kind,Image,ClassName;public bool Shop,Ability;}
 public sealed class ReviewAssets:IDisposable {
  readonly CancellationTokenSource cancel=new CancellationTokenSource();Task worker;public event Action Changed;
  readonly object iconGate=new object();
  readonly HashSet<long> requested=new HashSet<long>();
  bool closed,onlineAssets;
  volatile Dictionary<long,ReviewItem> items=new Dictionary<long,ReviewItem>();
  public int CatalogueRevision{get{return items.Count>0?1:0;}}
  public ReviewItem Get(long id){ReviewItem item;return items.TryGetValue(id,out item)?item:null;}
  public ReviewItem[] DamageAbilities(ReviewParticipant player,MatchIntelligence data){
   if(player==null||data==null||data.NamedDamageSources==null)return new ReviewItem[0];
   var names=new HashSet<string>(data.NamedDamageSources.Where(s=>s.Slot==player.Slot&&s.Amount>0).Select(s=>s.Category),StringComparer.Ordinal);
   return items.Values.Where(a=>a.Ability&&names.Contains(a.ClassName)&&(a.Hero==player.Hero||player.AbilityIds.Contains(a.Id)))
    .GroupBy(a=>a.ClassName,StringComparer.Ordinal).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
  }
  public void Load(long[] ids,bool online,string language="en"){if(worker!=null)return;onlineAssets=online;worker=Task.Run(()=>{try{
   string folder=Path.Combine(SettingsManager.Folder,"counter-helper");
   bool russian=language=="ru";
   string path=Path.Combine(folder,russian?"items-ru.json":"items.json");
   var json=Json.Serializer();json.MaxJsonLength=16*1024*1024;
   string text=ReadCatalogue(path);
   if(text==null&&online)try{
    text=System.Text.Encoding.UTF8.GetString(Download("https://api.deadlock-api.com/v1/assets/items?language="+(russian?"russian":"english"),16*1024*1024));
    if(json.DeserializeObject(text) is object[]){Directory.CreateDirectory(folder);File.WriteAllText(path,text);}else text=null;
   }catch(WebException){cancel.Token.ThrowIfCancellationRequested();}
   if(text==null&&russian)text=ReadCatalogue(Path.Combine(folder,"items.json"));
   if(text==null)return;var map=new Dictionary<long,ReviewItem>();foreach(var raw in json.DeserializeObject(text) as object[]??new object[0]){var d=Json.Obj(raw);long id=Json.Number(d,"id")??0;if(id<=0)continue;map[id]=new ReviewItem{Id=id,Hero=(int)(Json.Number(d,"hero")??0),Name=Json.Str(d,"name"),ClassName=Json.Str(d,"class_name"),Kind=Json.Str(d,"item_slot_type"),Ability=Json.Str(d,"type")=="ability",Shop=Json.Str(d,"type")=="upgrade"&&Json.Bool(d,"shopable"),Image=Json.Str(d,"shop_image").Length>0?Json.Str(d,"shop_image"):Json.Str(d,"image")};}items=map;Notify();if(online)DownloadIcons(ids.Distinct().Take(64).ToArray());
  }catch(OperationCanceledException){}catch(Exception e){Log.Write("Review item assets",e);}});}
  static string ReadCatalogue(string path){return File.Exists(path)&&new FileInfo(path).Length<16*1024*1024?File.ReadAllText(path):null;}
  public void RequestIcons(IEnumerable<long> ids,bool requestedByPlayer=false){
   lock(iconGate){
    if(closed||(!onlineAssets&&!requestedByPlayer)||worker==null||requested.Count>=128)return;
    var next=ids.Where(id=>!File.Exists(Path.Combine(HudAdvice.IconFolder,id+".png"))&&requested.Add(id)).Take(8).ToArray();
    if(next.Length>0)worker=worker.ContinueWith(_=>{
     try{DownloadIcons(next);}catch(OperationCanceledException){}catch(Exception e){Log.Write("Profile item icons",e);}
    },TaskScheduler.Default);
   }
  }
  void DownloadIcons(long[] ids){
   if(ids.Length==0)return;
   Directory.CreateDirectory(HudAdvice.IconFolder);
   foreach(long id in ids){
    cancel.Token.ThrowIfCancellationRequested();
    var item=Get(id);string file=Path.Combine(HudAdvice.IconFolder,id+".png");
    Uri uri;
    if(item==null||(!item.Shop&&!item.Ability)||File.Exists(file)||!Uri.TryCreate(item.Image,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="assets-bucket.deadlock-api.com")continue;
    try{
     using(var stream=new MemoryStream(Download(item.Image,4*1024*1024)))using(var image=Image.FromStream(stream)){
      if(image.Width>2048||image.Height>2048)continue;
      using(var bitmap=new Bitmap(image,64,64))bitmap.Save(file,System.Drawing.Imaging.ImageFormat.Png);
     }Notify();
    }catch(WebException){break;}
   }
  }
  byte[] Download(string url,int limit){var request=(HttpWebRequest)WebRequest.Create(url);request.AllowAutoRedirect=false;request.Timeout=10000;request.ReadWriteTimeout=10000;ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;using(cancel.Token.Register(()=>request.Abort()))using(var response=(HttpWebResponse)request.GetResponse())using(var stream=response.GetResponseStream())using(var memory=new MemoryStream()){if((int)response.StatusCode!=200)throw new InvalidDataException();byte[] buffer=new byte[8192];int count;while((count=stream.Read(buffer,0,buffer.Length))>0){cancel.Token.ThrowIfCancellationRequested();if(memory.Length+count>limit)throw new InvalidDataException("Asset too large");memory.Write(buffer,0,count);}return memory.ToArray();}}
  void Notify(){var handler=Changed;if(!cancel.IsCancellationRequested&&handler!=null)handler();}
  public void Dispose(){lock(iconGate){if(closed)return;closed=true;Changed=null;cancel.Cancel();if(worker!=null)worker.ContinueWith(_=>cancel.Dispose());else cancel.Dispose();}}
 }
}
