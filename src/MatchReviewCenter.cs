using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public sealed class MatchReviewCenter:Panel {
  internal static string T(string en,string ru){return L.Choose(en,ru);}
  readonly Settings settings;
  readonly Action<Player> openProfile,openNote;
  public event Action<Player> RecordedDetails;
  readonly ReviewMetadataStore store;
  readonly FlowLayoutPanel navigation,actions;
  readonly Panel host=new Panel{Dock=DockStyle.Fill,BackColor=WorkspaceSkin.Background};
  readonly Label header,source;
  readonly MatchReviewBoard board;
  readonly ReviewReplayPane replay;
  readonly ReviewAssets catalogue=new ReviewAssets();
  MatchSummary summary;
  ImpactRow[] ranked;
  MatchIntelligence data;
  ReviewPositions replayData;
  ReviewCorridorObservation[] corridorEvidence;
  CancellationTokenSource corridorRequest;
  CancellationTokenSource request;
  string route="summary";
  Player primary,secondary;
  bool compact,descending=true,loaded,replayFetchAttempted;
  int sortColumn=3,graphMetric,comparisonMetric=5;
  public string Route{get{return route;}}
  public bool Compact{get{return compact;}}
  public Player SelectedPlayer{get{return primary;}}
  public Player ComparedPlayer{get{return secondary;}}
  public MatchIntelligence Recorded{get{return data;}}
  public ReviewPositions Positions{get{return replayData;}}
  ReviewDashboard legacy;
  Control visible;
  readonly Dictionary<string,Button> routeButtons=new Dictionary<string,Button>();
  readonly Dictionary<string,int> scrollPositions=new Dictionary<string,int>();
  bool layingOut;
  public MatchReviewCenter(MatchSummary summary,Settings options,Action<Player> openProfile,Action<Player> openNote,ReviewMetadataStore store=null){
   settings=options;this.openProfile=openProfile;this.openNote=openNote;
   this.store=store??new ReviewMetadataStore(SettingsManager.Folder);
   Dock=DockStyle.Fill;BackColor=WorkspaceSkin.Background;ForeColor=WorkspaceSkin.Text;
   var hero=new Panel{Dock=DockStyle.Top,Height=70,Padding=new Padding(16,4,16,5),BackColor=WorkspaceSkin.Solid};
   source=new Label{Dock=DockStyle.Bottom,Height=20,ForeColor=WorkspaceSkin.Muted,AutoEllipsis=true};
   header=new Label{Dock=DockStyle.Fill,Font=new Font("Palatino Linotype",20,FontStyle.Bold),TextAlign=ContentAlignment.MiddleLeft,AutoEllipsis=true};
   hero.Controls.Add(header);hero.Controls.Add(source);
   navigation=Bar();actions=Bar();
   board=new MatchReviewBoard(options,catalogue);board.Chosen+=OpenPlayer;board.Compare+=SelectComparison;board.Sort+=Sort;
   board.ReplayAt+=(p,entry)=>{if(!summary.Players.Contains(p))return;primary=p;ShowRoute("replay");replay.OpenAt(p,entry.Second,entry);LoadReplayMetadataIfNeeded();};
   replay=new ReviewReplayPane(options,catalogue);replay.PlayerSelected+=p=>{primary=p;if(secondary==primary)secondary=null;};replay.OpenDetails+=OpenPlayer;
   if(openProfile!=null)replay.OpenProfile+=openProfile;
   Controls.Add(host);Controls.Add(actions);Controls.Add(navigation);Controls.Add(hero);
   catalogue.Changed+=CatalogueChanged;
   HeroArtResolver.Changed+=HeroArtChanged;
   UpdateMatch(summary);
   catalogue.Load(new long[0],settings!=null&&settings.Scout.Network,L.Language);
  }
  static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(13,2,13,3),BackColor=WorkspaceSkin.Solid};}
  static Button Button(FlowLayoutPanel bar,string text,Action click,bool active=false){
   var b=new Button{Text=text,AutoSize=true,UseMnemonic=false,Margin=new Padding(3,2,3,2),Padding=new Padding(6,0,6,0)};
   WorkspaceSkin.ButtonStyle(b,active);b.Height=32;b.Click+=(s,e)=>click();bar.Controls.Add(b);return b;
  }
  static void Clear(FlowLayoutPanel bar){while(bar.Controls.Count>0)bar.Controls[0].Dispose();}
  protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(!loaded)LoadData(route=="replay"&&settings!=null&&settings.Scout.Network);}
  public void UpdateMatch(MatchSummary next){
   var same=summary!=null&&next.MatchId==summary.MatchId;
   var old=primary;var other=secondary;
   summary=next;ranked=next.Rank();
   if(!same)HeroArtResolver.Request(next.Players.Select(p=>p.Hero),settings!=null&&settings.Scout.Network);
   if(!same){Cancel();CancelCorridors();loaded=false;replayFetchAttempted=false;data=null;replayData=null;corridorEvidence=null;route="summary";scrollPositions.Clear();board.Offset=0;}
   primary=same?Find(old):null;secondary=same?Find(other):null;
   primary=primary??next.Players.FirstOrDefault(p=>p.Local||p.AccountId>0&&p.AccountId==next.OwnerAccount)??ranked.Select(r=>r.Player).FirstOrDefault();
   var prior=legacy;legacy=null;
   string title=summary.WinningTeam.HasValue?Patrons.Name(summary.WinningTeam.Value)+" · "+T("Victory","Победа"):T("Match Review","Разбор матча");
   header.Text=title;
   SetSource();
   ShowRoute(route);
   if(prior!=null&&legacy!=null&&same)legacy.KeepSelection(prior);
   if(prior!=null)prior.Dispose();
   if(!same&&IsHandleCreated)LoadData(false);
  }
  Player Find(Player p){return p==null?null:summary.Players.FirstOrDefault(x=>x.Team==p.Team&&x.Slot==p.Slot&&x.Hero==p.Hero&&x.AccountId==p.AccountId);}
  void SetSource(string status=null){
   int complete=summary.Players.Count(p=>p.Kills.HasValue&&p.Deaths.HasValue&&p.Assists.HasValue&&p.Damage.HasValue&&p.ObjectDamage.HasValue&&p.Healing.HasValue&&p.Souls.HasValue);
   source.Text="#"+summary.MatchId+"  ·  "+(summary.Mode==4?T("Ranked","Рейтинг"):summary.Mode==1?T("Unranked","Обычный"):T("Recorded match","Записанный матч"))+
    "  ·  "+ScoutProfileData.Duration((int?)summary.DurationSeconds)+"  ·  "+complete+"/"+summary.Players.Length+T(" complete stat lines"," полных строк статистики")+
    "  ·  "+(summary.Source=="local-capture"?T("Local capture","Локальная запись"):summary.Source=="archive-merged"?T("Local and public data","Локальные и публичные данные"):T("Public metadata","Публичные метаданные"))+
    (status==null?"":"  ·  "+status);
  }
  public void OpenPlayer(Player player){
   if(!summary.Players.Contains(player))return;
   primary=player;if(secondary==primary)secondary=null;
   ShowRoute("player");
  }
  public void SelectComparison(Player player){
   if(!summary.Players.Contains(player)||player==primary)return;
   secondary=secondary==player?null:player;RefreshActions();
   if(route!="replay")SyncBoard();
  }
  public void OpenReplay(){ShowRoute("replay");LoadReplayMetadataIfNeeded();}
  public void OpenReplay(Player player,int? second=null){
   if(!summary.Players.Contains(player))return;
   primary=player;if(secondary==primary)secondary=null;
   ShowRoute("replay");replay.OpenAt(player,second);LoadReplayMetadataIfNeeded();
  }
  void LoadReplayMetadataIfNeeded(){if(IsHandleCreated&&request==null&&!replayFetchAttempted&&replayData==null&&settings!=null&&settings.Scout.Network){replayFetchAttempted=true;LoadData(true);}}
  public void SetCompact(bool value){compact=value;RefreshActions();SyncBoard();}
  void Sort(int column){
   if(sortColumn==column)descending=!descending;else{sortColumn=column;descending=column!=0&&column!=1;}
   SyncBoard();
  }
  public void ShowRoute(string tab){
   if(!new[]{"summary","player","mvp","lanes","graphs","replay","compare"}.Contains(tab))return;
   bool switched=route!=tab;
   if(visible==board&&switched)scrollPositions[route]=board.Offset;
   route=tab;
   RefreshNavigation();RefreshActions();
   if(route!="lanes")CancelCorridors();
   if(route=="replay"){
    replay.SetMatch(summary,data,replayData,primary);
    ShowContent(replay);
    LoadReplayMetadataIfNeeded();
   }else if(route=="compare"){
    if(legacy==null){
     legacy=new ReviewDashboard(summary){VisualSettings=settings,Metric=comparisonMetric};
     legacy.PlayerSelected+=OpenPlayer;
    }
    legacy.SelectPlayers(primary,secondary);
    if(legacy.Parent!=visible||visible==null)ShowContent(new ReviewScroll(legacy));
   }else{
    SyncBoard();ShowContent(board);
    int offset;if(switched)board.Offset=scrollPositions.TryGetValue(route,out offset)?offset:0;
    if(route=="lanes")LoadCorridors();
   }
  }
  void ShowContent(Control next){
   if(ReferenceEquals(visible,next))return;
   if(visible!=null){
    var old=visible;
    host.Controls.Remove(old);
    if(old!=board&&old!=replay){
     var dashboard=old.Controls.OfType<ReviewDashboard>().FirstOrDefault();
     if(dashboard!=null)old.Controls.Remove(dashboard);
     old.Dispose();
    }
   }
   visible=next;next.Dock=DockStyle.Fill;host.Controls.Add(next);
  }
  void RefreshNavigation(){
   NavigationButton("summary",T("Match Summary","Итоги матча"));
   NavigationButton("player",T("Player Stats","Статистика игрока"));
   NavigationButton("mvp","MVP");
   NavigationButton("lanes",T("Lanes","Линии"));
   NavigationButton("graphs",T("Graphs","Графики"));
   NavigationButton("replay",T("2D Replay","2D-повтор"));
   NavigationButton("compare",T("Compare","Сравнение"));
  }
  void NavigationButton(string key,string label){
   Button button;
   if(!routeButtons.TryGetValue(key,out button))routeButtons[key]=button=Button(navigation,label,()=>ShowRoute(key));
   else if(button.Text!=label)button.Text=label;
   button.BackColor=route==key?WorkspaceSkin.Teal:WorkspaceSkin.Elevated;
   button.ForeColor=route==key?WorkspaceSkin.Background:WorkspaceSkin.Text;
  }
  internal void Localize(){
   header.Text=summary.WinningTeam.HasValue?Patrons.Name(summary.WinningTeam.Value)+" · "+T("Victory","Победа"):T("Match Review","Разбор матча");
   SetSource();RefreshNavigation();RefreshActions();replay.Localize();SyncBoard();
  }
  void RefreshActions(){
   if(layingOut)return;layingOut=true;actions.SuspendLayout();
   try{
    Clear(actions);
    if(route=="summary"){
     Button(actions,T("Normal","Обычный"),()=>SetCompact(false),!compact);
     Button(actions,T("Compact","Компактный"),()=>SetCompact(true),compact);
    }
    if((route=="player"||route=="graphs"||route=="replay")&&primary!=null){
     if(route!="replay")Picker(primary,false);
     if(route=="graphs"){
      if(summary.Players.Length>1)Picker(secondary,true);
      var metrics=new ArchiveFilter{Width=153,AccessibleName=T("Graph metric","Показатель графика")};
      metrics.Fill(graphMetric,new[]{T("All graphs","Все графики"),T("Economy","Экономика"),T("Damage","Урон"),
       T("Structures","Строения"),T("Ally healing","Лечение союзников"),T("Kills","Убийства"),T("Deaths","Смерти"),
       T("Team difference","Разница команд"),T("Team totals","Командные итоги")});
      metrics.SelectedIndexChanged+=(s,e)=>{graphMetric=metrics.SelectedIndex;board.GraphMetric=graphMetric;};
      actions.Controls.Add(metrics);
     }
     if(route!="replay"&&primary.AccountId>0&&openProfile!=null)Button(actions,T("Open profile","Открыть профиль"),()=>openProfile(primary));
     if(primary.AccountId>0&&openNote!=null&&route=="player")Button(actions,T("Personal note","Личная заметка"),()=>openNote(primary));
     if(route=="player"&&RecordedDetails!=null)Button(actions,T("Item and event history","История предметов и событий"),()=>RecordedDetails(primary));
     if(route=="player")Button(actions,T("First event in replay","Первое событие в повторе"),()=>OpenReplay(primary));
    }
    if(route=="compare"){
     Button(actions,T("Player comparison","Сравнить игроков"),()=>{comparisonMetric=5;if(legacy!=null)legacy.Metric=5;RefreshActions();},comparisonMetric==5);
     Button(actions,T("Team breakdown","Сравнить команды"),()=>{comparisonMetric=6;if(legacy!=null)legacy.Metric=6;RefreshActions();},comparisonMetric==6);
    }
    if(data==null||route=="player"&&(!data.VerifiedDamageMatrix||!data.VerifiedNamedDamageSources)||route=="replay"&&replayData==null||route=="graphs"&&!data.Players.Any(p=>p.Detail.Timeline.Length>0)){
     var b=Button(actions,request!=null?T("Loading recorded data…","Загрузка записей…"):T("Load recorded data","Загрузить записи"),()=>LoadData(true));
     b.Enabled=request==null&&(settings==null||settings.Scout.Network);
    }
   }finally{actions.Visible=actions.Controls.Count>0;actions.ResumeLayout(true);layingOut=false;}
  }
  void Picker(Player selected,bool second){
   var drop=new ArchiveFilter{Width=205};
   drop.AccessibleName=second?T("Player to compare","Соперник для сравнения"):T("Selected player","Выбранный игрок");
   var choices=summary.Players.Where(p=>!second||p!=primary).ToArray();
   var labels=choices.Select(PlayerCaption).ToList();
   if(second)labels.Insert(0,T("One player","Один игрок"));
   drop.Fill(Array.IndexOf(choices,selected)+(second?1:0),labels.ToArray());
   drop.SelectedIndexChanged+=(s,e)=>{
    int index=drop.SelectedIndex-(second?1:0);
    if(second){secondary=index>=0?choices[index]:null;}
    else if(index>=0){primary=choices[index];if(secondary==primary)secondary=null;}
    RefreshActions();SyncBoard();
   };
   actions.Controls.Add(drop);
  }
  internal static string PlayerCaption(Player p){return string.IsNullOrWhiteSpace(p.Name)?p.HeroName:p.Name+" · "+p.HeroName;}
  void RequestAbilityIcons(){if(route=="player"&&data!=null)catalogue.RequestIcons(catalogue.DamageAbilities(data.Player(primary),data).Select(a=>a.Id));}
  void SyncBoard(){board.Bind(summary,ranked,data,primary,secondary,route,compact,sortColumn,descending,corridorEvidence);RequestAbilityIcons();}
  void CancelCorridors(){var old=corridorRequest;corridorRequest=null;if(old!=null)old.Cancel();}
  async void LoadCorridors(){
   if(!IsHandleCreated||!Visible||data==null||replayData==null||corridorRequest!=null||corridorEvidence!=null)return;
   var job=new CancellationTokenSource();corridorRequest=job;var token=job.Token;
   long id=data.Match;int build=data.ClientBuild;var tracks=replayData;bool online=settings!=null&&settings.Scout.Network;
   try{
    var observations=await Task.Run(()=>{
     using(var map=ReviewMapResource.Load(id,build,online,token)){
      token.ThrowIfCancellationRequested();
      return map==null?null:ReviewCorridors.Observe(tracks,map.Lanes);
     }
    },token);
    if(corridorRequest==job&&!IsDisposed&&observations!=null){corridorEvidence=observations;SyncBoard();}
   }catch(OperationCanceledException){}catch(Exception){}
   finally{if(corridorRequest==job)corridorRequest=null;job.Dispose();}
  }
  void Cancel(){var old=request;request=null;if(old!=null)old.Cancel();}
  async void LoadData(bool fetch){
   long id;if(request!=null||!long.TryParse(summary.MatchId,out id)||id<=0)return;
   var job=new CancellationTokenSource();request=job;var token=job.Token;
   bool online=fetch&&(settings==null||settings.Scout.Network),refresh=fetch&&data!=null;
   if(fetch){SetSource(T("Loading…","Загрузка…"));RefreshActions();}
   string status=null;
   try{
    var result=await Task.Run(()=>{
     var record=store.Load(id,online,token,refresh);
     token.ThrowIfCancellationRequested();
     return Tuple.Create(record,store.Positions(id));
    },token);
    if(request!=job||IsDisposed)return;
    data=result.Item1??data;replayData=result.Item2??replayData;
    if(fetch&&data!=null)catalogue.RequestIcons(data.Players.SelectMany(p=>p.AbilityIds.Concat(
     p.Detail.Purchases.Select(i=>i.Item))).Distinct(),true);
    loaded=true;
    if(data==null&&fetch)status=T("Recorded data unavailable","Записи недоступны");
   }catch(OperationCanceledException){}
   catch(ArchiveTransport.CooldownException){status=T("Public source rate limit","Лимит публичного источника");}
   catch(Exception){status=T("Public source unavailable","Публичный источник недоступен");}
   finally{
    if(request==job){
     request=null;job.Dispose();
     if(!IsDisposed){
      SetSource(status);RefreshActions();
      if(route=="replay"){replay.SetMatch(summary,data,replayData,primary);if(!fetch)LoadReplayMetadataIfNeeded();}else SyncBoard();
      if(route=="lanes")LoadCorridors();
     }
    }else job.Dispose();
   }
  }
  void CatalogueChanged(){
   if(IsDisposed||!IsHandleCreated)return;
   try{BeginInvoke((Action)(()=>{if(!IsDisposed){board.RefreshCatalogue();replay.RefreshCatalogue();RequestAbilityIcons();}}));}catch(InvalidOperationException){}
  }
  void HeroArtChanged(){if(IsDisposed||!IsHandleCreated)return;try{BeginInvoke((Action)(()=>{if(IsDisposed)return;board.RefreshCatalogue();replay.Invalidate(true);if(legacy!=null)legacy.Invalidate();}));}catch(InvalidOperationException){}}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible)CancelCorridors();else if(route=="lanes")LoadCorridors();}
  bool disposingReview;
  protected override void Dispose(bool disposing){
   if(disposing&&!disposingReview){disposingReview=true;HeroArtResolver.Changed-=HeroArtChanged;Cancel();CancelCorridors();catalogue.Dispose();if(board.Parent==null)board.Dispose();if(replay.Parent==null)replay.Dispose();if(legacy!=null&&legacy.Parent==null)legacy.Dispose();}
   base.Dispose(disposing);
  }
 }
}
