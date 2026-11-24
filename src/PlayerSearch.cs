using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;

namespace DeadlockOverlay {
 public sealed class SteamPerson {
  public long Account;
  public string Name,Avatar,Vanity;
  public int? RecentGames,TeamBadge;
  public string ProfileUrl{get{return "https://steamcommunity.com/profiles/"+(SteamQuery.Base+Account)+"/";}}
  public static SteamPerson Parse(object value){
   var profile=Json.Obj(value);
   long id=Json.Number(profile,"account_id")??0;
   if(id<=0||id>uint.MaxValue)return null;
   var url=SteamQuery.Parse(Json.Str(profile,"profileurl"));
   var avatar=Json.Str(profile,"avatarmedium");Uri image;
   if(!Uri.TryCreate(avatar,UriKind.Absolute,out image)||image.Scheme!="https"||!image.IsDefaultPort||image.UserInfo.Length>0||
    image.Host!="avatars.steamstatic.com"&&image.Host!="avatars.akamai.steamstatic.com")avatar="";
   string name=SteamQuery.DisplayName(Json.Str(profile,"personaname"));
   return new SteamPerson{Account=id,Name=name.Length>0?name:"Account "+id,Avatar=avatar,Vanity=url==null?null:url.Vanity,
    RecentGames=(int?)Json.Number(profile,"matches_played_last_30d"),TeamBadge=(int?)Json.Number(profile,"last_team_avg_badge")};
  }
  public static string ShortName(string value){
   if(string.IsNullOrEmpty(value))return "";
   int elements=0,cut=0,regional=0,previous=0;
   var starts=StringInfo.ParseCombiningCharacters(value);
   foreach(int pos in starts){
    int code=char.IsSurrogatePair(value,pos)?char.ConvertToUtf32(value,pos):value[pos];
    bool flag=code>=0x1f1e6&&code<=0x1f1ff;
    bool extension=code==0x200d||previous==0x200d||code>=0x1f3fb&&code<=0x1f3ff||
     code>=0xfe00&&code<=0xfe0f||code>=0xe0020&&code<=0xe007f||flag&&regional%2==1;
    if(!extension&&++elements>18)return value.Substring(0,cut)+"…";
    if(elements==18&&!extension)cut=pos;
    regional=flag?regional+1:0;previous=code;
   }
   return value;
  }
 }
 public sealed class SteamQuery {
  public const long Base=76561197960265728L;
  public long Account;
  public string Nick,Vanity;
  public string Key{get{return Account>0?"account/"+Account:Vanity!=null?"vanity/"+Vanity:"nick/"+Normalize(Nick);}}
  public static string Normalize(string value){return (value??"").Normalize(NormalizationForm.FormC);}
  public static string DisplayName(string value){
   var clean=new string((value??"").Where(c=>!char.IsControl(c)).ToArray());
   var positions=StringInfo.ParseCombiningCharacters(clean);
   return positions.Length>96?clean.Substring(0,positions[96]):clean;
  }
  public static SteamQuery Parse(string input){
   var text=(input??"").Trim();
   if(text.Length==0||text.Length>240||text.Any(char.IsControl))return null;
   long id;
   if(text.All(c=>c>='0'&&c<='9'))return long.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out id)?Numeric(id,false):null;
   if(text.StartsWith("steamcommunity.com/",StringComparison.OrdinalIgnoreCase))text="https://"+text;
   if(text.IndexOf("://",StringComparison.Ordinal)>=0){
    Uri url;
    if(!Uri.TryCreate(text,UriKind.Absolute,out url)||(url.Scheme!="https"&&url.Scheme!="http")||!url.IsDefaultPort||
       url.UserInfo.Length!=0||!url.Host.Equals("steamcommunity.com",StringComparison.OrdinalIgnoreCase))return null;
    var path=url.AbsolutePath.Trim('/').Split('/');
    if(path.Length!=2)return null;
    if(path[0]=="profiles")return long.TryParse(path[1],NumberStyles.None,CultureInfo.InvariantCulture,out id)?Numeric(id,true):null;
    if(path[0]=="id"&&path[1].Length>0&&path[1].Length<=64&&path[1].All(c=>c>='0'&&c<='9'||c>='a'&&c<='z'||c>='A'&&c<='Z'||c=='_'||c=='-'))
     return new SteamQuery{Vanity=path[1]};
    return null;
   }
   try{Normalize(text);return new SteamQuery{Nick=text};}catch(ArgumentException){return null;}
  }
  public static SteamQuery Numeric(long id,bool steam64){
   if(id>Base)id-=Base;else if(steam64)return null;
   return id>0&&id<=uint.MaxValue?new SteamQuery{Account=id}:null;
  }
 }
 public sealed class PlayerSearchService {
  readonly Func<string,CancellationToken,object> get;
  readonly object gate=new object();
  sealed class Cache {public DateTime Time;public SteamPerson[] People;}
  readonly Dictionary<string,Cache> cache=new Dictionary<string,Cache>(StringComparer.OrdinalIgnoreCase);
  public Func<string,CancellationToken,long> ResolveVanity;
  public PlayerSearchService(Func<string,CancellationToken,object> fetch=null){get=fetch??ArchiveTransport.Get;}
  public SteamPerson[] Resolve(IEnumerable<long> accounts,CancellationToken token){
   var ids=accounts.Where(a=>a>0&&a<=uint.MaxValue).Distinct().Take(12).ToArray();
   if(ids.Length==0)return new SteamPerson[0];
   var data=get("/v1/players/steam?account_ids="+string.Join(",",ids),token) as object[];
   return (data??new object[0]).Select(SteamPerson.Parse).Where(p=>p!=null&&ids.Contains(p.Account)).GroupBy(p=>p.Account).Select(g=>g.First()).ToArray();
  }
  public SteamPerson[] Search(SteamQuery query,bool includeInactive,CancellationToken token){
   token.ThrowIfCancellationRequested();
   if(query==null)throw new ArgumentException("Invalid Steam query");
   string key=query.Key+"/"+includeInactive;
   lock(gate){Cache found;if(cache.TryGetValue(key,out found)&&(DateTime.UtcNow-found.Time).TotalMinutes<10)return found.People;}
   bool direct=query.Account>0;
   var data=get(PathFor(query,includeInactive),token) as object[];
   if(data==null)throw new IOException("Search unavailable");
   if(data.Length==0&&!direct&&!includeInactive&&query.Vanity==null){
    token.ThrowIfCancellationRequested();data=get(PathFor(query,true),token) as object[];
    if(data==null)throw new IOException("Search unavailable");
   }
   var people=data.Select(SteamPerson.Parse).Where(p=>p!=null&&
    (!direct||p.Account==query.Account)&&(query.Vanity==null||string.Equals(query.Vanity,p.Vanity,StringComparison.OrdinalIgnoreCase)))
    .GroupBy(p=>p.Account).Select(g=>g.First())
    .OrderByDescending(p=>query.Nick!=null&&string.Equals(SafeKey(p.Name),SteamQuery.Normalize(query.Nick),StringComparison.OrdinalIgnoreCase))
    .Take(20).ToArray();
   if(people.Length==0&&query.Vanity!=null&&ResolveVanity!=null){
    long account=ResolveVanity(query.Vanity,token);
    if(account>0)people=Resolve(new[]{account},token);
   }
   token.ThrowIfCancellationRequested();
   lock(gate){cache[key]=new Cache{Time=DateTime.UtcNow,People=people};if(cache.Count>32)cache.Remove(cache.OrderBy(p=>p.Value.Time).First().Key);}
   return people;
  }
  static string SafeKey(string text){try{return SteamQuery.Normalize(text);}catch(ArgumentException){return "";}}
  static string PathFor(SteamQuery query,bool includeInactive){
   return query.Account>0?"/v1/players/steam?account_ids="+query.Account:
    "/v1/players/steam-search?limit=20&min_matches_played_last_30d="+(includeInactive||query.Vanity!=null?"0":"5")+
    "&matches_played_weight=0&search_query="+Uri.EscapeDataString(query.Vanity??SteamQuery.Normalize(query.Nick));
  }
 }
}
