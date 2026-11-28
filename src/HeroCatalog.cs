using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DeadlockOverlay {
 public sealed class HeroIdentity {
  public int Id;
  public string Name,ClassName,Portrait,Art;
 }
 public static class HeroCatalog {
  public const string Source="https://api.deadlock-api.com/v1/assets/heroes";
  public const string Snapshot="2026-11-23";
  static readonly Lazy<Dictionary<int,HeroIdentity>> entries=new Lazy<Dictionary<int,HeroIdentity>>(()=>Load(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","sources.json")));
  public static int ParseId(long? value){return value>0&&value<=100000?(int)value.Value:0;}
  public static bool Known(int id){return entries.Value.ContainsKey(id);}
  public static string Name(int id){
   HeroIdentity entry;
   return entries.Value.TryGetValue(id,out entry)?entry.Name:id>0?L.Choose("Hero #","Герой №")+id:ScoutProfileData.Missing;
  }
  public static string Art(int id){HeroIdentity entry;return entries.Value.TryGetValue(id,out entry)?entry.Art:"";}
  public static int IdForName(string name){if(string.IsNullOrWhiteSpace(name))return 0;var matches=entries.Value.Values.Where(e=>string.Equals(e.Name,name.Trim(),StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();return matches.Length==1?matches[0].Id:0;}
  public static Dictionary<int,HeroIdentity> Parse(object json){
   return (json as object[]??new object[0]).Select(Json.Obj)
    .Select(row=>new HeroIdentity{Id=ParseId(Json.Number(row,"id")),Name=Json.Str(row,"name"),
     ClassName=Json.Str(row,"class_name"),Portrait=Asset(Json.Str(row,"url")),Art=Asset(Json.Str(row,"art"))})
    .Where(r=>r.Id>0&&!string.IsNullOrWhiteSpace(r.Name)).GroupBy(r=>r.Id)
    .Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First());
  }
  static string Asset(string raw){
   Uri uri;
   return Uri.TryCreate(raw,UriKind.Absolute,out uri)&&uri.Scheme=="https"&&uri.Host=="assets-bucket.deadlock-api.com"&&
    uri.UserInfo.Length==0&&uri.IsDefaultPort&&uri.AbsolutePath.StartsWith("/assets-api-res/images/heroes/",StringComparison.Ordinal)?uri.AbsoluteUri:"";
  }
  static Dictionary<int,HeroIdentity> Load(string path){
   try{return Parse(Json.Serializer().DeserializeObject(File.ReadAllText(path)));}
   catch(IOException){return new Dictionary<int,HeroIdentity>();}
   catch(UnauthorizedAccessException){return new Dictionary<int,HeroIdentity>();}
   catch(ArgumentException){return new Dictionary<int,HeroIdentity>();}
   catch(InvalidOperationException){return new Dictionary<int,HeroIdentity>();}
  }
 }
 public sealed class HeroPreference {
  public int[] MostPlayed=new int[0];
  public int Main,MostGames,Sample,KnownHeroes,MainGames,MainSample;
  public static HeroPreference Measure(IEnumerable<ScoutMatch> history,int limit,int mode=0){
   var rows=history.Where(m=>mode==0||m.Mode==mode).Take(limit>0?limit:500).ToArray();
   var counts=rows.Where(m=>HeroCatalog.Known(m.Hero)).GroupBy(m=>m.Hero).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).ToArray();
   var result=new HeroPreference{Sample=rows.Length,KnownHeroes=counts.Sum(g=>g.Count())};
   if(counts.Length==0)return result;
   result.MostGames=counts[0].Count();
   result.MostPlayed=counts.TakeWhile(g=>g.Count()==result.MostGames).Select(g=>g.Key).ToArray();
   var recent=rows.Take(20).ToArray();
   if(recent.Length==20&&recent.All(m=>HeroCatalog.Known(m.Hero))){
    var eligible=recent.GroupBy(m=>m.Hero).Where(g=>g.Count()>=10).ToArray();
    if(eligible.Length==1){result.Main=eligible[0].Key;result.MainGames=eligible[0].Count();result.MainSample=20;return result;}
   }
   if(result.MostPlayed.Length==1&&result.KnownHeroes>=20&&result.MostGames*2>=rows.Length){
    result.Main=result.MostPlayed[0];result.MainGames=result.MostGames;result.MainSample=rows.Length;
   }
   return result;
  }
 }
}
