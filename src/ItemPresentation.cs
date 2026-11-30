using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
namespace DeadlockOverlay {
 public static class ItemPresentation {
  static readonly object gate=new object();
  static volatile Dictionary<long,string> english=new Dictionary<long,string>(),russian=new Dictionary<long,string>();
  static volatile Dictionary<long,ReviewItem> catalogue=new Dictionary<long,ReviewItem>();
  static volatile bool englishOnly;
  static int revision;static Task load;static DateTime retry;static bool lastOnline;
  public static int Revision{get{lock(gate)return revision;}}
  public static string Locale{get{return L.Language=="ru"&&!englishOnly?"ru":"en";}}
  public static event Action Changed;
  public static string Name(long id,string fallback,bool shop=true){string name;if((shop?Locale:L.Language)=="ru"&&russian.TryGetValue(id,out name))return name;return english.TryGetValue(id,out name)?name:fallback??"";}
  public static void Configure(Settings settings){if(settings==null)return;bool next=settings.EnglishItemNames;if(next!=englishOnly){englishOnly=next;Notify();}Ensure(settings.Scout.Network&&!UiReview.Active);}
  static void Notify(){lock(gate)revision++;var changed=Changed;if(changed!=null)changed();}
  internal static Dictionary<long,ReviewItem> Catalogue{get{return catalogue;}}
  public static Task Ensure(bool online){lock(gate){if(load!=null&&(!load.IsCompleted||DateTime.UtcNow<retry&&(!online||lastOnline)))return load;lastOnline=online;retry=DateTime.UtcNow.AddMinutes(15);load=Task.Run(()=>{Read("en",online);Read("ru",online);});return load;}}
  static void Read(string language,bool online){try{
   string folder=Path.Combine(SettingsManager.Folder,"counter-helper"),path=Path.Combine(folder,language=="ru"?"items-ru.json":"items.json");
   var json=Json.Serializer();json.MaxJsonLength=16*1024*1024;
   string raw=File.Exists(path)&&new FileInfo(path).Length<16*1024*1024?File.ReadAllText(path):null;
   if(raw==null&&online){var request=(HttpWebRequest)WebRequest.Create("https://api.deadlock-api.com/v1/assets/items?language="+(language=="ru"?"russian":"english"));request.Timeout=10000;request.ReadWriteTimeout=10000;request.AllowAutoRedirect=false;ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
    using(var response=request.GetResponse())using(var input=response.GetResponseStream())using(var output=new MemoryStream()){var buffer=new byte[8192];int count;while((count=input.Read(buffer,0,buffer.Length))>0){if(output.Length+count>16*1024*1024)throw new InvalidDataException();output.Write(buffer,0,count);}raw=System.Text.Encoding.UTF8.GetString(output.ToArray());}
    if(!(json.DeserializeObject(raw) is object[]))return;Directory.CreateDirectory(folder);if(!File.Exists(path)){string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(temp,raw);if(!File.Exists(path))File.Move(temp,path);}finally{if(File.Exists(temp))File.Delete(temp);}}
   }
   if(raw==null)return;var names=new Dictionary<long,string>();var items=new Dictionary<long,ReviewItem>();foreach(var row in json.DeserializeObject(raw) as object[]??new object[0]){var d=Json.Obj(row);long id=Json.Number(d,"id")??0;string name=Json.Str(d,"name");if(id<=0||name.Length==0)continue;names[id]=name;if(language=="en")items[id]=new ReviewItem{Id=id,Hero=(int)(Json.Number(d,"hero")??0),Name=name,ClassName=Json.Str(d,"class_name"),Kind=Json.Str(d,"item_slot_type"),Ability=Json.Str(d,"type")=="ability",Shop=Json.Str(d,"type")=="upgrade"&&Json.Bool(d,"shopable"),Image=Json.Str(d,"shop_image").Length>0?Json.Str(d,"shop_image"):Json.Str(d,"image")};}
   if(names.Count==0)return;var old=language=="ru"?russian:english;if(old.Count==names.Count&&names.All(x=>old.ContainsKey(x.Key)&&old[x.Key]==x.Value)&&(language=="ru"||catalogue.Count==items.Count&&items.All(x=>catalogue.ContainsKey(x.Key)&&catalogue[x.Key].Image==x.Value.Image&&catalogue[x.Key].ClassName==x.Value.ClassName&&catalogue[x.Key].Shop==x.Value.Shop)))return;
   if(language=="ru")russian=names;else{english=names;catalogue=items;}Notify();
  }catch(Exception e){Log.Write("Item names "+language,e);}}
 }
}
