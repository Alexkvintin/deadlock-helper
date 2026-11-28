using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DeadlockOverlay {
 public enum HeroArtSize { Icon, Medium, Featured }
 // One bounded decoded cache across review surfaces. Images never escape the lock.
 public static class HeroArtResolver {
  sealed class Entry {public Bitmap Image;public bool Art;public int Priority;public long Used;}
  static readonly object gate=new object(),queueGate=new object();
  static readonly Dictionary<string,Entry> cache=new Dictionary<string,Entry>();
  static readonly HashSet<string> requested=new HashSet<string>();
  static Task pending=Task.FromResult(0);
  static long clock;static int revision=-1;static string root;
  public static event Action Changed;
  public static string CardPath(int id){return Path.Combine(AssetLibrary.Folder,"review-art",id+"-card.png");}
  static string[] Paths(int id){return new[]{
   AssetLibrary.Resolve(Path.Combine("local-art","hero-"+id+"-splash.png")),
   AssetLibrary.Resolve(Path.Combine("local-art","hero-"+id+".png")),CardPath(id),
   Path.Combine(SettingsManager.Folder,"scout-cache","profiles","hero-"+id+".png"),
   AssetLibrary.Resolve(Path.Combine("local-art","hero-"+id+"-medium.png")),
   AssetLibrary.Resolve(Path.Combine("local-art","hero-"+id+"-crop.png"))};}
  static Bitmap Decode(string path,bool art){try{
   if(!File.Exists(path)||new FileInfo(path).Length>16*1024*1024)return null;
   using(var image=Image.FromFile(path)){
    if(image.Width>8192||image.Height>8192||image.Width<(art?160:16)||image.Height<(art?160:16))return null;
    if(art&&Math.Max(image.Width,image.Height)<220)return null;
    float scale=Math.Min(1,900f/Math.Max(image.Width,image.Height));
    var result=new Bitmap(Math.Max(1,(int)(image.Width*scale)),Math.Max(1,(int)(image.Height*scale)),PixelFormat.Format32bppPArgb);
    using(var g=Graphics.FromImage(result)){g.CompositingMode=CompositingMode.SourceCopy;g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.DrawImage(image,0,0,result.Width,result.Height);}
    return result;
   }
  }catch(IOException){return null;}catch(ArgumentException){return null;}catch(System.Runtime.InteropServices.ExternalException){return null;}catch(UnauthorizedAccessException){return null;}catch(OutOfMemoryException){return null;}}
  static Entry Resolve(int id,HeroArtSize size){
   if(root!=AssetLibrary.Folder||revision!=AssetLibrary.Revision){Clear();root=AssetLibrary.Folder;revision=AssetLibrary.Revision;}
   string key=id+":"+(size==HeroArtSize.Icon?"icon":"art");Entry item;
   if(!cache.TryGetValue(key,out item)){
    item=new Entry();if(id>0&&size!=HeroArtSize.Icon)foreach(var path in Paths(id)){item.Image=Decode(path,true);if(item.Image!=null){item.Art=true;break;}item.Priority++;}
    if(id>0&&item.Image==null)item.Image=Decode(AssetLibrary.Resolve(id+".png"),false);
    if(id>0&&size==HeroArtSize.Icon&&item.Image==null)foreach(var path in Paths(id)){item.Image=Decode(path,true);if(item.Image!=null){item.Art=true;break;}}
    cache[key]=item;
    while(cache.Count>40||cache.Count>1&&cache.Values.Sum(v=>v.Image==null?0L:4L*v.Image.Width*v.Image.Height)>32L*1024*1024){var oldest=cache.Where(p=>p.Key!=key).OrderBy(p=>p.Value.Used).First();if(oldest.Value.Image!=null)oldest.Value.Image.Dispose();cache.Remove(oldest.Key);}
   }
   item.Used=++clock;return item;
  }
  static void Clear(){foreach(var e in cache.Values)if(e.Image!=null)e.Image.Dispose();cache.Clear();}
  public static bool HasArt(int id){lock(gate)return Resolve(id,HeroArtSize.Medium).Art;}
  static bool HasPreferredArt(int id){lock(gate){var entry=Resolve(id,HeroArtSize.Medium);return entry.Art&&entry.Priority<=3;}}
  internal static void Forget(int id){lock(gate){foreach(string key in new[]{id+":art",id+":icon"}){Entry entry;if(cache.TryGetValue(key,out entry)){if(entry.Image!=null)entry.Image.Dispose();cache.Remove(key);}}}}
  public static void Draw(Graphics g,int id,string name,RectangleF box,HeroArtSize size){
   if(box.Width<=0||box.Height<=0)return;
   if(id<=0)id=HeroCatalog.IdForName(name);
   lock(gate){var entry=Resolve(id,size);Theme.Fill(g,WorkspaceSkin.Solid,box,6);
    if(entry.Image==null){ProfileVisuals.Portrait(g,null,box,name);return;}
    var image=entry.Image;var state=g.Save();try{
     using(var mask=Theme.Round(box,6))g.SetClip(mask,CombineMode.Intersect);
     g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
     RectangleF source=new RectangleF(0,0,image.Width,image.Height),dest=box;
     if(entry.Art){
      // For a broad showcase keep a face-sized square instead of cutting off the head.
      float aspect=Math.Min(size==HeroArtSize.Featured?1f:1.15f,box.Width/box.Height);float width=Math.Min(image.Width,image.Height*aspect),height=width/aspect;
      source=new RectangleF((image.Width-width)/2,Math.Max(0,(image.Height-height)*(size==HeroArtSize.Featured?.14f:.30f)),width,height);
      float dw=Math.Min(box.Width,box.Height*aspect);dest=new RectangleF(box.X+(box.Width-dw)/2,box.Y,dw,box.Height);
     }else{
      // Never stretch a 48/64px technical icon to fill a large card, even at 200% DPI.
      float sx,sy;using(var transform=g.Transform){var e=transform.Elements;sx=Math.Max(.01f,Math.Abs(e[0]));sy=Math.Max(.01f,Math.Abs(e[3]));}
      float scale=Math.Min(Math.Min(box.Width/image.Width,box.Height/image.Height),Math.Min(1/sx,1/sy));
      float w=image.Width*scale,h=image.Height*scale;dest=new RectangleF(box.X+(box.Width-w)/2,box.Y+(box.Height-h)/2,w,h);
     }
     g.DrawImage(image,dest,source,GraphicsUnit.Pixel);
    }finally{g.Restore(state);}
   }
  }
  // Worker is shared across windows, one request per hero per session, no network in paint.
  public static void Request(IEnumerable<int> ids,bool online){
   if(!online||UiReview.Active)return;
   lock(queueGate){var jobs=ids.Where(id=>id>0&&!string.IsNullOrEmpty(HeroCatalog.Art(id))).Distinct().Take(12)
    .Where(id=>requested.Add(CardPath(id))).Select(id=>new{Id=id,Path=CardPath(id),Url=HeroCatalog.Art(id)}).ToArray();
    if(jobs.Length==0)return;
    pending=pending.ContinueWith(_=>{foreach(var job in jobs){string tmp=job.Path+"."+Guid.NewGuid().ToString("N")+".tmp";try{
     if(HasPreferredArt(job.Id))continue;
     byte[] raw=ArchiveTransport.Download(new Uri(job.Url),CancellationToken.None,8*1024*1024);
     using(var bytes=new MemoryStream(raw))using(var image=Image.FromStream(bytes)){
      if(image.Width<160||image.Height<160||image.Width>4096||image.Height>4096||Math.Max(image.Width,image.Height)<220)continue;
      Directory.CreateDirectory(Path.GetDirectoryName(job.Path));image.Save(tmp,ImageFormat.Png);
     }
     if(File.Exists(job.Path))File.Replace(tmp,job.Path,null);else File.Move(tmp,job.Path);
     Forget(job.Id);
     var changed=Changed;if(changed!=null)changed();
    }catch(Exception error){Log.Write("Review hero card",error);}finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(IOException){}}}},TaskScheduler.Default);
   }
  }
 }
}
