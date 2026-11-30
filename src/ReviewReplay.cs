using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public sealed class ReviewMapIdentity {public long Match;public int Build;}
 sealed class ReviewMapResource:IDisposable {
  static readonly object cacheWrite=new object();
  public Bitmap Image;
  public int Build;
  public double Radius;
  public PointF[][] Lanes;
  public PointF[] Objectives;
  public ReplayObjectTrack[] Locations;
  public PointF Map(double x,double y,RectangleF square){
   return new PointF(square.X+(float)((.5+x/(2*Radius))*square.Width),
    square.Y+(float)((.5-y/(2*Radius))*square.Height));
  }
  public static ReviewMapResource Load(long match,int knownBuild,bool online,CancellationToken token){
   string cache=Path.Combine(SettingsManager.Folder,"match-intelligence","maps");
   string local=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","replay-local");
   if(knownBuild<=0){
    var record=ArchiveTransport.Read<ReviewMapIdentity>(Path.Combine(cache,"match-"+match+".json"),4096)??
     ArchiveTransport.Read<ReviewMapIdentity>(Path.Combine(local,"match-"+match+".json"),4096);
    if(record!=null&&record.Match==match)knownBuild=record.Build;
    else if(online){
     knownBuild=ReplayDemoHeader.Fetch(match,token);
     if(knownBuild>0)try{ArchiveTransport.Write(Path.Combine(cache,"match-"+match+".json"),new ReviewMapIdentity{Match=match,Build=knownBuild});}
     catch(IOException){}catch(UnauthorizedAccessException){}
    }
   }
   if(knownBuild<5000||knownBuild>20000)return null;
   string name="map-"+knownBuild;
   string cached=Path.Combine(cache,name),bundled=Path.Combine(local,name);
   var result=Read(cached,knownBuild)??Read(bundled,knownBuild);
   if(result!=null||!online)return result;
   var raw=Json.Obj(ArchiveTransport.Get("/v1/assets/map?client_version="+knownBuild,token));
   var url=Json.Str(Json.Obj(Json.Get(raw,"images")),"minimap");
   Uri image;
   if(!Uri.TryCreate(url,UriKind.Absolute,out image)||image.Scheme!="https"||image.Host!="assets-bucket.deadlock-api.com"||
    image.UserInfo.Length!=0||!image.IsDefaultPort||!image.AbsolutePath.StartsWith("/assets-api-res/images/maps/",StringComparison.Ordinal))return null;
   var bytes=ArchiveTransport.Download(image,token,3*1024*1024);
   token.ThrowIfCancellationRequested();
   using(var memory=new MemoryStream(bytes))using(var source=System.Drawing.Image.FromStream(memory,true,true)){
    if(source.RawFormat.Guid!=System.Drawing.Imaging.ImageFormat.Png.Guid||source.Width!=source.Height||source.Width<128||source.Width>4096)return null;
    result=Make(knownBuild,raw,new Bitmap(source));
   }
   if(result!=null)try{
    lock(cacheWrite){
     Directory.CreateDirectory(cache);
     string temp=cached+"."+Guid.NewGuid().ToString("N")+".tmp";
     try{
      File.WriteAllBytes(temp,bytes);
      if(File.Exists(cached+".png"))File.Replace(temp,cached+".png",null);else File.Move(temp,cached+".png");
      ArchiveTransport.Write(cached+".json",raw);
     }finally{if(File.Exists(temp))File.Delete(temp);}
     foreach(var file in new DirectoryInfo(cache).EnumerateFiles("map-*.png").OrderByDescending(f=>f.LastWriteTimeUtc).Skip(12)){
      File.Delete(Path.ChangeExtension(file.FullName,".json"));file.Delete();
     }
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
   return result;
  }
  static ReviewMapResource Read(string path,int version){
   try{
    string config=path+".json";
    if(!File.Exists(config)||new FileInfo(config).Length>1024*1024||
     !File.Exists(path+".png")||new FileInfo(path+".png").Length>3*1024*1024)return null;
    var metadata=Json.Obj(ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(config)));
    using(var image=System.Drawing.Image.FromFile(path+".png")){
     if(image.Width<128||image.Width>4096||image.Width!=image.Height)return null;
     return Make(version,metadata,new Bitmap(image));
    }
   }catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}catch(IOException){return null;}
  }
  static ReviewMapResource Make(int version,Dictionary<string,object> data,Bitmap art){
   var radius=MatchIntelligence.DecimalField(data,"radius");
   if(!(radius>=4096&&radius<=32768)){art.Dispose();return null;}
   var lanes=(Json.Get(data,"zipline_paths") as object[]??new object[0]).Select(Json.Obj).Select(row=>{
    var origin=Json.Get(row,"origin") as object[]??new object[0];
    var knots=Json.Get(row,"P0_points") as object[]??new object[0];
    double ox,oy;
    if(origin.Length<2||!D(Convert.ToString(origin[0],CultureInfo.InvariantCulture),out ox)||
     !D(Convert.ToString(origin[1],CultureInfo.InvariantCulture),out oy))return new PointF[0];
    var points=new List<PointF>();
    foreach(var knot in knots.Take(160)){
     var coordinates=knot as object[];
     var words=coordinates==null?Convert.ToString(knot).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries):
      coordinates.Select(v=>Convert.ToString(v,CultureInfo.InvariantCulture)).ToArray();
     double x,y;
     if(words.Length>=2&&D(words[0],out x)&&D(words[1],out y))points.Add(new PointF((float)(x+ox),(float)(y+oy)));
    }
    return points.ToArray();
   }).Where(p=>p.Length>1).Take(4).ToArray();
   // Public objective positions are icon anchors. Offset by half the icon's supplied
   // ten-percent map footprint to use centers consistently with the minimap.
   var objectives=Json.Obj(Json.Get(data,"objective_positions")).Values.Select(Json.Obj).Select(row=>new{
    X=MatchIntelligence.DecimalField(row,"left_relative"),Y=MatchIntelligence.DecimalField(row,"top_relative")
   }).Where(p=>p.X.HasValue&&p.Y.HasValue).Take(40).Select(p=>new PointF((float)(p.X.Value+.05),(float)(p.Y.Value+.05))).ToArray();
   var locations=new List<ReplayObjectTrack>();
   Action<object,string> collect=(rows,layer)=>{
    foreach(var row in (rows as object[]??new object[0]).Select(Json.Obj).Take(1500)){
     var raw=Json.Get(row,"position");var coordinates=raw as object[];
     string[] words=coordinates==null?Convert.ToString(raw).Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries):coordinates.Select(v=>Convert.ToString(v,CultureInfo.InvariantCulture)).ToArray();
     double x,y;if(words.Length<2||!D(words[0],out x)||!D(words[1],out y)||Math.Abs(x)>radius.Value||Math.Abs(y)>radius.Value)continue;
     string name=Json.Str(row,"name"),kind=Json.Str(row,"kind");
     locations.Add(new ReplayObjectTrack{Id="map:"+locations.Count,Layer=layer,Name=(name.Length>0?name+" · ":"")+kind,Samples=new[]{new ReplayObjectSample{Second=0,X=x,Y=y,Status=3}}});
    }
   };
   collect(Json.Get(data,"neutral_camps"),"camp");
   var entities=Json.Obj(Json.Get(data,"entities"));
   collect(Json.Get(entities,"crates"),"breakable");collect(Json.Get(entities,"tough_crates"),"breakable");collect(Json.Get(entities,"golden_statues"),"buff");
   return new ReviewMapResource{Build=version,Radius=radius.Value,Image=art,Lanes=lanes,Objectives=objectives,Locations=locations.ToArray()};
  }
  static bool D(string s,out double value){return double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&!double.IsNaN(value)&&!double.IsInfinity(value);}
  public void Dispose(){if(Image!=null)Image.Dispose();}
 }
}
