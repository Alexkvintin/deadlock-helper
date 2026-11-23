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
#if WEBVIEW2
  ProfileWebPane browserProfile;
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
    losses=row.Losses,rate=row.Rate,evidence=row.Evidence,last=row.Last>0?ScoutProfileData.Date(row.Last):""};}
  object WebMatch(ScoutMatch match){return new{id=match.Id.ToString(CultureInfo.InvariantCulture),hero=match.Hero,
    name=LocalSnapshot.HeroName(match.Hero),won=match.Won,mode=match.Mode,date=ScoutProfileData.Date(match.Start),
    duration=ScoutProfileData.Duration(match.Duration),kills=match.Kills,deaths=match.Deaths,assists=match.Assists,souls=match.Souls};}
  internal object WebSnapshot(){
   if(Service==null||ActiveProfile==null||selected==0)return null;
   var row=ActiveProfile;var data=Data(row);int hero=FocusHero(data,row);
   var profile=VisualSettings??new Settings();
   var sample=AnalyticsSample(data,row);var profileSample=HeroAnalytics.Sample(data.History);
   var main=HeroAnalytics.Sample(data.History,data.Main);
   var modeHistory=HeroAnalytics.Sample(data.History,0,analyticsMode,500);
   var recent=sample.Take(Math.Min(longestTrend,analyticsLimit)).ToArray();
   PartyInfo party;Parties.TryGetValue(row.Account,out party);
   var memo=Memory==null?null:Memory.Note(row.Account);
   var selectedMatch=data.History.FirstOrDefault(m=>m.Id==analyticsMatch);
   var modeContext=analyticsMode;
   var matchups=analyticsTab=="matchups"?HeroAnalytics.Against(sample,Detail):new HeroMatchup[0];
   GlobalResult global;globalResults.TryGetValue(modeContext,out global);
   var early=analyticsTab=="laning"?EarlyMatch(sample):null;
   var economy=analyticsTab=="heroes"?(selectedMatch??sample.FirstOrDefault(m=>{var d=Detail(m.Id);return d!=null&&d.Timeline!=null&&d.Timeline.Any(s=>s!=null&&s.Souls.HasValue);})):null;
   var economyDetail=economy==null?null:Detail(economy.Id);
   var play=analyticsTab=="playstyle"||analyticsTab==ProfileOverview?
    PlayerPlaystyle.Measure(data.History,analyticsTab==ProfileOverview?hero:analyticsHero,analyticsMode,Detail):null;
   return new{
    generation=profileGeneration,language=L.Language,tab=analyticsTab,hero=analyticsHero,focusHero=hero,mode=analyticsMode,limit=analyticsLimit,trendLimit=longestTrend,
    art=profile.VisualBackground,darkness=profile.VisualDarkness,blur=profile.VisualBlur,motion=profile.VisualMotion,
    opacity=profile.VisualOpacity,scale=profile.VisualScale,scene=profile.VisualScene,
    assets=AssetLibrary.Revision,avatar=details!=null&&File.Exists(details.Avatar(row.Account)), heroArt=ArtPath(data.Main)!=null,
    name=string.IsNullOrWhiteSpace(row.Name)?"Account "+row.Account:row.Name,rank=Rank(data.Profile.Badge),
    liveHero=row.Hero,mainHero=data.Main,mainName=LocalSnapshot.HeroName(data.Main),
    mainWins=ScoutProfileData.Rate(main),mainCount=profileSample.Count(m=>m.Hero==data.Main),mainTotal=profileSample.Length,
    tags=data.Tags.Select(t=>new{key=t.Key,label=t.Label,reason=t.Reason}).ToArray(),
    likelyParty=historical==null&&party!=null&&Options!=null&&ScoutDecorations.VisibleParty(party,Options)?party.Reason:null,
    note=memo!=null,notesAvailable=Memory!=null,canReview=OpenSavedMatch!=null,
    loading=details!=null&&details.IsLoading(row.Account)||!data.Profile.Loaded&&data.Profile.Error.Length==0&&Options!=null&&Options.Network,
    status=details==null?"":details.StatusFor(row.Account),network=Options!=null&&Options.Network,scope=sample.Length,
    updated=data.Profile.Fetched==DateTime.MinValue?null:data.Profile.Fetched.ToLocalTime().ToString("g",ScoutProfileData.Culture),
    coverage=sample.Count(m=>{var d=Detail(m.Id);return d!=null&&d.Available;}),
    heroes=data.History.GroupBy(m=>m.Hero).Where(g=>g.Key>0).OrderByDescending(g=>g.Count()).Select(g=>new{id=g.Key,name=LocalSnapshot.HeroName(g.Key)}).ToArray(),
    distribution=profileSample.GroupBy(m=>m.Hero).OrderByDescending(g=>g.Count()).Take(8).Select(g=>new{id=g.Key,name=LocalSnapshot.HeroName(g.Key),n=g.Count()}).ToArray(),
    heroRows=analyticsTab=="heroes"?modeHistory.GroupBy(m=>m.Hero).Where(g=>g.Key>0)
     .Select(g=>WebHero(g.Take(30).ToArray())).ToArray():null,
    metrics=WebMetrics(ProfileMetrics(sample)),profileMetrics=WebMetrics(ProfileMetrics(profileSample)),
    form=HeroAnalytics.RecentForm(sample,Detail).Select(WebMetrics).ToArray(),
    matches=sample.Select(WebMatch).ToArray(), selectedMatch=selectedMatch==null?null:WebMatch(selectedMatch),
    selectedMetrics=selectedMatch==null?null:WebMetrics(ProfileMetrics(new[]{selectedMatch})),
    trend=analyticsTab=="heroes"?recent.Reverse().Select(m=>{
     var d=Detail(m.Id);
     return new{date=ScoutProfileData.Date(m.Start),result=m.Won, kda=ScoutProfileData.Ratio(m),souls=m.Souls,
      damage=d!=null&&d.Available?d.Damage:null,objectives=d!=null&&d.Available?d.Objectives:null,healing=d!=null&&d.Available?d.Healing:null,deaths=m.Deaths};
    }).ToArray():null,
    economyMatch=economy==null?null:WebMatch(economy),
    economy=economyDetail==null||economyDetail.Timeline==null?null:economyDetail.Timeline.Where(s=>s!=null&&s.Souls.HasValue).Take(120).Select(s=>new{x=s.Second,y=s.Souls}).ToArray(),
    play=play==null?null:new{description=play.Description(),matches=play.Matches,metrics=play.Metrics,contributions=play.Contributions,
      tactics=analyticsTab=="playstyle"?ScoutProfileData.Tactics(sample,hero,Detail,IsAlly(row)):null},
    personal=matchups.Select(WebMatchup).ToArray(),
    global=analyticsTab=="matchups"?GlobalRows(hero,global).Select(WebMatchup).ToArray():null,
    globalLoading=global!=null&&global.Loading,globalAttempted=global!=null&&global.At!=DateTime.MinValue,
    globalDate=global==null||global.Data==null?null:global.At.ToLocalTime().ToString("g",ScoutProfileData.Culture),
    earlyMatch=early==null?null:WebMatch(early),
    early=early==null?null:HeroAnalytics.Early(early,Detail(early.Id))
   };
  }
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
   if(name=="art")return ArtPath(Data(ActiveProfile).Main);
   int id;
   return int.TryParse(name,NumberStyles.None,CultureInfo.InvariantCulture,out id)&&id>0&&id<=9999?
    AssetLibrary.Resolve(id.ToString(CultureInfo.InvariantCulture)+".png"):null;
  }
  internal void WebCommand(Dictionary<string,object> command){
   var row=ActiveProfile;
   if(selected==0||row==null||Service==null||Json.Number(command,"generation")!=profileGeneration)return;
   string action=Json.Str(command,"action");
   if(action=="back"){BackToTeams();return;}
   if(action=="native"){if(browserProfileDisable!=null)browserProfileDisable();return;}
   if(action=="note"&&Memory!=null){EditNote(row);ProfileSelectionChanged();return;}
   var data=Data(row);
   if(action=="review"){
    long id; if(long.TryParse(Json.Str(command,"match"),out id)&&data.History.Any(m=>m.Id==id)&&OpenSavedMatch!=null)OpenSavedMatch(id);
    return;
   }
   if(action=="global"&&analyticsTab=="matchups"){GlobalLookup(analyticsMode);return;}
   if(action=="scope"){
    string tab=Json.Str(command,"tab");var mode=Json.Number(command,"mode");var hero=Json.Number(command,"hero");var limit=Json.Number(command,"limit");
    if(!new[]{"overview","heroes","playstyle","matchups","laning","history"}.Contains(tab)||
     !(mode==0||mode==4||mode==1)||!(limit==10||limit==20||limit==30)||
     !(hero==0||data.History.Any(m=>m.Hero==hero)))return;
    analyticsTab=tab;analyticsMode=(int)mode.Value;analyticsHero=(int)hero.Value;analyticsLimit=(int)limit.Value;analyticsMatch=0;
    RefreshProfile();ProfileSelectionChanged();return;
   }
   if(action=="match"&&(analyticsTab=="laning"||analyticsTab=="heroes"||analyticsTab=="history")){
    long match;if(!long.TryParse(Json.Str(command,"match"),out match)||!AnalyticsSample(data,row).Any(m=>m.Id==match))return;
    analyticsMatch=match;RefreshProfile();ProfileSelectionChanged();
   }
  }
  internal Action browserProfileDisable;
  void HideLocalProfile(){
#if WEBVIEW2
   if(browserProfile!=null)browserProfile.Visible=false;
#endif
  }
  void DisposeLocalProfile(){
#if WEBVIEW2
   if(browserProfile!=null)browserProfile.Dispose();
#endif
  }
  void ProfileInputsChanged(ScoutRow row, RowData data){
   PartyInfo party;Parties.TryGetValue(row.Account,out party);
   string inputs=row.Account+":"+row.Name+":"+row.Hero+":"+data.Profile.Fetched.Ticks+":"+data.Profile.RankFetched.Ticks+":"+
    data.Profile.Loaded+":"+data.Profile.Badge+":"+data.Profile.Error+":"+AssetLibrary.Revision+":"+L.Language+":"+
    (party==null?"":party.Reason)+":"+(Memory==null?0:Memory.Revision);
   if(inputs==webInputSignature)return;
   webInputSignature=inputs;ProfileSelectionChanged();
  }
 }
}
