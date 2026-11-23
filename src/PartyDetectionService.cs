using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
namespace DeadlockOverlay {
 public enum PartyConfidence { Unknown,Likely,Confirmed }
 public sealed class HistoricalMate {public long Account;public int Matches,Wins;public long[] MatchIds=new long[0];}
 public sealed class CurrentPartyEvidence {public long Account,MatchId;public string Group="",Source="";public DateTime Observed;public bool DirectCurrentRoster;}
 public sealed class PartyInfo {
  public PartyConfidence Confidence;public string Group="",Reason="";public Color Color;public long[] Members=new long[0];
  public static PartyInfo Unknown(){return new PartyInfo{Confidence=PartyConfidence.Unknown,Reason=L.Choose("Current party is unknown. Shared games alone do not establish a group.","Текущая пати неизвестна. Общие игры сами по себе не подтверждают группу.")};}
 }
 // One registry per match/session. Keep it when the roster or evidence changes.
 // Persist Export() and restore with the constructor to preserve allocations on restart.
 // State contains identities only: it never persists or manufactures party evidence.
 public sealed class PartySessionRegistry {
  readonly List<string> identities=new List<string>();
  readonly Dictionary<string,int> slots=new Dictionary<string,int>(StringComparer.Ordinal);
  static readonly Color[] palette={Color.FromArgb(86,180,233),Color.FromArgb(230,159,0),Color.FromArgb(0,158,115),Color.FromArgb(204,121,167),Color.FromArgb(240,228,66),Color.FromArgb(213,94,0)};
  public PartySessionRegistry(){}
  public PartySessionRegistry(string state){
   if(state==null)throw new ArgumentNullException("state");
   var lines=state.Split('\n');
   if(lines[0]!="party-slots-v1")throw new ArgumentException("Unsupported party registry state.","state");
   foreach(var key in lines.Skip(1)){
    if(key.Length==0||slots.ContainsKey(key))throw new ArgumentException("Invalid party registry state.","state");
    slots.Add(key,identities.Count);identities.Add(key);
   }
  }
  public string Export(){lock(slots)return "party-slots-v1"+(identities.Count==0?"":"\n"+string.Join("\n",identities));}
  internal static string Key(int team,IEnumerable<long> members){return team.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+string.Join(",",members.Distinct().OrderBy(x=>x).Select(x=>x.ToString(System.Globalization.CultureInfo.InvariantCulture)));}
  internal void Decorate(PartyInfo info,int team){lock(slots){
   string key=Key(team,info.Members);int slot;
   if(!slots.TryGetValue(key,out slot)){
    // Never wrap/reuse a color: fail explicitly if the RGB space is exhausted.
    if(identities.Count>=0x1000000)throw new InvalidOperationException("Party color space exhausted.");
    slot=identities.Count;slots.Add(key,slot);identities.Add(key);
   }
   int n=slot;string label="";do{label=(char)('A'+n%26)+label;n=n/26-1;}while(n>=0);
   info.Group=label;info.Color=SlotColor(slot);
  }}
  static Color SlotColor(int slot){
   if(slot<palette.Length)return palette[slot];
   // Enumerate remaining RGB values bijectively, excluding the reserved palette.
   int rgb=slot-palette.Length;
   foreach(int reserved in palette.Select(c=>c.ToArgb()&0xffffff).OrderBy(x=>x))if(rgb>=reserved)rgb++;
   return Color.FromArgb(255,(rgb>>16)&255,(rgb>>8)&255,rgb&255);
  }
 }
 public static class PartyDetectionService {
  // Compatibility identity only; display allocation uses the full identity, never this hash.
  static readonly Dictionary<string,PartySessionRegistry> sessions=new Dictionary<string,PartySessionRegistry>(StringComparer.Ordinal);
  static readonly LinkedList<string> recentSessions=new LinkedList<string>();
  // The legacy API cannot distinguish successive unknown-ID matches with identical rosters.
  // Use the registry overload for explicit lifecycle and Export/restore for restart persistence.
  public static uint Identity(int team,IEnumerable<long> members){unchecked{uint hash=2166136261;foreach(char c in team+":"+string.Join(",",members.Distinct().OrderBy(x=>x)))hash=(hash^c)*16777619;return hash;}}
  public static Dictionary<long,PartyInfo> Analyze(ScoutRow[] rows,Func<long,ScoutProfile> profile,IEnumerable<CurrentPartyEvidence> current,long match,DateTime now){
   string key=match>0?"match:"+match.ToString(System.Globalization.CultureInfo.InvariantCulture):"roster:"+string.Join(";",rows.GroupBy(r=>r.Team).OrderBy(g=>g.Key).Select(g=>PartySessionRegistry.Key(g.Key,g.Select(r=>r.Account))));
   PartySessionRegistry session;
   lock(sessions){
    if(!sessions.TryGetValue(key,out session)){session=new PartySessionRegistry();sessions.Add(key,session);}
    recentSessions.Remove(key);recentSessions.AddLast(key);
    if(recentSessions.Count>32){sessions.Remove(recentSessions.First.Value);recentSessions.RemoveFirst();}
   }
   return Analyze(rows,profile,current,match,now,session);
  }
  public static Dictionary<long,PartyInfo> Analyze(ScoutRow[] rows,Func<long,ScoutProfile> profile,IEnumerable<CurrentPartyEvidence> current,long match,DateTime now,PartySessionRegistry session){
   if(session==null)throw new ArgumentNullException("session");
   rows=rows.Where(r=>r!=null&&r.Account>0&&(r.Team==2||r.Team==3)).GroupBy(r=>r.Account).Where(g=>g.Count()==1).Select(g=>g.First()).ToArray();
   var result=rows.ToDictionary(r=>r.Account,r=>PartyInfo.Unknown());var available=rows.ToDictionary(r=>r.Account);
   Action<long[],PartyConfidence,string> assign=(members,confidence,reason)=>{if(members.Length<2||members.Length>6)return;var info=new PartyInfo{Confidence=confidence,Members=members,Reason=reason};foreach(long id in members)result[id]=info;};
   // Only an explicit current-roster source can confirm a group. No current producer
   // supplies this evidence; history, friendship and same_party never enter here.
   var direct=(current??new CurrentPartyEvidence[0]).Where(e=>e!=null&&e.DirectCurrentRoster&&match>0&&e.MatchId==match&&!string.IsNullOrWhiteSpace(e.Source)&&!string.IsNullOrWhiteSpace(e.Group)&&e.Observed<=now&&(now-e.Observed).TotalSeconds<=30&&available.ContainsKey(e.Account)).ToArray();
   var conflicting=new HashSet<long>(direct.GroupBy(e=>e.Account).Where(g=>g.Select(e=>new{e.Source,e.Group}).Distinct().Count()>1).Select(g=>g.Key));
   foreach(var group in direct.Where(e=>!conflicting.Contains(e.Account)).GroupBy(e=>new{available[e.Account].Team,e.Source,e.Group}).OrderBy(g=>g.Key.Team).ThenBy(g=>g.Key.Source).ThenBy(g=>g.Key.Group))
    assign(group.Select(e=>e.Account).Distinct().OrderBy(x=>x).ToArray(),PartyConfidence.Confirmed,L.Choose("Direct current-roster evidence: ","Прямые сведения текущего состава: ")+group.Key.Source);
   foreach(var team in rows.GroupBy(r=>r.Team).OrderBy(g=>g.Key)){
    var candidates=team.Where(r=>result[r.Account].Confidence==PartyConfidence.Unknown&&!conflicting.Contains(r.Account)).OrderBy(r=>r.Account).Take(6).Select(r=>profile(r.Account)).ToArray();
    var likely=RepeatedGroups(candidates,now);
    foreach(var group in likely){
     if(likely.Any(other=>Ambiguous(group,other)))continue;
     if(group.Members.Any(id=>result[id].Confidence!=PartyConfidence.Unknown))continue;
     assign(group.Members,PartyConfidence.Likely,L.Choose("Shared lineup: ","Общий состав: ")+group.Count+L.Choose(" matches across "," матчей за ")+group.Days+
       L.Choose(" UTC dates in the last 14 days. Smallest share of recent games: "," дат UTC за последние 14 дней. Наименьшая доля недавних игр: ")+
       group.Share.ToString("P0")+" ("+group.Count+"/"+group.LargestHistory+")"+L.Choose(". Public historical friendship corroborates these games.",". Игры подтверждаются публичными сведениями об исторической дружбе."));
    }
   }
   // Allocate after detection in canonical order, independent of confidence/source order.
   lock(session){foreach(var info in result.Values.Where(p=>p.Confidence!=PartyConfidence.Unknown).Distinct().OrderBy(p=>available[p.Members[0]].Team).ThenBy(p=>p.Members.Min()))session.Decorate(info,available[info.Members[0]].Team);}
   return result;
  }
  sealed class RepeatedGroup {
   public long[] Members;
   public int Count,Days,LargestHistory;
   public long Last;
   public double Share;
  }
  static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
  static bool Ambiguous(RepeatedGroup group,RepeatedGroup other){
   return !ReferenceEquals(group,other)&&group.Members.Length==other.Members.Length&&group.Count==other.Count&&
    group.Days==other.Days&&group.LargestHistory==other.LargestHistory&&group.Members.Any(other.Members.Contains);
  }
  static bool Fresh(DateTime fetched,DateTime now){return fetched<=now&&now-fetched<=TimeSpan.FromMinutes(30);}
  static IEnumerable<long> MateMatches(ScoutProfile profile,long account,DateTime now){
   if(!Fresh(profile.MatesFetched,now))return Enumerable.Empty<long>();
   return (profile.Mates??new HistoricalMate[0]).Where(m=>m!=null&&m.Account==account).SelectMany(m=>m.MatchIds??new long[0]);
  }
  static RepeatedGroup[] RepeatedGroups(ScoutProfile[] profiles,DateTime now){
   profiles=profiles.Where(p=>p!=null&&p.Loaded&&Fresh(p.Fetched,now)).Take(6).ToArray();
   long latest=(long)(now-Epoch).TotalSeconds,earliest=latest-14*86400;
   var histories=profiles.Select(p=>ScoutStatistics.History(p).Where(m=>m.Start>=earliest&&m.Start+(long)m.Duration.Value<=latest).Take(20).ToDictionary(m=>m.Id)).ToArray();
   var edges=new Dictionary<int,HashSet<long>>();
   for(int a=0;a<profiles.Length;a++)for(int b=a+1;b<profiles.Length;b++){
    var corroborated=new HashSet<long>(MateMatches(profiles[a],profiles[b].Account,now).Concat(MateMatches(profiles[b],profiles[a].Account,now)));
    edges[a*6+b]=new HashSet<long>(histories[a].Values.Where(m=>m.Team>=0&&m.Team<=1&&histories[b].ContainsKey(m.Id)&&histories[b][m.Id].Team==m.Team&&corroborated.Contains(m.Id)).Select(m=>m.Id));
   }
   var groups=new List<RepeatedGroup>();
   for(int mask=1;mask<(1<<profiles.Length);mask++){
    var indices=Enumerable.Range(0,profiles.Length).Where(i=>(mask&(1<<i))!=0).ToArray();
    if(indices.Length<2)continue;
    var shared=new HashSet<long>(edges[indices[0]*6+indices[1]]);
    for(int a=0;a<indices.Length&&shared.Count>=3;a++)for(int b=a+1;b<indices.Length;b++)shared.IntersectWith(edges[indices[a]*6+indices[b]]);
    if(shared.Count<3)continue;
    int largestHistory=indices.Max(i=>histories[i].Count);
    int smallestHistory=indices.Min(i=>histories[i].Count);
    double share=shared.Count/(double)largestHistory;
    var starts=shared.Select(id=>histories[indices[0]][id].Start).ToArray();
    int days=starts.Select(t=>t/86400).Distinct().Count();
    if(share<.15||days<2||smallestHistory<8&&shared.Count<4)continue;
    groups.Add(new RepeatedGroup{Members=indices.Select(i=>profiles[i].Account).ToArray(),Count=shared.Count,Days=days,Last=starts.Max(),Share=share,LargestHistory=largestHistory});
   }
   return groups.OrderByDescending(g=>g.Members.Length).ThenByDescending(g=>g.Count).ThenByDescending(g=>g.Share).ThenByDescending(g=>g.Days).ThenByDescending(g=>g.Last).ToArray();
  }
  public static string LikelyEvidence(ScoutProfile a,ScoutProfile b,DateTime now){
   var group=RepeatedGroups(new[]{a,b},now).FirstOrDefault();
   return group==null?null:group.Count+L.Choose(" repeated same-team matches with historical friendship evidence"," совместных матчей с историческими сведениями о дружбе");
  }
 }
 public sealed class ScoutDecoration {public int Hero;public PlayerInsight[] Tags=new PlayerInsight[0];public int Badge;public string RankPath="";public PartyInfo Party=PartyInfo.Unknown();public DateTime RankFetched;}
 public static class ScoutDecorations {
  static Dictionary<long,ScoutDecoration> snapshot=new Dictionary<long,ScoutDecoration>();
  public static int Revision{get;private set;}
  public static void Publish(Dictionary<long,ScoutDecoration> values){snapshot=values;Revision++;}
  public static ScoutDecoration Get(long account){ScoutDecoration d;return snapshot.TryGetValue(account,out d)?d:new ScoutDecoration();}
  public static bool VisibleParty(PartyInfo p,ScoutOptions o){return o.ShowParty&&p!=null&&(p.Confidence==PartyConfidence.Confirmed||p.Confidence==PartyConfidence.Likely&&o.ShowLikelyParty);}
 }
 public sealed class ScoutRankImages:IDisposable {
  readonly Dictionary<string,Image> images=new Dictionary<string,Image>();readonly Dictionary<string,DateTime> retry=new Dictionary<string,DateTime>();
  public Image Get(string path){if(string.IsNullOrEmpty(path))return null;Image value;if(images.TryGetValue(path,out value))return value;DateTime next;if(retry.TryGetValue(path,out next)&&DateTime.UtcNow<next)return null;retry[path]=DateTime.UtcNow.AddSeconds(5);try{if(System.IO.File.Exists(path))using(var raw=Image.FromFile(path)){value=new Bitmap(raw,48,48);images[path]=value;return value;}}catch{}return null;}
  public void Dispose(){foreach(var image in images.Values)image.Dispose();images.Clear();}
 }
}
