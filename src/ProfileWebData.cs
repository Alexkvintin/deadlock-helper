using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  internal Settings VisualSettings;
  int profileGeneration;
  string webInputSignature="";
  ReviewAssets profileItems;
  string profileItemLocale;
#if WEBVIEW2
  ProfileWebPane browserProfile;
  internal Action UseNativeProfile;
#endif
  void ProfileSelectionChanged(){
#if WEBVIEW2
   if(UiReview.Active||VisualSettings==null)return;
   if(selected==0){if(browserProfile!=null)browserProfile.Visible=false;return;}
   if(!Visible||VisualSettings.NativeProfile){if(browserProfile!=null)browserProfile.Visible=false;return;}
   if(browserProfile==null)browserProfile=new ProfileWebPane(this);
   browserProfile.Queue();
#endif
  }
  internal void ProfileAppearanceChanged(){ProfileSelectionChanged();Invalidate();}
  object WebHero(ScoutMatch[] games){
   int hero=games[0].Hero;
   var metrics=ProfileMetrics(games);
   return new{ id=hero,name=LocalSnapshot.HeroName(hero),matches=games.Length,wins=games.Count(m=>m.Won==true),
    last=ScoutProfileData.Date(games[0].Start), lastUnix=games[0].Start,
    modes=games.Select(m=>m.Mode).Distinct().OrderBy(m=>m).ToArray(),
    kills=ScoutProfileData.N(ScoutProfileData.Mean(games.Select(m=>(double?)m.Kills))),
    deaths=ScoutProfileData.N(ScoutProfileData.Mean(games.Select(m=>(double?)m.Deaths))),
    assists=ScoutProfileData.N(ScoutProfileData.Mean(games.Select(m=>(double?)m.Assists))),
    metrics=metrics.ToDictionary(m=>m.Key,m=>new{value=m.Value,formatted=MetricValue(m),n=m.Count})};
  }
  object WebMetrics(IEnumerable<HeroMetric> metrics){return metrics.Select(m=>new{key=m.Key,label=MetricLabel(m.Key),formatted=MetricValue(m),value=m.Value,n=m.Count}).ToArray();}
  object WebMatchup(HeroMatchup row){return new{id=row.Hero,name=LocalSnapshot.HeroName(row.Hero),n=row.Matches,wins=row.Wins,
    losses=row.Losses,rate=row.Rate,evidence=row.Evidence,lastUnix=row.Last,last=row.Last>0?ScoutProfileData.Date(row.Last):""};}
  object WebMatch(ScoutMatch match){var detail=Detail(match.Id);return new{id=match.Id.ToString(CultureInfo.InvariantCulture),hero=match.Hero,
    name=LocalSnapshot.HeroName(match.Hero),won=match.Won,mode=match.Mode,date=ScoutProfileData.Date(match.Start),
    duration=ScoutProfileData.Duration(match.Duration),kills=match.Kills,deaths=match.Deaths,assists=match.Assists,souls=match.Souls,rank=ScoutProfileData.RankStep(match.Badge).HasValue?Rank(match.Badge.Value):null,hasDetail=detail!=null&&detail.Available};}
  internal object WebSnapshot(){
   if(Service==null||ActiveProfile==null||selected==0)return null;
   var row=ActiveProfile;var data=Data(row);int hero=FocusHero(data,row);
   var profile=VisualSettings??new Settings();
   var sample=AnalyticsSample(data,row);var modeHistory=PeriodHistory(data);
   var profileSample=modeHistory.Take(30).ToArray();
   var main=data.Historical;var rankedSeason=Season;
   var current=RankedSeasons.Choose(seasons,RankedSeasons.Current,NowUnix);
   var namedSeason=rankedSeason??current;
   var seasonMain=ProfileHero.Leading(data.History.Where(m=>m.Mode==4&&namedSeason!=null&&namedSeason.Includes(m.Start)).ToArray());
   var recentMain=ProfileHero.Leading(profileSample);
   PartyInfo party;Parties.TryGetValue(row.Account,out party);
   var memo=Memory==null?null:Memory.Note(row.Account);
   var selectedMatch=data.History.FirstOrDefault(m=>m.Id==analyticsMatch);
   var modeContext=analyticsMode;
   int verified=0;
   var matchups=analyticsTab=="matchups"?HeroAnalytics.Against(sample,Detail,out verified):new HeroMatchup[0];
   GlobalResult global;globalResults.TryGetValue(modeContext,out global);
   var economy=analyticsTab=="heroes"?(selectedMatch??sample.FirstOrDefault(m=>{var d=Detail(m.Id);return d!=null&&d.Timeline!=null&&d.Timeline.Any(s=>s!=null&&s.Souls.HasValue);})):null;
   var economyDetail=economy==null?null:Detail(economy.Id);
   var play=analyticsTab=="playstyle"||analyticsTab==ProfileOverview?
    PlayerPlaystyle.Measure(sample,analyticsHero,0,Detail,analyticsLimit):null;
   var playDetails=analyticsTab=="playstyle"?sample.Select(m=>HeroAnalytics.Detail(m,Detail)).Where(d=>d!=null).ToArray():new ScoutMatchDetail[0];
   if(analyticsTab=="playstyle"&&(profileItems==null||profileItemLocale!=L.Language)){
    if(profileItems!=null)profileItems.Dispose();
    profileItemLocale=L.Language;
    profileItems=new ReviewAssets();profileItems.Changed+=DetailChanged;
    profileItems.Load(new long[0],Options!=null&&Options.Network&&!UiReview.Active,profileItemLocale);
   }
   var preferences=profileItems==null?new ItemPreference[0]:ProfileInsights.Items(playDetails,id=>{var item=profileItems.Get(id);return item!=null&&item.Shop;}).Take(8).ToArray();
   if(preferences.Length>0&&Options!=null&&Options.Network&&!UiReview.Active)profileItems.RequestIcons(preferences.Select(p=>p.Id));
   return new{
    generation=profileGeneration,language=L.Language,tab=analyticsTab,hero=analyticsHero,focusHero=hero,mode=analyticsMode,limit=analyticsLimit,laneLimit=laneLimit,
    season=rankedSeason==null?null:rankedSeason.Name,seasonKnown=analyticsMode==0||analyticsMode==1||rankedSeason!=null,
    art=profile.VisualBackground,darkness=profile.VisualDarkness,blur=profile.VisualBlur,motion=profile.VisualMotion,
    opacity=profile.VisualOpacity,scale=profile.VisualScale,scene=profile.VisualScene,
    assets=AssetLibrary.Revision,avatar=details!=null&&File.Exists(details.Avatar(row.Account)), heroArt=ArtPath(main.Id)!=null,
    name=string.IsNullOrWhiteSpace(row.Name)?"Account "+row.Account:row.Name,rank=Rank(data.Profile.Badge),
    liveHero=row.Hero,mainHero=main.Id,mainName=LocalSnapshot.HeroName(main.Id),
    mainWins=main.WinRate,mainCount=main.Games,mainTotal=data.History.Length,mainConfirmed=main.Main,mainTies=main.Ties,
    seasonHero=seasonMain.Id,seasonHeroName=LocalSnapshot.HeroName(seasonMain.Id),seasonGames=seasonMain.Games,seasonTies=seasonMain.Ties,
    seasonHeroPeriod=namedSeason==null?null:namedSeason.Name,
    recentHero=recentMain.Id,recentHeroName=LocalSnapshot.HeroName(recentMain.Id),recentGames=recentMain.Games,recentTies=recentMain.Ties,heroHeaderGames=profileSample.Length,
    tags=data.Tags.Select(t=>new{key=t.Key,label=t.Label,reason=t.Reason}).ToArray(),
    likelyParty=historical==null&&party!=null&&Options!=null&&ScoutDecorations.VisibleParty(party,Options)?party.Reason:null,
    note=memo!=null,notesAvailable=Memory!=null,canReview=OpenSavedMatch!=null,canReplay=OpenSavedReplay!=null,
    noteEditor=WebNotes(row),noteNotice=noteNotice,noticeRevision=noticeRevision,
    loading=details!=null&&details.IsLoading(row.Account)||!data.Profile.Loaded&&data.Profile.Error.Length==0&&Options!=null&&Options.Network,
    status=!data.Profile.Loaded&&data.Profile.Error.Length>0?"error":details==null?"":details.StatusFor(row.Account),network=Options!=null&&Options.Network,scope=sample.Length,
    verified=verified,processed=details==null?0:details.Processed(row.Account),
    updated=data.Profile.Fetched==DateTime.MinValue?null:data.Profile.Fetched.ToLocalTime().ToString("g",ScoutProfileData.Culture),
    coverage=sample.Count(m=>{var d=Detail(m.Id);return d!=null&&d.Available;}),
    heroes=data.History.GroupBy(m=>m.Hero).Where(g=>g.Key>0).OrderByDescending(g=>g.Count()).Select(g=>new{id=g.Key,name=LocalSnapshot.HeroName(g.Key)}).ToArray(),
    distribution=profileSample.GroupBy(m=>m.Hero).OrderByDescending(g=>g.Count()).Take(8).Select(g=>new{id=g.Key,name=LocalSnapshot.HeroName(g.Key),n=g.Count()}).ToArray(),
    heroRows=analyticsTab=="heroes"?modeHistory.GroupBy(m=>m.Hero).Where(g=>g.Key>0)
     .Select(g=>WebHero(g.Take(30).ToArray())).ToArray():null,
    metrics=WebMetrics(ProfileMetrics(analyticsTab=="matchups"?new ScoutMatch[0]:sample)),profileMetrics=WebMetrics(ProfileMetrics(profileSample)),
    form=analyticsTab=="matchups"?new object[0]:HeroAnalytics.RecentForm(sample,Detail).Select(WebMetrics).ToArray(),
    matches=analyticsTab=="matchups"?new object[0]:sample.Select(WebMatch).ToArray(), selectedMatch=selectedMatch==null?null:WebMatch(selectedMatch),
    moreHistory=analyticsTab=="history"&&PeriodHistory(data,analyticsHero).Length>historyLimit,
    selectedMetrics=selectedMatch==null?null:WebMetrics(ProfileMetrics(new[]{selectedMatch})),
    trend=analyticsTab=="heroes"||analyticsTab=="playstyle"?sample.Reverse().Select(m=>{
     var d=Detail(m.Id);
     bool perMinute=analyticsTab=="playstyle";bool known=d!=null&&d.Available;
     return new{id=m.Id.ToString(CultureInfo.InvariantCulture),name=LocalSnapshot.HeroName(m.Hero),date=ScoutProfileData.Date(m.Start),result=m.Won, kda=ScoutProfileData.Ratio(m),
      souls=perMinute?HeroAnalytics.PerMinute(m.Souls,m.Duration):m.Souls,
      damage=perMinute?HeroAnalytics.PerMinute(known?d.Damage:null,m.Duration):known?d.Damage:null,
      objectives=perMinute?HeroAnalytics.PerMinute(known?d.Objectives:null,m.Duration):known?d.Objectives:null,
      healing=perMinute?HeroAnalytics.PerMinute(known?d.Healing:null,m.Duration):known?d.Healing:null,deaths=m.Deaths};
    }).ToArray():null,
    economyMatch=economy==null?null:WebMatch(economy),
    economy=economyDetail==null||economyDetail.Timeline==null?null:economyDetail.Timeline.Where(s=>s!=null&&s.Souls.HasValue).Take(120).Select(s=>new{x=s.Second,y=s.Souls}).ToArray(),
    play=play==null?null:new{description=play.Description(),matches=play.Matches,metrics=play.Metrics},
    items=preferences.Select(p=>new{id=p.Id,name=profileItems.Get(p.Id).Name,games=p.Games,total=p.Total,time=(int)Math.Round(p.FirstPurchase),
     icon=File.Exists(Path.Combine(HudAdvice.IconFolder,p.Id+".png"))}).ToArray(),
    kills=ProfileInsights.Encounters(playDetails,"kill").Take(5).Select(WebEvent).ToArray(),
    deaths=ProfileInsights.Encounters(playDetails,"death").Take(5).Select(WebEvent).ToArray(),
    personal=matchups.Select(WebMatchup).ToArray(),
    global=analyticsTab=="matchups"&&analyticsHero>0?GlobalRows(hero,global).Select(WebMatchup).ToArray():null,
    globalLoading=global!=null&&global.Loading,globalAttempted=global!=null&&global.At!=DateTime.MinValue,
    globalDate=global==null||global.Data==null?null:global.At.ToLocalTime().ToString("g",ScoutProfileData.Culture),
    lanes=analyticsTab=="laning"?ProfileInsights.Laning(sample,Detail):new LaneGroup[0]
   };
  }
  object WebEvent(HeroEventCount e){return new{id=e.Hero,name=LocalSnapshot.HeroName(e.Hero),count=e.Count,percent=e.Count*100d/e.Total};}
  string ArtPath(int hero){
   if(hero<=0)return null;
   var art=AssetLibrary.Resolve(Path.Combine("local-art","hero-"+hero+".png"));
   if(File.Exists(art))return art;
   art=details==null?null:details.Art(hero);return art!=null&&File.Exists(art)?art:null;
  }
  internal string WebImage(string name){
   if(ActiveProfile==null||selected==0||name==null)return null;
   if(name=="avatar")return details==null?null:details.Avatar(selected);
   if(name=="city")return VisualSettings!=null&&VisualSettings.VisualScene==2?null:AssetLibrary.Resolve(
    Path.Combine("local-art",(VisualSettings!=null&&VisualSettings.VisualScene==1?"location":"background")+".png"));
   if(name=="art")return ArtPath(Data(ActiveProfile).Historical.Id);
   uint item;
   if(name.StartsWith("item-",StringComparison.Ordinal)&&uint.TryParse(name.Substring(5),NumberStyles.None,CultureInfo.InvariantCulture,out item)&&item>0&&
    profileItems!=null&&profileItems.Get(item)!=null)return Path.Combine(HudAdvice.IconFolder,item+".png");
   int id;
   return int.TryParse(name,NumberStyles.None,CultureInfo.InvariantCulture,out id)&&id>0&&id<=9999?
    AssetLibrary.Resolve(id.ToString(CultureInfo.InvariantCulture)+".png"):null;
  }
  internal void WebCommand(Dictionary<string,object> command){
   var row=ActiveProfile;
   if(selected==0||row==null||Service==null||Json.Number(command,"generation")!=profileGeneration)return;
   string action=Json.Str(command,"action");
   if(HandleNoteCommand(action,command,row))return;
   if(action=="back"){BackToTeams();return;}
#if WEBVIEW2
   if(action=="native"){if(UseNativeProfile!=null)UseNativeProfile();return;}
#endif
   var data=Data(row);
   if(action=="review"||action=="replay"){
    var open=action=="review"?OpenSavedMatch:OpenSavedReplay;
    long id; if(long.TryParse(Json.Str(command,"match"),out id)&&data.History.Any(m=>m.Id==id)&&open!=null)open(id);
    return;
   }
   if(action=="global"&&analyticsTab=="matchups"){GlobalLookup(analyticsMode);return;}
   if(action=="retryDetails"){
    if(Options!=null&&Options.Network){
     if(!data.Profile.Loaded&&data.Profile.Error.Length>0)Service.Enqueue(new[]{row.Account});
     if(details!=null&&details.StatusFor(selected)=="cooldown"){detailSignature="";RefreshProfile();}
    }
    return;
   }
   if(action=="more"&&analyticsTab=="history"){
    historyLimit=Math.Min(historyLimit+30,Math.Max(30,PeriodHistory(data,analyticsHero).Length));ProfileSelectionChanged();return;
   }
   if(action=="lane"&&analyticsTab=="laning"){
    var limit=Json.Number(command,"limit");
    if(limit==10||limit==50){laneLimit=(int)limit.Value;RefreshProfile();ProfileSelectionChanged();}
    return;
   }
   if(action=="scope"){
    string tab=Json.Str(command,"tab");var mode=Json.Number(command,"mode");var hero=Json.Number(command,"hero");var limit=Json.Number(command,"limit");
    if(!new[]{"overview","heroes","playstyle","matchups","laning","history"}.Contains(tab)||
     !(mode==0||mode==4||mode==5||mode==1)||!(limit==10||limit==20||limit==30||limit==50)||
     !(hero==0||data.History.Any(m=>m.Hero==hero)))return;
    bool changed=analyticsMode!=mode||analyticsHero!=hero;
    analyticsTab=tab;analyticsMode=(int)mode.Value;analyticsHero=(int)hero.Value;analyticsLimit=(int)limit.Value;analyticsMatch=0;
    if(changed)historyLimit=30;
    RefreshProfile();ProfileSelectionChanged();return;
   }
   if(action=="match"&&(analyticsTab=="laning"||analyticsTab=="heroes"||analyticsTab=="history")){
    long match;if(!long.TryParse(Json.Str(command,"match"),out match)||!AnalyticsSample(data,row).Any(m=>m.Id==match))return;
    analyticsMatch=match;RefreshProfile();ProfileSelectionChanged();
   }
  }
  void HideLocalProfile(){
#if WEBVIEW2
   if(browserProfile!=null)browserProfile.Visible=false;
#endif
  }
  void DisposeLocalProfile(){
   if(profileItems!=null)profileItems.Dispose();
#if WEBVIEW2
   if(browserProfile!=null)browserProfile.Dispose();
#endif
  }
  void ProfileInputsChanged(ScoutRow row, RowData data){
   PartyInfo party;Parties.TryGetValue(row.Account,out party);
   string inputs=row.Account+":"+row.Name+":"+row.Hero+":"+data.Profile.Fetched.Ticks+":"+data.Profile.RankFetched.Ticks+":"+
    data.Profile.Loaded+":"+data.Profile.Badge+":"+data.Profile.Error+":"+AssetLibrary.Revision+":"+L.Language+":"+ItemPresentation.Revision+":"+
    (party==null?"":party.Reason)+":"+(Memory==null?0:Memory.Revision);
   if(inputs==webInputSignature)return;
   webInputSignature=inputs;ProfileSelectionChanged();
  }
 }
}
