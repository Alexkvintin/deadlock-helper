using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed partial class ReviewReplayPane:Panel {
  static string T(string en,string ru){return L.Choose(en,ru);}
  readonly Settings settings;
  readonly ReviewAssets assets;
  readonly ReplaySurface map;
  readonly ReplayTimeline slider;
  readonly ReplayJournal journal;
  readonly ReplayPlayerCard card;
  readonly ReplayHealthPanel leftHealth,rightHealth;
  readonly Panel mapStage=new Panel{Dock=DockStyle.Fill};
  readonly Button hudButton;
  readonly Panel side=new Panel{Dock=DockStyle.Right,BackColor=WorkspaceSkin.Solid};
  readonly Label clock,coverage;
  readonly Button play,previous,next,details,profile,follow,trails,reset,heatButton,clashButton,rangeButton;
  readonly ArchiveFilter speed=new ArchiveFilter{Width=65},scope=new ArchiveFilter{Width=145},filter=new ArchiveFilter{Width=138},roster=new ArchiveFilter{Width=142};
  readonly FlowLayoutPanel transport,timestamps;
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=42};
  readonly Stopwatch elapsed=new Stopwatch();
  MatchSummary summary;
  MatchIntelligence data;
  ReviewPositions positions;
  ReplaySequence sequence;
  ReplayEntry[] shown=new ReplayEntry[0];
  ReplayClash[] clashes=new ReplayClash[0];
  bool heatEnabled,selectingEvent;
  int? selectedRangeStart,selectedRangeEnd;
  ReplayEntry activeEvent;
  CancellationTokenSource loadMap;
  Form owner;
  string localizedLanguage;
  bool mapChecked,updatingRoster,following,showTrails=true,smooth;
  int catalogueRevision;
  double anchor,time;
  public event Action<Player> PlayerSelected,OpenDetails,OpenProfile;
  public ReviewReplayPane(Settings settings,ReviewAssets assets){
   this.settings=settings;this.assets=assets;DoubleBuffered=true;BackColor=WorkspaceSkin.Background;
   map=new ReplaySurface{Dock=DockStyle.Fill,AnimateZoom=settings==null||settings.VisualMotion};
   leftHealth=new ReplayHealthPanel(settings,2){Dock=DockStyle.Left,Width=132};rightHealth=new ReplayHealthPanel(settings,3){Dock=DockStyle.Right,Width=132};
   leftHealth.Choose+=ChooseHealth;rightHealth.Choose+=ChooseHealth;mapStage.Controls.Add(map);mapStage.Controls.Add(leftHealth);mapStage.Controls.Add(rightHealth);
   slider=new ReplayTimeline(id=>demo==null?assets.Get(id):demo.RecordedItem(id,assets));journal=new ReplayJournal(assets){Dock=DockStyle.Fill};
   card=new ReplayPlayerCard(assets){Dock=DockStyle.Top,Height=214};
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
   rangeButton=Add(transport,T("Range","Интервал"),ToggleRange);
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
   filter.Fill(0,EventFilters());
   filter.AccessibleName=T("Filter event journal and timeline","Фильтр журнала и шкалы");filter.SelectedIndexChanged+=(s,e)=>FilterEvents();tools.Controls.Add(filter);
   follow=Add(tools,T("Follow","Слежение"),()=>SetFollow(!following));
   trails=Add(tools,T("Layers","Слои"),ShowLayers);
   Accent(trails,true);
   reset=Add(tools,T("Reset zoom","Сброс масштаба"),()=>{SetFollow(false);map.ResetCamera();});
   heatButton=Add(tools,T("Hero actions","Действия героя"),()=>{filter.SetSelection(filter.SelectedIndex==5?0:5);});
   clashButton=Add(tools,T("Next clash","Следующий бой"),FocusClash);
   demoButton=Add(tools,T("Full demo","Полная демозапись"),ShowDemoMenu);
   hudButton=Add(tools,T("HUD ▾","HUD ▾"),ShowHudMenu);
   coverage=new Label{Dock=DockStyle.Top,Height=24,Padding=new Padding(10,3,0,0),ForeColor=WorkspaceSkin.Muted,AutoEllipsis=true};
   Controls.Add(mapStage);Controls.Add(side);Controls.Add(transport);Controls.Add(slider);Controls.Add(coverage);Controls.Add(tools);ApplyHudSettings();
   map.Changed+=SelectionChanged;map.StatusChanged+=UpdateCoverage;map.ManualPan+=()=>SetFollow(false);
   map.WorldSelected+=text=>{objectStatus=text;UpdateCoverage();};
   slider.Seek+=at=>SetSecond(at,true);journal.Seek+=at=>SetSecond(at,true);
   slider.EventSelected+=SelectEvent;journal.EventSelected+=SelectEvent;
   slider.EventHovered+=map.HoverEvent;
   slider.RangeChanged+=(from,to)=>{selectedRangeStart=from;selectedRangeEnd=to;map.SetHeatInterval(from??0,to??Duration);FilterEvents();};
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
   if(side!=null){float u=DeviceDpi/96f;bool compact=Height<620*u||Width<1250*u;side.Width=Math.Max((int)(200*u),Math.Min((int)((compact?254:330)*u),(int)(Width*.30)));if(card!=null)card.Height=(int)((compact?168:214)*u);if(slider!=null)slider.Height=(int)((compact?100:138)*u);if(leftHealth!=null)leftHealth.Width=rightHealth.Width=(int)((Width<930*u?88:compact?116:148)*u);}
  }
  void ChooseHealth(Player player,bool followPlayer){map.Select(player);if(followPlayer)SetFollow(true);}
  void BindHealth(){leftHealth.Bind(summary,demo,map.Selected);rightHealth.Bind(summary,demo,map.Selected);journal.Demo=demo;}
  void ApplyHudSettings(){if(settings==null)return;leftHealth.Visible=rightHealth.Visible=settings.ReplayHealthPanels;journal.Visible=settings.ReplayJournalVisible;leftHealth.Invalidate();rightHealth.Invalidate();ApplyTime(time,true);}
  void ShowHudMenu(){if(settings==null)return;var menu=new ContextMenuStrip();Action<string,bool,Action<bool>> add=(label,value,set)=>{var item=new ToolStripMenuItem(label){Checked=value,CheckOnClick=true};item.CheckedChanged+=(s,e)=>{set(item.Checked);ApplyHudSettings();if(!UiReview.Active)SettingsManager.Save(settings);};menu.Items.Add(item);};add(T("Team health panels","Панели здоровья команд"),settings.ReplayHealthPanels,v=>settings.ReplayHealthPanels=v);add(T("Numeric HP","Числа HP"),settings.ReplayNumericHealth,v=>settings.ReplayNumericHealth=v);add(T("Player nicknames","Ники игроков"),settings.ReplayPlayerNames,v=>settings.ReplayPlayerNames=v);add(T("Health animations","Анимация здоровья"),settings.ReplayHealthMotion,v=>settings.ReplayHealthMotion=v);add(T("Event journal","Журнал событий"),settings.ReplayJournalVisible,v=>settings.ReplayJournalVisible=v);menu.Closed+=(s,e)=>menu.Dispose();menu.Show(hudButton,new Point(0,hudButton.Height));}
  void Act(Action<Player> callback){if(map.Selected!=null&&callback!=null)callback(map.Selected);}
  void SetFollow(bool enabled){if(following==enabled)return;following=enabled;Accent(follow,enabled);map.Follow(enabled);if(sequence!=null)FilterEvents();}
  void ToggleRange(){
   if(selectedRangeStart.HasValue)slider.ClearRange();
   else slider.SelectRange(Math.Max(0,slider.Value-60),Math.Min(Duration,slider.Value+60));
  }
  void FocusClash(){
   var episode=clashes.FirstOrDefault(e=>e.Start>slider.Value)??clashes.FirstOrDefault();
   if(episode==null)return;
   SelectEvent(episode.Events[0]);SetFollow(false);map.FocusLocation(episode.Center);
  }
  void SelectEvent(ReplayEntry entry){
   if(entry==null)return;
   selectingEvent=true;
   try{if(filter.SelectedIndex!=5||map.Selected==null||(map.Selected!=entry.Actor&&map.Selected!=entry.Target)){
    if(entry.Kill)map.Select(entry.Actor);
    else if(entry.Target!=null)map.Select(entry.Target);
    else if(entry.Actor!=null)map.Select(entry.Actor);
   }}finally{selectingEvent=false;}
   SetSecond(entry.Second,true);activeEvent=entry;map.HoverEvent(null);map.SelectEvent(entry);card.ShowEvent(entry);
   if(entry.X.HasValue&&entry.Y.HasValue){SetFollow(false);map.FocusLocation(new PointF((float)entry.X.Value,(float)entry.Y.Value));}
  }
  public void Localize(){
   if(localizedLanguage==L.Language)return;localizedLanguage=L.Language;
   play.Text=timer.Enabled?T("Ⅱ Pause","Ⅱ Пауза"):T("▶ Play","▶ Пуск");
   previous.AccessibleName=T("Previous event","Предыдущее событие");next.AccessibleName=T("Next event","Следующее событие");
   follow.Text=T("Follow","Слежение");trails.Text=T("Layers ▾","Слои ▾");reset.Text=T("Reset zoom","Сброс масштаба");
   heatButton.Text=T("Hero actions","Действия героя");clashButton.Text=T("Nearby kills","Близкие убийства");rangeButton.Text=T("Range ±60s","Интервал ±60с");
   demoButton.Text=T("Full demo ▾","Полная демозапись ▾");
   profile.Text=T("Profile","Профиль");details.Text=T("Match stats","Статистика");
   scope.Fill(scope.SelectedIndex,new[]{T("All paths","Все маршруты"),"Archmother","Hidden King",T("Selected path","Маршрут героя")});
   filter.Fill(filter.SelectedIndex,EventFilters());
   slider.RefreshLabels();journal.Invalidate();card.Invalidate();map.Invalidate();leftHealth.Invalidate();rightHealth.Invalidate();UpdateCoverage();
  }
  static string[] EventFilters(){return new[]{T("All events","Все события"),T("Combat","Бой"),T("Objectives","Объекты"),T("Acquired","Предметы"),T("Sold","Продажи"),T("This hero","Этот герой"),T("Enemy kills","Убийства"),T("Other deaths","Прочие смерти"),ReplayEntry.CategoryName(ReplayCategory.World)};}
  public void SetMatch(MatchSummary summary,MatchIntelligence data,ReviewPositions positions,Player selected){
   Localize();
   bool changed=this.summary==null||this.summary.MatchId!=summary.MatchId;
   bool rebinding=changed||this.summary!=summary||this.data!=data;
   var previousPositions=this.positions;
   if(!changed&&this.summary!=summary){CancelDemo();cacheChecked=false;demo=null;demoPositions=null;map.SetWorld(null);}
   if(changed){Pause();CancelMap();CancelDemo();pendingPlayer=null;pendingEntry=null;demo=null;demoPositions=null;cacheChecked=false;metadataOnly=false;objectStatus=demoStatus=null;map.SetWorld(null);map.SetMap(null);mapChecked=false;SetFollow(false);map.ResetCamera();time=0;activeEvent=null;selectedRangeStart=selectedRangeEnd=null;}
   this.summary=summary;this.data=data;metadataPositions=positions;this.positions=demoPositions??positions;
   if(rebinding){sequence=new ReplaySequence(summary,data,assets.Get,demo);catalogueRevision=assets.CatalogueRevision;clashes=ReplayInsights.Clashes(sequence.Entries);slider.SetClashes(map.LayerVisible("combat")?clashes:new ReplayClash[0]);activeEvent=null;map.SelectEvent(null);}
   if(!changed&&activeEvent!=null&&summary.Players.Contains(map.Selected))selected=map.Selected;
   if(!rebinding&&previousPositions==this.positions&&map.Selected==selected){UpdateCoverage();LoadMap();if(!metadataOnly)StartDemo(null,true);return;}
   map.SetMatch(data,this.positions,sequence,selected);
   BindHealth();
   UpdateRoster();
   card.Bind(selected,data,sequence,demo);
   if(activeEvent!=null)card.ShowEvent(activeEvent);
   FilterEvents();ApplyTime(time,true);
   if(changed)slider.ClearRange();
   if(rebinding)PrepareTimestamps();
   ResolvePending();UpdateCoverage();LoadMap();if(!metadataOnly)StartDemo(null,true);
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
   leftHealth.SelectPlayer(player);rightHealth.SelectPlayer(player);
   if(!selectingEvent&&activeEvent!=null){activeEvent=null;map.SelectEvent(null);}
   UpdateRoster();card.Bind(player,data,sequence,demo);
   profile.Enabled=player!=null&&player.AccountId>0&&OpenProfile!=null;details.Enabled=player!=null;
   if(following||filter.SelectedIndex==5)FilterEvents();
   card.SetTime(slider.Value);card.SetLocation(map.HeroLocation(player,slider.Value));
   if(!selectingEvent&&PlayerSelected!=null)PlayerSelected(player);
  }
  public void RefreshCatalogue(){
   if(summary==null)return;
   int revision=assets.CatalogueRevision;
   if(catalogueRevision==revision){card.Invalidate();journal.Invalidate();slider.RefreshLabels();return;}
   catalogueRevision=revision;
   sequence=new ReplaySequence(summary,data,assets.Get,demo);clashes=ReplayInsights.Clashes(sequence.Entries);slider.SetClashes(map.LayerVisible("combat")?clashes:new ReplayClash[0]);
   activeEvent=null;map.SelectEvent(null);map.UpdateSequence(sequence);card.Bind(map.Selected,data,sequence,demo);card.SetTime(slider.Value);FilterEvents();
  }
  void FilterEvents(){
   if(sequence==null)return;
   int kind=filter.SelectedIndex;
   shown=kind==0?sequence.Entries:kind==5?sequence.Entries.Where(e=>map.Selected!=null&&(e.Actor==map.Selected||e.Target==map.Selected)).ToArray():
    kind==6?sequence.Entries.Where(e=>e.Kill).ToArray():kind==7?sequence.Entries.Where(e=>e.Category==ReplayCategory.Combat&&!e.Kill).ToArray():kind==8?sequence.Entries.Where(e=>e.Category==ReplayCategory.World).ToArray():sequence.Entries.Where(e=>(int)e.Category==kind-1).ToArray();
   if(selectedRangeStart.HasValue)shown=shown.Where(e=>e.Second>=selectedRangeStart&&e.Second<=selectedRangeEnd).ToArray();
   slider.Bind(Duration,shown);journal.Bind(following?shown.Where(e=>e.Actor==map.Selected||e.Target==map.Selected).ToArray():shown,slider.Value);Accent(heatButton,kind==5);UpdateCoverage();
  }
  void UpdateCoverage(){
   if(summary==null)return;
   bool has=positions!=null&&positions.Tracks.Length>0;
   play.Enabled=has||shown.Length>0;slider.Enabled=Duration>0;
   previous.Enabled=next.Enabled=shown.Length>0;details.Enabled=map.Selected!=null;
   profile.Enabled=map.Selected!=null&&map.Selected.AccountId>0&&OpenProfile!=null;
   follow.Enabled=has;
   heatButton.Enabled=map.Selected!=null;clashButton.Enabled=has&&clashes.Length>0;rangeButton.Enabled=Duration>0;
   clashButton.AccessibleDescription=T("Nearby recorded kills, a possible clash","Близкие записанные убийства, возможное столкновение");
   Accent(rangeButton,selectedRangeStart.HasValue);
   coverage.Text=has?positions.Tracks.Length+"/"+summary.Players.Length+T(" recorded paths"," маршрутов в записи")+
    (map.MapBuild>0?"  ·  "+T("Map build ","Версия карты ")+map.MapBuild:T("  ·  Grid view · exact map unavailable","  ·  Сетка · версия карты неизвестна")):
    T("No recorded positions for this match","Для матча нет записей позиций");
   if(selectedRangeStart.HasValue)coverage.Text+="  ·  "+Format(selectedRangeStart.Value)+" – "+Format(selectedRangeEnd.Value);
   else coverage.Text+=T("  ·  Shift+drag: range","  ·  Shift + мышь: интервал");
   coverage.Text=(demo!=null?T("Full demo","Полная демозапись"):T("Metadata","Метаданные"))+"  ·  "+(demoStatus??objectStatus??coverage.Text);
   if(demo!=null&&demoStatus==null&&objectStatus==null&&!demo.Coverage.Contains("breakables"))coverage.Text+=T("  ·  Props unavailable","  ·  Нет данных о разрушаемых объектах");
  }
  void SetSecond(int second,bool seek){ApplyTime(second,seek);}
  void ApplyTime(double requested,bool seek){
   time=Math.Max(0,Math.Min(slider.Maximum,requested));int nextSecond=(int)time;
   if(seek&&timer.Enabled){anchor=time;elapsed.Restart();}
   bool newSecond=nextSecond!=slider.Value;
   if(activeEvent!=null&&nextSecond!=activeEvent.Second){activeEvent=null;map.SelectEvent(null);card.ShowEvent(null);}
   slider.SetValue(nextSecond);
   map.SetTime(timer.Enabled&&smooth?time:nextSecond,timer.Enabled&&smooth);
   bool animate=timer.Enabled&&smooth&&!seek&&(settings==null||settings.ReplayHealthMotion);leftHealth.SetTime(time,animate);rightHealth.SetTime(time,animate);
   if(newSecond||seek){journal.SetTime(nextSecond,seek);card.SetTime(nextSecond);card.SetLocation(map.HeroLocation(map.Selected,nextSecond));Clock();}
  }
  void Clock(){clock.Text=Format(slider.Value)+" / "+Format(slider.Maximum);}
  public static string Format(int t){return (Math.Max(0,t)/60).ToString("00")+":"+(Math.Max(0,t)%60).ToString("00");}
  void Jump(int direction){
   int current=activeEvent==null?-1:Array.IndexOf(shown,activeEvent);
   if(current>=0){int adjacent=current+direction;if(adjacent>=0&&adjacent<shown.Length)SelectEvent(shown[adjacent]);return;}
   int index=ReplaySequence.AtOrBefore(shown,slider.Value);
   if(direction<0)while(index>=0&&shown[index].Second>=slider.Value)index--;
   else index++;
   if(index>=0&&index<shown.Length)SelectEvent(shown[index]);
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
   if(leftHealth!=null){leftHealth.SetTime(time,false);rightHealth.SetTime(time,false);}
   if(play!=null)play.Text=T("▶ Play","▶ Пуск");
  }
  void OwnerResized(object sender,EventArgs e){if(owner.WindowState==FormWindowState.Minimized)Pause();}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(closing||Disposing||IsDisposed)return;if(!Visible){Pause();CancelMap();CancelDemo();}else {LoadMap();if(!metadataOnly)StartDemo(null,true);}}
  protected override void OnParentChanged(EventArgs e){
   base.OnParentChanged(e);
   if(closing||Disposing||IsDisposed)return;
   if(owner!=null)owner.Resize-=OwnerResized;
   owner=FindForm();if(owner!=null)owner.Resize+=OwnerResized;
   if(Parent==null){Pause();CancelMap();}else LoadMap();
  }
  void CancelMap(){var pending=loadMap;loadMap=null;if(pending!=null)pending.Cancel();}
  async void LoadMap(){
   long id;
   if(closing||Disposing||IsDisposed||summary==null||Parent==null||!Visible||positions==null||loadMap!=null||mapChecked||map.MapBuild>0||!long.TryParse(summary.MatchId,out id))return;
   var job=new CancellationTokenSource();loadMap=job;var token=job.Token;
   ReviewMapResource result=null;
   int build=demo!=null&&demo.Build>0?demo.Build:data==null?0:data.ClientBuild;bool online=settings!=null&&settings.Scout.Network;
   try{
    result=await Task.Run(()=>ReviewMapResource.Load(id,build,online,token),token);
    if(loadMap==job&&!IsDisposed&&!token.IsCancellationRequested){
     mapChecked=true;map.SetMap(result);result=null;
    }
   }catch(OperationCanceledException){}catch(Exception error){Log.Write("Replay map",error);}
   finally{if(result!=null)result.Dispose();if(loadMap==job)loadMap=null;job.Dispose();}
  }
  protected override void Dispose(bool disposing){
   if(disposing&&!closing){closing=true;if(owner!=null){owner.Resize-=OwnerResized;owner=null;}Pause();CancelMap();CancelDemo();demoMenu.Dispose();layerMenu.Dispose();timer.Dispose();}
   base.Dispose(disposing);
  }
 }
}
