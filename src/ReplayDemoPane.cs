using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed partial class ReviewReplayPane {
  readonly ContextMenuStrip demoMenu=new ContextMenuStrip(),layerMenu=new ContextMenuStrip();
  readonly Button demoButton;
  CancellationTokenSource demoJob;
  ReplayDemoData demo;
  ReviewPositions demoPositions,metadataPositions;
  bool cacheChecked,metadataOnly,closing;
  string demoStatus,objectStatus;
  Player pendingPlayer;
  int? pendingSecond;
  ReplayEntry pendingEntry;
  bool HasCompletedMatch{get{return summary!=null&&summary.WinningTeam.HasValue&&summary.DurationSeconds>0&&!summary.ResultIsAbandoned;}}
  void ShowDemoMenu(){
   demoMenu.Items.Clear();
   var full=demoMenu.Items.Add(T("Find and load public demo","Найти и загрузить демозапись"),null,(s,e)=>StartDemo(null,false));
   full.Enabled=HasCompletedMatch&&demoJob==null&&settings!=null&&settings.Scout.Network;
   var import=demoMenu.Items.Add(T("Import .dem file…","Импортировать файл .dem…"),null,(s,e)=>ImportDemo());
   import.Enabled=HasCompletedMatch&&demoJob==null;
   if(demoJob!=null)demoMenu.Items.Add(T("Cancel loading","Отменить загрузку"),null,(s,e)=>CancelDemo());
   if(demo!=null)demoMenu.Items.Add(T("Use match metadata","Использовать метаданные"),null,(s,e)=>SwitchToMetadata());
   if(!HasCompletedMatch)demoMenu.Items.Add(T("Full demo requires a completed match","Для демозаписи нужен завершённый матч")).Enabled=false;
   else if(settings==null||!settings.Scout.Network)demoMenu.Items.Add(T("Public lookup disabled in offline mode","Поиск недоступен в офлайн-режиме")).Enabled=false;
   demoMenu.Show(demoButton,new Point(0,demoButton.Height));
  }
  void ImportDemo(){
   using(var dialog=new OpenFileDialog{Title=T("Select a completed match demo","Выберите демозапись завершённого матча"),Filter="Deadlock demo (*.dem;*.dem.bz2;*.dem.zst)|*.dem;*.dem.bz2;*.dem.zst",CheckFileExists=true}){
    if(dialog.ShowDialog(FindForm())==DialogResult.OK)StartDemo(dialog.FileName,false);
   }
  }
  void ShowLayers(){
   layerMenu.Items.Clear();
   string[] keys={"heroes","neutral","breakable","sinner","buff","objective","combat"};
   string[] names={T("◉ Heroes","◉ Герои"),T("● Neutral creatures","● Нейтральные существа"),T("◇ Breakable props","◇ Разрушаемые объекты"),T("◆ Sinner’s Sacrifice","◆ Жертва грешника"),T("◆ Buff containers","◆ Контейнеры усилений"),T("◇ Objectives","◇ Строения и цели"),T("× Kills / clashes","× Убийства и столкновения")};
   for(int i=0;i<keys.Length;i++){
    string key=keys[i];var item=new ToolStripMenuItem(names[i]){Checked=map.LayerVisible(key),CheckOnClick=true};
    if(i>=1&&i<=4){string dataset=i==1?"neutrals":i==3?"sinners_sacrifice":"breakables";item.Enabled=demo!=null&&demo.Coverage.Contains(dataset);if(!item.Enabled)item.Text+=T(" · no data"," · нет данных");}
    item.CheckedChanged+=(s,e)=>{map.SetLayer(key,item.Checked);if(key=="combat")slider.SetClashes(item.Checked?clashes:new ReplayClash[0]);};layerMenu.Items.Add(item);
   }
   var heat=new ToolStripMenuItem(T("▦ Position heatmap","▦ Тепловая карта")){Checked=heatEnabled,CheckOnClick=true,Enabled=positions!=null};
   heat.CheckedChanged+=(s,e)=>{heatEnabled=heat.Checked;map.ShowHeat(heatEnabled);};layerMenu.Items.Add(heat);
   var trail=new ToolStripMenuItem(T("↝ Selected hero’s route","↝ Маршрут выбранного героя")){Checked=showTrails,CheckOnClick=true,Enabled=positions!=null};
   trail.CheckedChanged+=(s,e)=>{showTrails=trail.Checked;map.ShowTrails(showTrails);};layerMenu.Items.Add(trail);
   var places=new ToolStripMenuItem(T("□ Unknown prop locations (zoomed)","□ Места объектов с неизвестным состоянием (при зуме)")){Checked=map.LayerVisible("locations"),CheckOnClick=true,Enabled=demo!=null&&map.MapBuild>0};
   places.CheckedChanged+=(s,e)=>map.SetLayer("locations",places.Checked);layerMenu.Items.Add(places);
   layerMenu.Items.Add(new ToolStripSeparator());
   layerMenu.Items.Add(T("Hollow neutral marker · state unknown","Пустой круг нейтрала · состояние неизвестно")).Enabled=false;
   layerMenu.Items.Add(T("Hollow square · configured location, state unknown","Пустой квадрат · место объекта, состояние неизвестно")).Enabled=false;
   layerMenu.Items.Add(T("Red cross · recent removal or spent object","Красный крест · недавнее исчезновение или исчерпание")).Enabled=false;
   layerMenu.Show(trails,new Point(0,trails.Height));
  }
  public bool OpenAt(Player player,int? second=null,ReplayEntry original=null){
   if(player==null||summary==null)return false;
   map.Select(player);
   filter.SetSelection(5);
   var candidates=sequence==null?new ReplayEntry[0]:sequence.Entries.Where(e=>e.Actor==player||e.Target==player).ToArray();
   var selected=original!=null?candidates.Where(e=>e.Category==original.Category&&e.Actor==original.Actor&&e.Target==original.Target&&e.Item==original.Item&&Math.Abs(e.Second-original.Second)<=2).OrderBy(e=>Math.Abs(e.Second-original.Second)).FirstOrDefault():
    second.HasValue?candidates.FirstOrDefault(e=>e.Second==second.Value):candidates.FirstOrDefault(e=>e.Category==ReplayCategory.Combat||e.Category==ReplayCategory.Acquisition||e.Demo!=null&&e.Demo.Kind=="sinner_hit");
   if(selected!=null){pendingPlayer=null;pendingEntry=null;SelectEvent(selected);}else if(second.HasValue)SetSecond(second.Value,true);
   if(selected==null&&data==null&&demo==null){pendingPlayer=player;pendingSecond=second;pendingEntry=original;}
   return selected!=null;
  }
  void ResolvePending(){if(pendingPlayer==null||data==null&&demo==null)return;var p=pendingPlayer;var at=pendingSecond;var entry=pendingEntry;pendingPlayer=null;pendingEntry=null;OpenAt(p,at,entry);}
  void SwitchToMetadata(){
   CancelDemo();metadataOnly=true;demo=null;demoPositions=null;positions=metadataPositions;objectStatus=null;demoStatus=null;
   AttachReplay(new ReplaySequence(summary,data,assets.Get),map.Selected);
  }
  void AttachReplay(ReplaySequence value,Player player){
   Pause();sequence=value;activeEvent=null;map.SelectEvent(null);
   clashes=ReplayInsights.Clashes(sequence.Entries);slider.SetClashes(map.LayerVisible("combat")?clashes:new ReplayClash[0]);
   map.SetWorld(demo);map.SetMatch(data,positions,sequence,player);card.Bind(player,data,sequence,demo);
   BindHealth();
   if(demo!=null)assets.RequestIcons(demo.Players.SelectMany(a=>a.Samples.Where(s=>s.Items!=null).SelectMany(s=>s.Items)).Distinct(),demo);
   assets.RequestIcons(sequence.Entries.Where(e=>e.Item>0).Select(e=>e.Item),demo);
   int wantedBuild=demo==null?(data==null?0:data.ClientBuild):demo.Build;
   if(map.MapBuild!=wantedBuild){CancelMap();map.SetMap(null);mapChecked=false;LoadMap();}
   FilterEvents();ApplyTime(time,true);PrepareTimestamps();ResolvePending();UpdateCoverage();
  }
  void CancelDemo(){var pending=demoJob;demoJob=null;if(pending!=null){pending.Cancel();demoStatus=null;if(!closing&&!Disposing&&!IsDisposed)UpdateCoverage();}}
  async void StartDemo(string source,bool cacheOnly){
   long id;
   if(closing||Disposing||IsDisposed||!HasCompletedMatch||!Visible||Parent==null||demoJob!=null||!long.TryParse(summary.MatchId,out id)||
    cacheOnly&&(cacheChecked||demo!=null||metadataOnly))return;
   var job=new CancellationTokenSource();demoJob=job;var token=job.Token;var match=summary;var metadata=data;
   bool online=settings!=null&&settings.Scout.Network;
   try{
    var result=await Task.Run(()=>{
     var provider=new ReplayDataProvider(SettingsManager.Folder);
     var loaded=cacheOnly?provider.Cached(id):provider.Load(id,source,online,token,stage=>PostStage(job,stage));
     token.ThrowIfCancellationRequested();
     if(loaded==null)return null;
     loaded.LoadItemCatalogue(SettingsManager.Folder);
     var tracks=loaded.Positions(metadata,match);
     if(tracks.Tracks.Length!=match.Players.Length||Math.Abs(loaded.Duration-(match.DurationSeconds??loaded.Duration))>5)throw new ReplayProviderException("roster");
     return Tuple.Create(loaded,tracks,new ReplaySequence(match,metadata,assets.Get,loaded));
    },token);
    if(demoJob!=job||IsDisposed||summary!=match)return;
    cacheChecked=true;
    if(result!=null){demo=result.Item1;demoPositions=positions=result.Item2;metadataOnly=false;objectStatus=null;demoStatus=null;AttachReplay(result.Item3,map.Selected);}
    else if(!cacheOnly)demoStatus=T("Demo unavailable · metadata loaded","Демозапись недоступна · загружены метаданные");
   }catch(OperationCanceledException){}
   catch(Exception exception){if(demoJob==job&&!IsDisposed){var expected=exception as ReplayProviderException;demoStatus=ErrorText(expected!=null?expected.Code:exception is ArchiveTransport.CooldownException?"rate":"invalid");if(expected==null)Log.Write("Full replay",exception);}}
   finally{if(demoJob==job){demoJob=null;if(!IsDisposed)UpdateCoverage();}job.Dispose();}
  }
  void PostStage(CancellationTokenSource job,string stage){
   if(IsDisposed||!IsHandleCreated)return;
   try{BeginInvoke((Action)(()=>{if(demoJob!=job||IsDisposed)return;demoStatus=StageText(stage);UpdateCoverage();}));}catch(InvalidOperationException){}
  }
  string StageText(string stage){
   if(stage.StartsWith("download:",StringComparison.Ordinal))return T("Downloading demo · ","Загрузка демозаписи · ")+stage.Substring(9)+" MB";
   switch(stage){case "verify":return T("Checking demo file…","Проверка файла…");case "unpack":return T("Unpacking demo…","Распаковка демозаписи…");case "events":return T("Reading recorded events…","Чтение событий…");case "catalog":return T("Checking patch data…","Проверка данных патча…");case "players":return T("Sampling players…","Чтение состояний игроков…");default:return T("Indexing replay…","Индексация повтора…");}
  }
  string ErrorText(string code){
   string reason;
   switch(code){case "rate":reason=T("Public source is rate limited","Публичный источник ограничил запросы");break;case "runtime":reason=T("Demo parser unavailable in this build","В сборке нет парсера демо");break;case "wrong-match":reason=T("Demo belongs to another match","Демозапись относится к другому матчу");break;case "roster":reason=T("Demo roster or duration differs","Не совпал состав или длительность");break;case "unfinished":reason=T("Demo has no match completion","В демозаписи нет завершения матча");break;case "size":reason=T("Demo exceeds local size limit","Файл превышает локальный лимит размера");break;case "format":reason=T("Invalid or unsupported demo file","Повреждённый или неподдерживаемый файл");break;default:reason=T("Demo unavailable or could not be read","Демозапись недоступна или не читается");break;}
   return reason+" · "+(demo==null?T("metadata mode","режим метаданных"):T("previous demo retained","сохранена предыдущая демозапись"));
  }
 }
}
