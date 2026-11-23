using System;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
namespace DeadlockOverlay {
 public sealed class ScoutController:IDisposable {
  [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle,int command);
  readonly PartyMarkers markers=new PartyMarkers(System.IO.Path.Combine(SettingsManager.Folder,"scout-cache","party-markers.json"));readonly Settings settings;readonly SettingsWindow window;readonly ScoutService service;readonly Timer timer=new Timer{Interval=1000};readonly long localAccount;
  readonly LiveRoster identities=new LiveRoster();
  int rosterRevision=-1;
  string partyKey="",tagKey="";Dictionary<long,PartyInfo> cachedParties=new Dictionary<long,PartyInfo>();Dictionary<long,ScoutDecoration> cachedDecorations=new Dictionary<long,ScoutDecoration>();
  ScoutRow[] roster=new ScoutRow[0];string session="",phase="";bool ended;string opened="",openedMonitor="";int revision=-1;string decorationKey="",visualKey="",rawSession="";long rawSequence=-1;DateTime received,nextStateRead;Dictionary<string,object> pending;
  public static int SecondaryMonitor(Rectangle game,Rectangle[] monitors,string[] names,string preferred){if(game.IsEmpty||monitors.Length<2)return -1;int gameIndex=Enumerable.Range(0,monitors.Length).OrderByDescending(i=>{var r=Rectangle.Intersect(game,monitors[i]);return (long)r.Width*r.Height;}).First();for(int i=0;i<monitors.Length;i++)if(i!=gameIndex&&names[i]==preferred)return i;for(int i=0;i<monitors.Length;i++)if(i!=gameIndex)return i;return -1;}
  public ScoutController(Settings s,SettingsWindow w,long localAccount=0){settings=s;window=w;this.localAccount=localAccount;service=new ScoutService(System.IO.Path.Combine(SettingsManager.Folder,"scout-cache"));window.Scout.Service=service;window.Scout.Options=s.Scout;timer.Tick+=(a,e)=>Tick();timer.Start();}
  public void Observe(Dictionary<string,object> raw){if(LiveRoster.NewerPacket(pending,raw))pending=raw;else LiveDiagnostics.Rejected("scout");}
  public void ObserveState(MatchState state){if(DateTime.UtcNow<nextStateRead)return;nextStateRead=DateTime.UtcNow.AddSeconds(1);if(!state.Demo&&settings.Scout.Network){AssetLibrary.EnsureHeroes(state.KnownRoster.Select(p=>p.Hero));AssetLibrary.EnsureTeamIcons();}if((DateTime.UtcNow-received).TotalSeconds<4||state.Demo)return;if(LocalSnapshot.Ended(state.Phase)){ended=true;phase=L.Choose("Match ended","Матч завершён");return;}if(!state.Healthy||!state.Connected(DateTime.UtcNow))return;var local=state.KnownRoster.Where(p=>p.Local).ToArray();window.Scout.UserTeam=local.Length==1?(int?)local[0].Team:null;if(state.MatchId.Length>0)SetRoster(state.MatchId,state.KnownRoster,state.Phase);}
  void SetRoster(string key,Player[] rows,string state){
   if(key.Length==0)return;
   if(key!=session){
    ScoutDecorations.Publish(new Dictionary<long,ScoutDecoration>());service.SetEnabled(false);
    if(session=="pending:"+rawSession&&opened==session)opened=key;
    session=key;ended=false;
   }
   identities.Update(key,rows);
   if(rosterRevision!=identities.Revision){
    rosterRevision=identities.Revision;
    roster=identities.Rows.Where(p=>p.AccountId>0).Select(p=>new ScoutRow{Account=p.AccountId,Hero=p.Hero,Team=p.Team,Slot=p.Slot,Name=p.Name}).Take(12).ToArray();
   }
   phase=state=="GameInProgress"?L.Choose("In match","В матче"):LocalSnapshot.Ended(state)?L.Choose("Match ended","Матч завершён"):L.Choose("Roster available · ","Состав доступен · ")+state;
   ended=LocalSnapshot.Ended(state);
  }
  void Tick(){
   var o=settings.Scout;
   if(window.Archive!=null)window.Archive.RefreshArtwork();
   if(!o.Enabled){
    long manual=window.Scout.HistoricalAccount;
    service.SetEnabled(o.Network&&manual>0);
    if(manual>0){if(o.Network)service.Enqueue(new[]{manual});else service.WarmLocal(new[]{manual});}
    window.Scout.Options=o;window.Scout.RefreshProfile();window.Scout.Phase=L.Choose("Scout disabled","Scout отключён");
    ScoutDecorations.Publish(new Dictionary<long,ScoutDecoration>());window.Scout.Invalidate();return;
   }
   if(pending!=null){var raw=pending;pending=null;string incomingSession=Json.Str(raw,"session");var seq=Json.Number(raw,"sequence");bool stale=seq.HasValue&&incomingSession==rawSession&&seq<=rawSequence;if(!stale){if(incomingSession!=rawSession){rawSession=incomingSession;rawSequence=-1;}if(seq.HasValue)rawSequence=seq.Value;received=DateTime.UtcNow;var kind=Json.Str(raw,"kind");if(kind=="snapshot"){var localRaw=(Json.Get(raw,"players") as object[]??new object[0]).Select(Json.Obj).Where(p=>Json.Bool(p,"is_local")||Json.Flag(raw,"spectator")==false&&localAccount>0&&PlayerInsightEngine.AccountId(Json.Str(p,"steam_id"))==localAccount).ToArray();window.Scout.UserTeam=localRaw.Length==1?(int?)Json.Number(localRaw[0],"team"):null;
     var rows=(Json.Get(raw,"players") as object[]??new object[0]).Select(Json.Obj).Select(p=>new Player{SteamId=Json.Str(p,"steam_id"),Team=(int)(Json.Number(p,"team")??0),Hero=HeroCatalog.ParseId(Json.Number(p,"hero_id")),HeroSource="local",HeroObserved=received,Slot=(int)(Json.Number(p,"slot")??0),Name=Json.Str(p,"name"),Updated=received,Local=Json.Bool(p,"is_local"),Lane=MatchState.LaneNumber(p,"lane"),OriginalLane=MatchState.LaneNumber(p,"original_lane"),ConfirmedLane=MatchState.LaneNumber(p,"confirmed_lane")}).Where(p=>p.AccountId>0&&(p.Team==2||p.Team==3)).ToArray();
     string key=Json.Number(raw,"match_id")>0?Json.Str(raw,"match_id"):"pending:"+incomingSession;SetRoster(key,rows,Json.Str(raw,"phase"));if(LocalSnapshot.Ended(Json.Str(raw,"phase")))ended=true;
    }else if(kind=="idle"){ended=true;phase=L.Choose("Waiting for roster / last session","Ожидание состава / предыдущий сеанс");}else phase=L.Choose("Local source unavailable","Локальный источник недоступен");}}
   long historical=window.Scout.HistoricalAccount;
   service.SetEnabled(o.Network&&(!ended||historical>0));if(!ended)service.Enqueue(roster.Select(r=>r.Account));
   if(historical>0)service.Enqueue(new[]{historical});
   if(!o.Network||ended&&historical==0)service.WarmLocal(new[]{historical}.Concat(roster.Select(r=>r.Account)));
   var now=DateTime.UtcNow;
   string partiesKey=session+":"+service.Revision+":"+L.Language+":"+string.Join(",",roster.OrderBy(r=>r.Account).Select(r=>{var p=service.Get(r.Account);return r.Account+"/"+r.Team+"/"+(now-p.Fetched<=TimeSpan.FromMinutes(30))+"/"+(now-p.MatesFetched<=TimeSpan.FromMinutes(30));}));
   string tagsKey=o.Sample+":"+o.SmurfPercent+":"+o.Leaves+":"+o.DisabledTags+":"+partiesKey;
   string decorKey=tagsKey+":"+string.Join(",",roster.Select(r=>r.Account+"/"+r.Team+"/"+r.Hero));
   if(decorKey!=decorationKey){decorationKey=decorKey;if(partiesKey!=partyKey){partyKey=partiesKey;cachedParties=PartyDetectionService.Analyze(roster,service.Get,new CurrentPartyEvidence[0],0,DateTime.UtcNow);markers.Assign(session,cachedParties);}var decorations=new Dictionary<long,ScoutDecoration>();foreach(var row in roster){ScoutDecoration previous;if(tagsKey==tagKey&&cachedDecorations.TryGetValue(row.Account,out previous)&&previous.Hero==row.Hero){decorations[row.Account]=previous;continue;}var p=service.Get(row.Account);decorations[row.Account]=new ScoutDecoration{Hero=row.Hero,Tags=PlayerInsightEngine.Ordered(PlayerInsightEngine.Analyze(p,row.Hero,o)).Take(3).ToArray(),Badge=p.Badge,RankPath=service.RankImage(p.Badge),RankFetched=p.RankFetched,Party=cachedParties[row.Account]};}tagKey=tagsKey;cachedDecorations=decorations;ScoutDecorations.Publish(decorations);window.Scout.Parties=cachedParties;}
   if(o.Network&&roster.Length>0){AssetLibrary.EnsureHeroes(roster.Select(r=>r.Hero));AssetLibrary.EnsureTeamIcons();}window.Scout.Rows=roster;window.Scout.Options=o;window.Scout.Phase=phase+(o.Network?"":L.Choose(" · offline"," · без сети"));
   long currentMatch;long.TryParse(session,out currentMatch);window.Scout.CurrentMatch=currentMatch;
   window.Scout.RefreshProfile();
   string paintKey=decorKey+":"+phase+":"+window.Scout.UserTeam+":"+AssetLibrary.Revision+":"+o.Network+":"+o.ShowParty+":"+o.ShowLikelyParty+":"+o.PartyIntensity+":"+o.HighlightNotes+":"+o.HighlightMain+":"+o.HighlightTags+":"+o.HighlightParty+":"+o.HighlightNew+":"+(window.Scout.Memory==null?0:window.Scout.Memory.Revision)+":"+(DateTime.UtcNow.Ticks/TimeSpan.TicksPerMinute)+":"+string.Join(",",roster.Select(r=>r.Slot+"/"+r.Name));
   if(paintKey!=visualKey||revision!=service.Revision){visualKey=paintKey;revision=service.Revision;window.Scout.Invalidate();}
   if(UiReview.Active)return;
   if(window.Visible&&(window.SelectedPage>=8||window.Scout.HistoricalAccount>0))return;
   var screens=Screen.AllScreens;if(openedMonitor.Length>0&&!screens.Any(s=>s.DeviceName==openedMonitor)){window.Hide();openedMonitor="";opened="";}if(screens.Length<2||!o.AutoOpen)return;var game=Native.OverlayGameBounds();if(game.IsEmpty)return;int targetIndex=SecondaryMonitor(game,screens.Select(s=>s.Bounds).ToArray(),screens.Select(s=>s.DeviceName).ToArray(),o.Monitor);var target=targetIndex<0?null:screens[targetIndex];
   if(o.AutoOpen&&!ended&&roster.Length>0&&opened!=session&&target!=null){var previousFocus=Native.GetForegroundWindow();opened=session;openedMonitor=target.DeviceName;window.SelectPage(6);var a=target.WorkingArea;window.StartPosition=FormStartPosition.Manual;window.Bounds=new Rectangle(a.Left+12,a.Top+12,Math.Min(Math.Max(window.Width,(int)(1320*window.DeviceDpi/96f)),a.Width-24),Math.Min(Math.Max(window.Height,(int)(1020*window.DeviceDpi/96f)),a.Height-24));if(!window.Visible)window.Show();ShowWindow(window.Handle,4);Native.SetWindowPos(window.Handle,IntPtr.Zero,window.Left,window.Top,window.Width,window.Height,0x10|0x4|0x40);Log.Write("Scout auto-display: target="+target.DeviceName+" game="+game+" focusUnchanged="+(previousFocus==Native.GetForegroundWindow()));}
  }
  public void Dispose(){ScoutDecorations.Publish(new Dictionary<long,ScoutDecoration>());timer.Stop();timer.Dispose();service.Dispose();}
 }
}
