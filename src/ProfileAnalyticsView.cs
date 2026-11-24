using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  const string ProfileOverview="overview";
  string analyticsTab=ProfileOverview;
  int analyticsHero,analyticsMode,analyticsLimit=30;
  int laneLimit=50;
  long analyticsMatch;
  readonly Dictionary<int,GlobalResult> globalResults=new Dictionary<int,GlobalResult>();
  readonly CancellationTokenSource globalLifetime=new CancellationTokenSource();
  bool analyticsDisposed;
  RankedSeason[] seasons=RankedSeasons.Read(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","ranked-seasons.json"));
  DateTime nextSeasonRefresh;
  bool seasonRefreshing;
  long NowUnix{get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
  RankedSeason Season{get{return RankedSeasons.Choose(seasons,analyticsMode,NowUnix);}}
  void RefreshSeasons(){
   if(UiReview.Active||Options==null||!Options.Network||seasonRefreshing||DateTime.UtcNow<nextSeasonRefresh)return;
   seasonRefreshing=true;
   string path=Path.Combine(SettingsManager.Folder,"ranked-seasons.json");
   var token=globalLifetime.Token;
   Task.Run(()=>{
    var cached=RankedSeasons.Read(path);
    if(cached.Length>0&&(DateTime.UtcNow-File.GetLastWriteTimeUtc(path)).TotalHours<24)return cached;
    try{return RankedSeasons.Refresh(path,token);}catch(OperationCanceledException){throw;}catch(Exception){return cached;}
   },token).ContinueWith(task=>{
    if(task.IsCanceled||task.IsFaulted||IsDisposed||!IsHandleCreated||token.IsCancellationRequested)return;
    try{BeginInvoke((Action)(()=>{
     seasonRefreshing=false;nextSeasonRefresh=DateTime.UtcNow.AddMinutes(task.Result.Length>0?120:10);
     if(task.Result.Length==0)return;
     seasons=task.Result;RefreshProfile();ProfileSelectionChanged();
    }));}catch(InvalidOperationException){}
   },TaskScheduler.Default);
  }
  sealed class GlobalResult {
   public object Data;
   public int Interval;
   public DateTime At;
   public bool Loading;
  }
  void ResetAnalytics(){
   profileGeneration++;
   analyticsTab=ProfileOverview;analyticsHero=0;analyticsMode=0;analyticsLimit=30;analyticsMatch=0;laneLimit=50;
   HideLocalProfile();
  }
  int FocusHero(RowData data,ScoutRow row){return analyticsHero>0?analyticsHero:data.Historical.Id>0?data.Historical.Id:row.Hero;}
  ScoutMatch[] PeriodHistory(RowData data,int hero=0){
   var season=Season;
   return data.History.Where(m=>(hero==0||m.Hero==hero)&&RankedSeasons.Allows(m,analyticsMode,season)).ToArray();
  }
  int AnalyticsHero(RowData data,ScoutRow row){return analyticsTab=="heroes"||analyticsTab=="laning"?FocusHero(data,row):analyticsHero;}
  ScoutMatch[] AnalyticsSample(RowData data,ScoutRow row){
   var rows=PeriodHistory(data,AnalyticsHero(data,row));
   if(analyticsTab=="matchups")return rows.Where(m=>m.Won.HasValue).ToArray();
   return rows.Take(analyticsTab=="laning"?laneLimit:analyticsLimit).ToArray();
  }
  ScoutMatch[] DetailRequests(RowData data,ScoutRow row){
   var sample=AnalyticsSample(data,row);
   if(analyticsMatch>0)sample=sample.OrderByDescending(m=>m.Id==analyticsMatch).ToArray();
   return sample;
  }
  void GlobalLookup(int mode){
   var season=RankedSeasons.Choose(seasons,mode,NowUnix);
   if(Options==null||!Options.Network||mode==0||mode!=1&&season==null||globalLifetime.IsCancellationRequested||analyticsHero==0)return;
   GlobalResult result;
   if(!globalResults.TryGetValue(mode,out result))globalResults[mode]=result=new GlobalResult();
   var now=DateTime.UtcNow;
   int interval=season==null?0:season.Interval;
   if(result.Interval!=interval){result.Data=null;result.At=DateTime.MinValue;result.Interval=interval;}
   if(result.Loading||(now-result.At)<(result.Data==null?TimeSpan.FromMinutes(2):TimeSpan.FromMinutes(30)))return;
   result.Loading=true;
   var token=globalLifetime.Token;
   Task.Run(()=>HeroAnalytics.GetGlobal(mode==1?1:4,now,token,season),token).ContinueWith(task=>{
    object value=task.Status==TaskStatus.RanToCompletion?task.Result:null;
    if(task.IsFaulted){var error=task.Exception;Log.Write("Global hero matchups",error.InnerException??error);}
    if(!IsHandleCreated||IsDisposed||token.IsCancellationRequested)return;
    try{BeginInvoke((Action)(()=>{
     if(IsDisposed||token.IsCancellationRequested)return;
     result.Loading=false;if(result.Interval==interval){result.At=now;if(value is object[])result.Data=value;}
     ProfileSelectionChanged();Invalidate();
    }));}catch(InvalidOperationException){/* The profile window closed. */}
   },TaskScheduler.Default);
   ProfileSelectionChanged();Invalidate();
  }
  HeroMatchup[] GlobalRows(int hero,GlobalResult global){return global==null||global.Data==null?new HeroMatchup[0]:HeroAnalytics.ParseGlobal(global.Data,hero);}
  ScoutMatch EarlyMatch(ScoutMatch[] sample){
   return analyticsMatch>0?sample.FirstOrDefault(m=>m.Id==analyticsMatch):
    sample.FirstOrDefault(m=>HeroAnalytics.Early(m,Detail(m.Id)).Any());
  }
  HeroMetric[] ProfileMetrics(ScoutMatch[] sample){return HeroAnalytics.Metrics(sample,Detail);}
  string MetricLabel(string key){
   switch(key){
    case "win":return T("Win rate","Победы");
    case "ranked":return T("Ranked win rate","Победы в рейтинге");
    case "kda":return T("Average KDA ratio","Средний KDA");
    case "damage":return T("Hero damage/min","Урон героям/мин");
    case "objectives":return T("Objective damage/min","Урон строениям/мин");
    case "economy":return T("Souls/min","Души/мин");
    case "healing":return T("Healing/min","Лечение/мин");
    case "deaths":return T("Deaths/10 min","Смерти/10 мин");
    case "duration":return T("Duration (min)","Длительность (мин)");
    default:return key;
   }
  }
  string MetricValue(HeroMetric metric){return ScoutProfileData.N(metric.Value)+(metric.Value.HasValue&&(metric.Key=="win"||metric.Key=="ranked")?"%":"");}
  int DrawAnalytics(Graphics g,ScoutRow row,RowData data,int y,float width,string tab){
   if(analyticsTab!=tab)analyticsTab=tab;
   int hero=FocusHero(data,row);
   Segments(g,new[]{T("All modes","Все режимы"),T("Ranked","Рейтинг"),T("Unranked","Обычный")},
    analyticsMode==4?1:analyticsMode==1?2:0,y,width,i=>{analyticsMode=i==1?4:i==2?1:0;analyticsMatch=0;RefreshProfile();});y+=44;
   Button(g,LocalSnapshot.HeroName(hero)+" ▾",new RectangleF(16,y,Math.Min(280,width),36),()=>{
    var menu=ProfileMenu();menu.Reset();
    foreach(int id in data.History.Select(m=>m.Hero).Where(id=>id>0).Distinct().Take(80)){
     int choice=id;menu.Add(LocalSnapshot.HeroName(choice),()=>{analyticsHero=choice;analyticsMatch=0;RefreshProfile();Invalidate();},choice==hero);
    }
    menu.Show(this,new Point((int)(16*Zoom),(int)((y+36+contentTop-offset)*Zoom)));
   });y+=46;
   var sample=AnalyticsSample(data,row);
   if(tab=="laning"){
    var early=EarlyMatch(sample);
    var snapshots=early==null?new ReviewSample[0]:HeroAnalytics.Early(early,Detail(early.Id));
    y=Paragraph(g,T("EARLY GAME · 0:00–10:00","РАННЯЯ ИГРА · 0:00–10:00"),
     T("Recorded early-game samples. Lane opponents, swaps and damage directed at specific opponents are unavailable.","Сохранённые точки ранней игры. Соперники по линии, смены линий и урон по конкретным соперникам недоступны."),y,width);
    foreach(var point in snapshots)y=Paragraph(g,ScoutProfileData.Duration(point.Second)+" · #"+early.Id,
     T("Souls ","Души ")+ScoutProfileData.N(point.Souls)+T(" · Last hits "," · Добивания ")+ScoutProfileData.N(point.LastHits)+
     T(" · Denies "," · Денаи ")+ScoutProfileData.N(point.Denies)+T(" · Hero damage "," · Урон героям ")+ScoutProfileData.N(point.Damage)+
     " · K/D "+ScoutProfileData.N(point.Kills)+" / "+ScoutProfileData.N(point.Deaths),y,width);
    return y;
   }
   var personal=HeroAnalytics.Against(sample,Detail);
   y=Paragraph(g,T("PERSONAL TEAM MATCHUPS","ЛИЧНЫЕ КОМАНДНЫЕ МАТЧАПЫ"),
    T("Opposing team presence · confirmed rosters · 1–4 insufficient, 5–9 preliminary, 10+ ranked by win rate.",
      "Присутствие во вражеской команде · подтверждённые составы · 1–4 мало, 5–9 предварительно, 10+ сортируются по винрейту."),y,width);
   foreach(var item in personal.OrderByDescending(m=>m.Evidence).ThenByDescending(m=>m.Evidence==2?m.Rate:m.Matches))
    y=Paragraph(g,LocalSnapshot.HeroName(item.Hero),MatchupText(item,true),y,width);
   Button(g,T("Load global team matchups","Загрузить общие командные матчапы"),new RectangleF(16,y,width,36),()=>GlobalLookup(analyticsMode),analyticsMode!=0);y+=46;
   GlobalResult global;globalResults.TryGetValue(analyticsMode,out global);
   foreach(var item in GlobalRows(hero,global))y=Paragraph(g,LocalSnapshot.HeroName(item.Hero),MatchupText(item,false),y,width);
   return y;
  }
  string MatchupText(HeroMatchup m,bool personal){
   return m.Rate.ToString("0.#",ScoutProfileData.Culture)+"% · "+m.Wins+" W / "+m.Losses+" L · n="+m.Matches+
    (personal?" · "+ScoutProfileData.Date(m.Last)+(m.Evidence==0?T(" · Insufficient"," · Мало данных"):m.Evidence==1?T(" · Preliminary"," · Предварительно"):""):"");
  }
 }
}
