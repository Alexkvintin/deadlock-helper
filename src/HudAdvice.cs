using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
namespace DeadlockOverlay {
 public sealed class HudAdvice : IDisposable {
  readonly object gate=new object();readonly Dictionary<string,ItemSuggestion[]> results=new Dictionary<string,ItemSuggestion[]>();
  readonly Dictionary<CounterMode,ItemSuggestion[]> categories=new Dictionary<CounterMode,ItemSuggestion[]>();
  readonly Dictionary<string,ItemSuggestion[]> historicalAntiHeal=new Dictionary<string,ItemSuggestion[]>();
  readonly HashSet<long> owned=new HashSet<long>();readonly HashSet<string> manual=new HashSet<string>();readonly Dictionary<long,string> markedNames=new Dictionary<long,string>();string manualScope="";int ownedHero;CounterContext current=new CounterContext();
  readonly Dictionary<long,DateTime> iconRetry=new Dictionary<long,DateTime>();
  HelperPick[] pendingPictures=new HelperPick[0];DateTime nextIconCheck;
  HelperSource source;string match="",key="";bool loading,iconsLoading,disposed;int revision,sourceRevision;DateTime retry=DateTime.MinValue;
  readonly bool offlineSource;
  public HudAdvice(HelperSource fixture=null){source=fixture;offlineSource=fixture!=null;}
  public string Context=L.T("Определяю вашего героя…");
  public static string IconFolder{get{return Path.Combine(SettingsManager.Folder,"item-icons");}}
  public int Revision{get{lock(gate)return revision;}}
  public CounterContext CurrentContext{get{lock(gate)return current;}}
  public ItemSuggestion[] Get(Player player){lock(gate){string identity=CounterContext.Key(player);ItemSuggestion[] items;return current.Enemies.Any(p=>CounterContext.Key(p)==identity&&p.Hero==player.Hero&&p.Team==player.Team)&&results.TryGetValue(identity,out items)?items:new ItemSuggestion[0];}}
  public ItemSuggestion[] Get(int hero){lock(gate){var players=current.Enemies.Where(p=>p.Hero==hero).ToArray();return players.Length==1?Get(players[0]):new ItemSuggestion[0];}}
  public ItemSuggestion[] GetCategory(CounterMode mode){lock(gate){ItemSuggestion[] items;return categories.TryGetValue(mode,out items)?items:new ItemSuggestion[0];}}
  public ItemSuggestion[] GetHistoricalAntiHeal(long account,int hero){lock(gate){
   ItemSuggestion[] items;
   return current.Enemies.Any(p=>p.AccountId==account&&p.Hero==hero)&&historicalAntiHeal.TryGetValue(account+"/"+hero,out items)?items:new ItemSuggestion[0];
  }}
  public void SelectLane(string enemy){lock(gate){manual.Clear();if(!string.IsNullOrEmpty(enemy))manual.Add(enemy);manualScope=current.Identity;key="";revision++;}}
  public void ToggleLane(string enemy){lock(gate){if(current.Focus==null||!current.Enemies.Any(p=>CounterContext.Key(p)==enemy))return;if(!manual.Add(enemy))manual.Remove(enemy);manualScope=current.Identity;key="";revision++;}}
  public string ManualLane{get{lock(gate)return manual.OrderBy(x=>x).FirstOrDefault()??"";}}
  public string[] ManualLanes{get{lock(gate)return manual.OrderBy(x=>x).ToArray();}}
  public string OwnedName(long id){lock(gate){string name;return ItemPresentation.Name(id,markedNames.TryGetValue(id,out name)?name:id.ToString());}}
  public void SetOwned(long id,bool value){if(id<=0)return;lock(gate){if(value){var item=categories.Values.SelectMany(x=>x).FirstOrDefault(x=>x.Id==id);if(item!=null)markedNames[id]=item.Name;owned.Add(id);}else{owned.Remove(id);markedNames.Remove(id);}key="";revision++;}}
  public void ClearOwned(){lock(gate){owned.Clear();markedNames.Clear();key="";revision++;}}
  public long[] MarkedOwned{get{lock(gate)return owned.OrderBy(id=>id).ToArray();}}
  public void Update(MatchState state,MapSnapshot map,Settings settings){
   lock(gate){
    if(match!=state.MatchId){match=state.MatchId;key="";manual.Clear();manualScope="";owned.Clear();markedNames.Clear();results.Clear();categories.Clear();historicalAntiHeal.Clear();current=new CounterContext();revision++;}
    if(!settings.ShowItems||(!state.Active&&!LocalSnapshot.Pregame(state.Phase))||state.Demo||map!=null&&map.Ended||!offlineSource&&!state.Connected(DateTime.UtcNow)){Context=settings.ShowItems?L.Choose("Waiting for match","Ожидание матча"):L.Choose("Recommendations disabled","Подсказки отключены");if(results.Count>0||categories.Count>0||current.Focus!=null){results.Clear();categories.Clear();historicalAntiHeal.Clear();key="";current=new CounterContext();revision++;}return;}
    if(!offlineSource&&!UiReview.Active&&!loading&&DateTime.UtcNow>=retry){loading=true;retry=DateTime.UtcNow.AddHours(1);Task.Run(()=>{
     try{if(source==null){try{var cached=HelperSource.Load(false);lock(gate){source=cached;sourceRevision++;}}catch{}}
      var fresh=HelperSource.Load(true);lock(gate){if(!disposed){source=fresh;sourceRevision++;}}
     }catch(Exception e){Log.Write("Counter Helper refresh",e);lock(gate)retry=DateTime.UtcNow.AddMinutes(1);}finally{lock(gate)loading=false;}
    });}
    var context=CounterContext.CreateSelected(state,map,manual);if(context.Identity.Length>0&&context.Identity!=manualScope){manual.Clear();owned.Clear();markedNames.Clear();manualScope=context.Identity;context=CounterContext.CreateSelected(state,map,manual);}
    if(context.Focus!=null&&LocalSnapshot.Pregame(state.Phase)&&context.Phase.Length==0)context.Phase="early";
    current=context;var player=context.Focus;string phase=context.Phase;var mode=(CounterMode)settings.CounterMode;
    if(player!=null&&ownedHero!=player.Hero){owned.Clear();markedNames.Clear();ownedHero=player.Hero;}
    var effectiveOwned=new HashSet<long>(context.OwnedItems);effectiveOwned.UnionWith(owned);
    var threats=source==null?new Dictionary<string,CounterThreat>():AutomaticCounters.Observe(context,source,map!=null&&map.Fresh?map.Seconds:null);
    string evidence=string.Join(",",threats.OrderBy(p=>p.Key).Select(p=>p.Key+"="+p.Value.Signature));
    string next=L.Language+":"+sourceRevision+":"+context.Signature(source==null?"":source.AffordabilityKey(context.Souls),string.Join(",",effectiveOwned.OrderBy(id=>id)),mode)+":"+evidence;
    if(next==key){EnsureIcons(next);return;}key=next;results.Clear();categories.Clear();historicalAntiHeal.Clear();pendingPictures=new HelperPick[0];revision++;
    if(LiveDiagnostics.Enabled)LiveDiagnostics.Event("counter","recompute match="+LiveDiagnostics.Match(state.MatchId)+" phase="+phase+" mode="+mode+" enemies="+context.Enemies.Length+" lane="+context.LaneEnemies.Length);
    Context=player==null?L.T("Определяю вашего героя…"):phase==""?L.T("Ожидание времени матча"):source==null?L.T("Загрузка Counter Helper…"):player.HeroName+" · "+(phase=="early"?L.T("Линия"):phase=="mid"?L.T("Середина"):L.T("Поздняя игра"));
    if(player==null||phase==""||source==null)return;
    if(context.Enemies.Length==0){Context=L.Choose("Waiting for confirmed enemy heroes","Ожидание подтверждённых героев противника");return;}
    var pictures=new List<HelperPick>();var team=new List<ItemSuggestion>();var lane=new List<ItemSuggestion>();var situational=new List<ItemSuggestion>();var auto=new List<ItemSuggestion>();
    bool laneMode=(mode==CounterMode.Lane||mode==CounterMode.Auto&&context.LanePhase)&&context.LaneEnemies.Length>0;
    foreach(var enemy in context.Enemies){string enemyName=string.IsNullOrEmpty(enemy.HeroName)?LocalSnapshot.HeroName(enemy.Hero):enemy.HeroName;string focusName=string.IsNullOrEmpty(player.HeroName)?LocalSnapshot.HeroName(player.Hero):player.HeroName;
     var picks=source.Rank(enemyName,focusName,phase,effectiveOwned,context.Souls);var situation=source.Situational(enemyName,focusName,phase,effectiveOwned,context.Souls);pictures.AddRange(picks);pictures.AddRange(situation);
     var normal=picks.Select(p=>AutomaticCounters.Suggest(p,enemy,context.Souls)).ToArray();var specific=situation.Select(p=>AutomaticCounters.Suggest(p,enemy,context.Souls)).ToArray();team.AddRange(normal);situational.AddRange(specific);
     if(enemy.AccountId>0){var antiHeal=source.AntiHeal(enemyName,focusName,phase,effectiveOwned,context.Souls);historicalAntiHeal[enemy.AccountId+"/"+enemy.Hero]=antiHeal.Select(p=>AutomaticCounters.Suggest(p,enemy,context.Souls)).ToArray();pictures.AddRange(antiHeal);}
     bool onLane=context.LaneEnemies.Any(p=>CounterContext.Key(p)==CounterContext.Key(enemy));if(onLane)lane.AddRange(normal);
     CounterThreat threat;threats.TryGetValue(CounterContext.Key(enemy),out threat);
     var automatic=AutomaticCounters.ForEnemy(source,context,enemy,effectiveOwned,threat);
     if(!context.LanePhase||context.LaneEnemies.Length==0||onLane)auto.AddRange(automatic);
     else auto.AddRange(automatic.Where(p=>p.EvidenceBacked));
     if(!laneMode||onLane)results[CounterContext.Key(enemy)]=mode==CounterMode.Auto?AutomaticCounters.Pick(automatic).Take(2).ToArray():mode==CounterMode.Situational?specific:normal;
    }
    categories[CounterMode.Team]=AutomaticCounters.Merge(team).ToArray();categories[CounterMode.Lane]=AutomaticCounters.Merge(lane).ToArray();categories[CounterMode.Situational]=situational.ToArray();
    categories[CounterMode.Auto]=AutomaticCounters.Pick(auto);
    pictures.AddRange(categories[CounterMode.Auto].Take(24).Select(p=>new HelperPick{Id=p.Id,Image=p.Image}));
    pendingPictures=pictures.GroupBy(x=>x.Id).Select(x=>x.First()).ToArray();nextIconCheck=DateTime.MinValue;EnsureIcons(next);
   }
  }
  void EnsureIcons(string next){
    if(offlineSource||UiReview.Active||iconsLoading||DateTime.UtcNow<nextIconCheck)return;nextIconCheck=DateTime.UtcNow.AddSeconds(5);
    foreach(var id in iconRetry.Where(x=>x.Value<=DateTime.UtcNow).Select(x=>x.Key).ToArray())iconRetry.Remove(id);
    var missing=pendingPictures.Where(x=>!File.Exists(Path.Combine(IconFolder,x.Id+".png"))&&(!iconRetry.ContainsKey(x.Id)||DateTime.UtcNow>=iconRetry[x.Id])).Take(32).ToArray();
    if(missing.Length>0){iconsLoading=true;Task.Run(()=>{try{Directory.CreateDirectory(IconFolder);Parallel.ForEach(missing,new ParallelOptions{MaxDegreeOfParallelism=2},item=>{
     lock(gate)if(disposed||key!=next)return;string path=Path.Combine(IconFolder,item.Id+".png");if(File.Exists(path))return;
     Uri uri;if(!Uri.TryCreate(item.Image,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.Host!="assets-bucket.deadlock-api.com")return;
     string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
     try{
      var req=(HttpWebRequest)WebRequest.Create(uri);req.Timeout=10000;req.ReadWriteTimeout=10000;req.AllowAutoRedirect=false;
      using(var response=req.GetResponse())using(var stream=response.GetResponseStream())using(var image=Image.FromStream(stream))using(var bitmap=new Bitmap(56,56))using(var g=Graphics.FromImage(bitmap)){
       float scale=Math.Min(56f/image.Width,56f/image.Height);g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(image,(56-image.Width*scale)/2,(56-image.Height*scale)/2,image.Width*scale,image.Height*scale);bitmap.Save(temp,System.Drawing.Imaging.ImageFormat.Png);
      }
      if(!File.Exists(path))File.Move(temp,path);
     }catch(Exception e){Log.Write("Counter Helper icon",e);lock(gate)iconRetry[item.Id]=DateTime.UtcNow.AddMinutes(2);}finally{if(File.Exists(temp))File.Delete(temp);}
    });}finally{lock(gate){iconsLoading=false;revision++;}}});}
  }
  public void Dispose(){lock(gate)disposed=true;}
 }
}


