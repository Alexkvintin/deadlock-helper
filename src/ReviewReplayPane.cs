using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ReviewReplayPane:Panel {
  static string T(string en,string ru){return L.Choose(en,ru);}
  readonly Settings settings;
  readonly ReviewAssets assets;
  readonly ReplaySurface map;
  readonly ReplayTimeline slider;
  readonly ReplayJournal journal;
  readonly ReplayPlayerCard card;
  readonly Panel side=new Panel{Dock=DockStyle.Right,BackColor=WorkspaceSkin.Solid};
  readonly Label clock,coverage;
  readonly Button play,previous,next,details,profile,follow,trails,reset;
  readonly ArchiveFilter speed=new ArchiveFilter{Width=65},scope=new ArchiveFilter{Width=145},filter=new ArchiveFilter{Width=138},roster=new ArchiveFilter{Width=142};
  readonly FlowLayoutPanel transport,timestamps;
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=42};
  readonly Stopwatch elapsed=new Stopwatch();
  MatchSummary summary;
  MatchIntelligence data;
  ReviewPositions positions;
  ReplaySequence sequence;
  ReplayEntry[] shown=new ReplayEntry[0];
  CancellationTokenSource loadMap;
  Form owner;
  string localizedLanguage;
  bool mapChecked,updatingRoster,following,showTrails=true,smooth;
  int catalogueRevision;
  double anchor,time;
  public event Action<Player> PlayerSelected,OpenDetails,OpenProfile;
  public ReviewReplayPane(Settings settings,ReviewAssets assets){
   this.settings=settings;this.assets=assets;DoubleBuffered=true;BackColor=WorkspaceSkin.Background;
   map=new ReplaySurface{Dock=DockStyle.Fill};
   slider=new ReplayTimeline(assets.Get);journal=new ReplayJournal(assets){Dock=DockStyle.Fill};
   card=new ReplayPlayerCard(assets){Dock=DockStyle.Top,Height=168};
   var commands=Bar(DockStyle.Top);commands.Padding=new Padding(8,0,0,2);
   profile=Add(commands,T("Profile","Профиль"),()=>Act(OpenProfile));details=Add(commands,T("Match stats","Статистика"),()=>Act(OpenDetails));
   side.Controls.Add(journal);side.Controls.Add(commands);side.Controls.Add(card);
   transport=Bar(DockStyle.Bottom);
   play=Add(transport,T("▶ Play","▶ Пуск"),Toggle);
   previous=Add(transport,"‹",()=>Jump(-1));previous.AccessibleName=T("Previous event","Предыдущее событие");
   next=Add(transport,"›",()=>Jump(1));next.AccessibleName=T("Next event","Следующее событие");
   speed.Fill(0,new[]{"1×","2×","4×","8×"});speed.AccessibleName=T("Playback speed","Скорость воспроизведения");
   speed.SelectedIndexChanged+=(s,e)=>{if(timer.Enabled){anchor=time;elapsed.Restart();}};transport.Controls.Add(speed);
   clock=new Label{Width=114,Height=31,TextAlign=ContentAlignment.MiddleCenter,ForeColor=WorkspaceSkin.Text,Margin=new Padding(7,2,2,2)};
   transport.Controls.Add(clock);
   timestamps=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(10,1,0,0),BackColor=WorkspaceSkin.Solid};
   transport.Controls.Add(timestamps);
   var tools=Bar(DockStyle.Top);
   roster.AccessibleName=T("Select a hero","Выбор героя");tools.Controls.Add(roster);
   roster.SelectedIndexChanged+=(s,e)=>{
    if(!updatingRoster&&summary!=null&&roster.SelectedIndex>=0&&roster.SelectedIndex<summary.Players.Length)map.Select(summary.Players[roster.SelectedIndex]);
   };
   scope.Fill(0,new[]{T("All paths","Все маршруты"),"Archmother","Hidden King",T("Selected path","Маршрут героя")});
   scope.AccessibleName=T("Movement trails shown","Показываемые маршруты");
   scope.SelectedIndexChanged+=(s,e)=>map.SetTrailScope(scope.SelectedIndex);tools.Controls.Add(scope);
   filter.Fill(0,new[]{T("All events","Все события"),T("Combat","Бой"),T("Objectives","Объекты"),T("Acquired","Предметы"),T("Sold","Продажи"),T("This hero","Этот герой")});
   filter.AccessibleName=T("Filter event journal and timeline","Фильтр журнала и шкалы");filter.SelectedIndexChanged+=(s,e)=>FilterEvents();tools.Controls.Add(filter);
   follow=Add(tools,T("Follow","Слежение"),()=>SetFollow(!following));
   trails=Add(tools,T("Trails","Следы"),()=>{showTrails=!showTrails;Accent(trails,showTrails);map.ShowTrails(showTrails);});
   Accent(trails,true);
   reset=Add(tools,T("Reset zoom","Сброс масштаба"),()=>{SetFollow(false);map.ResetCamera();});
   coverage=new Label{Dock=DockStyle.Top,Height=24,Padding=new Padding(10,3,0,0),ForeColor=WorkspaceSkin.Muted,AutoEllipsis=true};
   Controls.Add(map);Controls.Add(side);Controls.Add(transport);Controls.Add(slider);Controls.Add(coverage);Controls.Add(tools);
   map.Changed+=SelectionChanged;map.StatusChanged+=UpdateCoverage;map.ManualPan+=()=>SetFollow(false);
   slider.Seek+=at=>SetSecond(at,true);journal.Seek+=at=>SetSecond(at,true);
   timer.Tick+=(s,e)=>{
    double t=anchor+elapsed.Elapsed.TotalSeconds*(1<<speed.SelectedIndex);
    ApplyTime(t,false);if(t>=slider.Maximum)Pause();
   };
   Localize();Clock();
  }
  static FlowLayoutPanel Bar(DockStyle dock){return new FlowLayoutPanel{Dock=dock,AutoSize=true,WrapContents=true,BackColor=WorkspaceSkin.Solid,Padding=new Padding(8,2,7,2)};}
  static Button Add(FlowLayoutPanel panel,string text,Action click){
   var button=new Button{Text=text,AutoSize=true,UseMnemonic=false,Margin=new Padding(2),Padding=new Padding(5,0,5,0)};
   WorkspaceSkin.ButtonStyle(button);button.Height=31;
   button.Click+=(s,e)=>click();panel.Controls.Add(button);return button;
  }
  static void Accent(Button button,bool enabled){
   button.BackColor=enabled?WorkspaceSkin.Teal:WorkspaceSkin.Elevated;
   button.ForeColor=enabled?WorkspaceSkin.Background:WorkspaceSkin.Text;
  }
  protected override void OnResize(EventArgs e){
   base.OnResize(e);
   if(side!=null)side.Width=Math.Max((int)(220*DeviceDpi/96f),Math.Min((int)(390*DeviceDpi/96f),(int)(Width*.33)));
  }
  void Act(Action<Player> callback){if(map.Selected!=null&&callback!=null)callback(map.Selected);}
  void SetFollow(bool enabled){following=enabled;Accent(follow,enabled);map.Follow(enabled);}
  public void Localize(){
   if(localizedLanguage==L.Language)return;localizedLanguage=L.Language;
   play.Text=timer.Enabled?T("Ⅱ Pause","Ⅱ Пауза"):T("▶ Play","▶ Пуск");
   previous.AccessibleName=T("Previous event","Предыдущее событие");next.AccessibleName=T("Next event","Следующее событие");
   follow.Text=T("Follow","Слежение");trails.Text=T("Trails","Следы");reset.Text=T("Reset zoom","Сброс масштаба");
   profile.Text=T("Profile","Профиль");details.Text=T("Match stats","Статистика");
   scope.Fill(scope.SelectedIndex,new[]{T("All paths","Все маршруты"),"Archmother","Hidden King",T("Selected path","Маршрут героя")});
   filter.Fill(filter.SelectedIndex,new[]{T("All events","Все события"),T("Combat","Бой"),T("Objectives","Объекты"),
    T("Acquired","Предметы"),T("Sold","Продажи"),T("This hero","Этот герой")});
   slider.RefreshLabels();journal.Invalidate();card.Invalidate();map.Invalidate();UpdateCoverage();
  }
  public void SetMatch(MatchSummary summary,MatchIntelligence data,ReviewPositions positions,Player selected){
   Localize();
   bool changed=this.summary==null||this.summary.MatchId!=summary.MatchId;
   bool rebinding=changed||this.summary!=summary||this.data!=data;
   if(changed){Pause();CancelMap();map.SetMap(null);mapChecked=false;SetFollow(false);map.ResetCamera();time=0;}
   this.summary=summary;this.data=data;this.positions=positions;
   if(rebinding){sequence=new ReplaySequence(summary,data,assets.Get);catalogueRevision=assets.CatalogueRevision;}
   map.SetMatch(data,positions,sequence,selected);
   if(rebinding)UpdateRoster();
   card.Bind(selected,data,sequence);
   FilterEvents();ApplyTime(time,true);
   if(rebinding)PrepareTimestamps();
   UpdateCoverage();LoadMap();
  }
  int Duration{get{return summary==null?0:(int)(summary.DurationSeconds??(data==null?0:data.Duration));}}
  void UpdateRoster(){
   updatingRoster=true;
   try{roster.Fill(Math.Max(0,Array.IndexOf(summary.Players,map.Selected)),summary.Players.Select(p=>p.HeroName).ToArray());}
   finally{updatingRoster=false;}
  }
  void PrepareTimestamps(){
   timestamps.SuspendLayout();
   try{
    while(timestamps.Controls.Count>0)timestamps.Controls[0].Dispose();
    foreach(int minute in new[]{5,10,15,20,30}.Where(n=>n*60<=Duration)){
     int second=minute*60;
     var button=Add(timestamps,Format(second),()=>SetSecond(second,true));button.Height=30;
    }
    timestamps.Visible=timestamps.Controls.Count>0;
   }finally{timestamps.ResumeLayout(true);}
  }
  void SelectionChanged(Player player){
   UpdateRoster();card.Bind(player,data,sequence);
   profile.Enabled=player!=null&&player.AccountId>0&&OpenProfile!=null;details.Enabled=player!=null;
   if(filter.SelectedIndex==5)FilterEvents();
   card.SetTime(slider.Value);
   if(PlayerSelected!=null)PlayerSelected(player);
  }
  public void RefreshCatalogue(){
   if(summary==null)return;
   int revision=assets.CatalogueRevision;
   if(catalogueRevision==revision){card.Invalidate();journal.Invalidate();return;}
   catalogueRevision=revision;
   sequence=new ReplaySequence(summary,data,assets.Get);
   map.UpdateSequence(sequence);card.Bind(map.Selected,data,sequence);card.SetTime(slider.Value);FilterEvents();
  }
  void FilterEvents(){
   if(sequence==null)return;
   int kind=filter.SelectedIndex;
   shown=kind==0?sequence.Entries:kind==5?sequence.Entries.Where(e=>map.Selected!=null&&(e.Actor==map.Selected||e.Target==map.Selected)).ToArray():
    sequence.Entries.Where(e=>(int)e.Category==kind-1).ToArray();
   slider.Bind(Duration,shown);journal.Bind(shown,slider.Value);UpdateCoverage();
  }
  void UpdateCoverage(){
   if(summary==null)return;
   bool has=positions!=null&&positions.Tracks.Length>0;
   play.Enabled=has||shown.Length>0;slider.Enabled=Duration>0;
   previous.Enabled=next.Enabled=shown.Length>0;details.Enabled=map.Selected!=null;
   profile.Enabled=map.Selected!=null&&map.Selected.AccountId>0&&OpenProfile!=null;
   follow.Enabled=has;
   coverage.Text=has?positions.Tracks.Length+"/"+summary.Players.Length+T(" recorded paths"," маршрутов в записи")+
    (map.MapBuild>0?"  ·  "+T("Map build ","Версия карты ")+map.MapBuild:T("  ·  Grid view · exact map unavailable","  ·  Сетка · версия карты неизвестна")):
    T("No recorded positions for this match","Для матча нет записей позиций");
  }
  void SetSecond(int second,bool seek){ApplyTime(second,seek);}
  void ApplyTime(double requested,bool seek){
   time=Math.Max(0,Math.Min(slider.Maximum,requested));int nextSecond=(int)time;
   if(seek&&timer.Enabled){anchor=time;elapsed.Restart();}
   bool newSecond=nextSecond!=slider.Value;
   slider.SetValue(nextSecond);
   map.SetTime(timer.Enabled&&smooth?time:nextSecond,timer.Enabled&&smooth);
   if(newSecond||seek){journal.SetTime(nextSecond,seek);card.SetTime(nextSecond);Clock();}
  }
  void Clock(){clock.Text=Format(slider.Value)+" / "+Format(slider.Maximum);}
  public static string Format(int t){return (Math.Max(0,t)/60).ToString("00")+":"+(Math.Max(0,t)%60).ToString("00");}
  void Jump(int direction){
   int index=ReplaySequence.AtOrBefore(shown,slider.Value);
   if(direction<0)while(index>=0&&shown[index].Second>=slider.Value)index--;
   else index++;
   if(index>=0&&index<shown.Length)SetSecond(shown[index].Second,true);
  }
  void Toggle(){
   if(timer.Enabled){Pause();return;}
   if(!play.Enabled||slider.Maximum<=0)return;
   if(slider.Value==slider.Maximum)SetSecond(0,false);
   smooth=SystemInformation.IsMenuAnimationEnabled&&(settings==null||settings.VisualMotion)&&positions!=null;
   timer.Interval=smooth?50:120;anchor=time;elapsed.Restart();timer.Start();play.Text=T("Ⅱ Pause","Ⅱ Пауза");
  }
  void Pause(){
   timer.Stop();elapsed.Stop();
   if(play!=null)play.Text=T("▶ Play","▶ Пуск");
  }
  void OwnerResized(object sender,EventArgs e){if(owner.WindowState==FormWindowState.Minimized)Pause();}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(!Visible){Pause();CancelMap();}else LoadMap();}
  protected override void OnParentChanged(EventArgs e){
   base.OnParentChanged(e);
   if(owner!=null)owner.Resize-=OwnerResized;
   owner=FindForm();if(owner!=null)owner.Resize+=OwnerResized;
   if(Parent==null){Pause();CancelMap();}else LoadMap();
  }
  void CancelMap(){var pending=loadMap;loadMap=null;if(pending!=null)pending.Cancel();}
  async void LoadMap(){
   long id;
   if(summary==null||Parent==null||!Visible||positions==null||loadMap!=null||mapChecked||map.MapBuild>0||!long.TryParse(summary.MatchId,out id))return;
   var job=new CancellationTokenSource();loadMap=job;var token=job.Token;
   ReviewMapResource result=null;
   int build=data==null?0:data.ClientBuild;bool online=settings!=null&&settings.Scout.Network;
   try{
    result=await Task.Run(()=>ReviewMapResource.Load(id,build,online,token),token);
    if(loadMap==job&&!IsDisposed&&!token.IsCancellationRequested){
     mapChecked=true;map.SetMap(result);result=null;
    }
   }catch(OperationCanceledException){}catch(Exception error){Log.Write("Replay map",error);}
   finally{if(result!=null)result.Dispose();if(loadMap==job)loadMap=null;job.Dispose();}
  }
  protected override void Dispose(bool disposing){
   if(disposing){if(owner!=null){owner.Resize-=OwnerResized;owner=null;}Pause();CancelMap();timer.Dispose();}
   base.Dispose(disposing);
  }
 }
}
