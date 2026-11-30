using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
    static class Program {
        [STAThread] static void Main(string[] args) {
#if TEST_FIXTURES
            if(args.Contains("--ui-review")){try{Native.SetProcessDpiAwarenessContext(new IntPtr(-4));}catch{}Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);UiReview.Run(args);return;}
#endif
            bool created;
            using(var mutex=new Mutex(true,"Local\\DeadlockOverlay.v01",out created)) {
                if(!created) { MessageBox.Show(L.T("Deadlock Helper уже запущен. Откройте настройки через значок в трее."));return; }
                try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                Application.ThreadException+=(s,e)=>Log.Write("UI error",e.Exception);
                AppDomain.CurrentDomain.UnhandledException+=(s,e)=>Log.Write("Fatal",e.ExceptionObject as Exception);
                try { using(var context=new OverlayApplication(args)) Application.Run(context); }
                catch(Exception e) { Log.Write("Startup",e); MessageBox.Show(e.Message,L.T("Deadlock Helper — ошибка")); }
            }
        }
    }
    sealed class HotkeyWindow : NativeWindow,IDisposable {
        public event Action Toggle;public event Action<int> TogglePart;
        public HotkeyWindow(){CreateHandle(new CreateParams());}
        public bool Register(int key){return Register(key,new int[6]);}
        public bool Register(int key,int[] parts){bool ok=true;for(int i=1;i<=7;i++)Native.UnregisterHotKey(Handle,i);ok=Native.RegisterHotKey(Handle,1,0x4000|0x2|0x4,(uint)key);for(int i=0;i<6;i++)if(parts[i]!=0)ok=Native.RegisterHotKey(Handle,i+2,0x4000|0x2|0x4,(uint)parts[i])&&ok;return ok;}
        protected override void WndProc(ref Message m){if(m.Msg==0x0312){int id=m.WParam.ToInt32();if(id==1&&Toggle!=null)Toggle();else if(id>=2&&id<=7&&TogglePart!=null)TogglePart(id-2);}base.WndProc(ref m);}
        public void Dispose(){for(int i=1;i<=7;i++)Native.UnregisterHotKey(Handle,i);DestroyHandle();}
    }
    sealed partial class OverlayApplication : ApplicationContext {
        readonly Settings settings;
        readonly MatchState state=new MatchState();
        readonly ItemAdvisor advisor=new ItemAdvisor();
        readonly HudAdvice hudAdvice=new HudAdvice();
        CounterAdviceWindow counterWindow;
        readonly HudOverlay hud;readonly HudOverlay[] mapWidgets=new HudOverlay[3];readonly LayoutHandle[] handles=new LayoutHandle[6];
        MapEvents mapEvents;
        readonly HeroImages images=new HeroImages();
        readonly WidgetManager widgets=new WidgetManager();
        readonly SettingsWindow window;
        readonly ScoutController scout;
        readonly MatchViewer viewer;
        readonly NotifyIcon tray;
        readonly HotkeyWindow hotkey=new HotkeyWindow();
        readonly System.Windows.Forms.Timer pulse=new System.Windows.Forms.Timer { Interval=50 };
        LiveBroadcastConnector real;
        long selectedMatch=-1;
        AutoMatchDetector detector;
        readonly OwnMatchDetector ownDetector=new OwnMatchDetector();
        readonly LocalGameSource localSource=new LocalGameSource();
        Dictionary<string,object> pendingLocal,latestLocal;
        bool localMode;DateTime localRead=DateTime.MinValue,localIdle=DateTime.MinValue;string lastLocalSession="";long lastLocalSequence=-1;
        long? ownDetectedMatch;
        long? detectedMatch;
        string detectorError,autoError;
        readonly string localSteamId=ViewedHero.LocalSteamId(); string viewedName="";long viewedMatch;
        long clockMatch;int clockSeconds;DateTime clockRead=DateTime.MinValue;
        readonly DisplayClock displayClock=new DisplayClock();
        MatchSummary lastSummary;SummaryWindow summaryWindow;
        readonly PlayerMemory memory=new PlayerMemory(System.IO.Path.Combine(SettingsManager.Folder,"player-memory.json"));
        readonly MatchArchive archive=new MatchArchive(SettingsManager.Folder);
        readonly PlayerSearchService playerSearch=new PlayerSearchService();
        ArchiveWorkspace archiveWorkspace;
        long memorySequence=-1;string memorySession="";int? memoryWinner;
        bool summaryIssued,matchCompleted,finalApplied;readonly FinalMatchMonitor finalMonitor=new FinalMatchMonitor();
        readonly LateReportLookup lateReport=new LateReportLookup();
#if TEST_FIXTURES
        DemoConnector demo;
#endif
        readonly OverlayRenderer left,right;
        readonly object gate=new object();
        Dictionary<string,object> pendingReal;
#if TEST_FIXTURES
        string pendingDemo;
#endif
        bool hidden,hotkeyOk,closing;
        string registeredKeys="";string appliedLanguage="";
        Rectangle lastGameBounds;
        bool cursorWasInteractive;DateTime nextMenuPaint=DateTime.MinValue;
        DateTime diagnostic=DateTime.UtcNow;
        DateTime nextCounterRefresh;
        int scoutAdviceRevision=-1;
        readonly Stopwatch life=Stopwatch.StartNew();
        readonly int exitSeconds;
        public OverlayApplication(string[] args) {
            settings=SettingsManager.Load();L.Language=settings.Language;LiveDiagnostics.Enabled=settings.LiveValidationDiagnostics;
            int matchArg=Array.IndexOf(args,"--match");long match;
            if(matchArg>=0&&matchArg+1<args.Length&&long.TryParse(args[matchArg+1],out match)&&match>0){settings.LiveMatchId=match;settings.AutoMatch=false;}
            if(settings.AutoMatch)settings.LiveMatchId=0;
            SettingsManager.Save(settings);
            ownDetector.Found+=id=>{lock(gate){if(!closing)ownDetectedMatch=id;}};
            ownDetector.Status+=message=>{lock(gate){if(!closing)detectorError=message;}};
            localSource.Snapshot+=packet=>{lock(gate){if(!closing&&LiveRoster.NewerPacket(pendingLocal,packet))pendingLocal=packet;}};
#if TEST_FIXTURES
            window=new SettingsWindow(settings,Changed,SetDemo);
#else
            window=new SettingsWindow(settings,Changed,_=>{});
#endif
            window.CounterDetailsRequested+=OpenCounterDetails;
            window.Scout.Memory=memory;
            archiveWorkspace=new ArchiveWorkspace(archive,playerSearch,memory,()=>settings.Scout.Network,OpenArchiveProfile,ShowSavedSummary);
            archiveWorkspace.DirectMatch=OpenHistoricalMatch;
            window.AttachArchive(archiveWorkspace);
            window.Scout.OpenSavedMatch=OpenHistoricalMatch;
            window.Scout.OpenSavedReplay=matchId=>OpenHistoricalMatch(matchId,true);
            window.Scout.SearchPlayers=query=>{window.SelectPage(9);archiveWorkspace.SetQuery(query);};
            window.Scout.OpenLastMatch=()=>{window.SelectPage(8);archiveWorkspace.OpenLast(PlayerInsightEngine.AccountId(localSteamId));};
            SetupAccount();
            window.Scout.CanOpenAntiHeal=(account,hero)=>hudAdvice.GetHistoricalAntiHeal(account,hero).Length>0;
            window.Scout.OpenAntiHeal=(account,hero)=>{if(hudAdvice.GetHistoricalAntiHeal(account,hero).Length>0)OpenCounterDetails(account,hero);};
            scout=new ScoutController(settings,window,PlayerInsightEngine.AccountId(localSteamId));
            archiveWorkspace.ReuseHistory+=window.Scout.Service.ReuseHistory;
            var gameArea=Native.OverlayGameBounds();var gameScreen=gameArea.IsEmpty?null:Screen.FromRectangle(gameArea);
            var settingsScreen=gameScreen==null?Screen.AllScreens.FirstOrDefault(s=>!s.Primary):Screen.AllScreens.FirstOrDefault(s=>s.DeviceName!=gameScreen.DeviceName);
            if(settingsScreen!=null){window.StartPosition=FormStartPosition.Manual;var area=settingsScreen.WorkingArea;window.Location=new Point(area.Left+(area.Width-window.Width)/2,area.Top+(area.Height-window.Height)/2);}
            viewer=new MatchViewer(id=>{settings.AutoMatch=false;settings.LiveMatchId=id;SettingsManager.Save(settings);autoError=null;RestartLive();ShowViewer(id);});
            window.ViewMatchRequested+=ShowViewer;
            window.ReconnectRequested+=id=>{if(!state.Demo&&selectedMatch==id){autoError=null;RestartLive();}};
            window.EndSessionRequested+=EndSession;
            left=new OverlayRenderer(true,images);right=new OverlayRenderer(false,images);widgets.Add(left);widgets.Add(right);
            hud=new HudOverlay(hudAdvice);widgets.Add(hud);for(int i=0;i<3;i++){mapWidgets[i]=new HudOverlay(hudAdvice,i+3);widgets.Add(mapWidgets[i]);}for(int i=0;i<6;i++)handles[i]=new LayoutHandle(i);
            tray=new NotifyIcon { Text="Deadlock Helper by kvintin · v"+Application.ProductVersion,Icon=Design.AppIcon,Visible=true };
            var menu=new ContextMenuStrip(); menu.Items.Add(L.T("Настройки"),null,(s,e)=>Open());menu.Items.Add(L.Choose("Counter Items","Контрпредметы"),null,(s,e)=>OpenCounterDetails());menu.Items.Add(L.T("Последняя сводка"),null,(s,e)=>{if(lastSummary!=null)ShowSavedSummary(lastSummary);else Process.Start("explorer.exe",SettingsManager.Folder);}); menu.Items.Add(L.T("Скрыть / показать"),null,(s,e)=>{hidden=!hidden;Refresh();});menu.Items.Add(L.T("Выход"),null,(s,e)=>Application.Exit());tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>Open();
            hotkey.Toggle+=()=>{hidden=!hidden;Refresh();};hotkey.TogglePart+=part=>{settings.TogglePart(part);SettingsManager.Save(settings);window.SyncVisibility();Refresh();};Changed();
            menu.Items.Insert(1,new ToolStripMenuItem(L.Choose("Match viewer","Просмотр матча"),null,(s,e)=>ShowViewer(selectedMatch)));
            menu.Items.Insert(2,new ToolStripMenuItem(L.Choose("End session and show report","Завершить сеанс и показать сводку"),null,(s,e)=>EndSession()));
#if TEST_FIXTURES
            if(args.Contains("--demo")) window.SetDemoCheck(true);
#endif
            if(args.Contains("--diagnostics")) settings.Diagnostics=true;
            int at=Array.IndexOf(args,"--exit-after");if(at>=0 && at+1<args.Length)int.TryParse(args[at+1],out exitSeconds);
            pulse.Tick+=(s,e)=>Tick();pulse.Start();
            if(!args.Contains("--minimized")) window.Show();
            if(args.Contains("--viewer"))ShowViewer(settings.LiveMatchId);
            Application.ApplicationExit+=(s,e)=>Cleanup();
        }
        void Open() { window.Show();window.WindowState=FormWindowState.Normal;window.Activate(); }
        void OpenArchiveProfile(long account,string name,int hero,Action restored){
            int origin=window.SelectedPage;
            window.SelectPage(6);window.Scout.OpenHistorical(account,name,hero,()=>{window.SelectPage(origin);restored();},
                origin==9?L.Choose("← Player search","← Поиск игроков"):origin==10?L.Choose("← My profile","← Мой профиль"):L.Choose("← Match history","← История матчей"),30);
        }
        CancellationTokenSource historicalLookup;
        void OpenHistoricalMatch(long match){OpenHistoricalMatch(match,false);}
        async void OpenHistoricalMatch(long match,bool replay){
            if(match<=0)return;
            if(historicalLookup!=null)historicalLookup.Cancel();
            var task=new CancellationTokenSource();historicalLookup=task;var token=task.Token;
            ArchiveMatch result=null;
            try{
                result=await Task.Run(()=>{
                    var saved=archive.CachedDetails(match)??archive.LoadLocal(token).FirstOrDefault(m=>m.Id==match);
                    if(saved!=null||!settings.Scout.Network)return saved;
                    return archive.Details(match,token);
                },token);
            }catch(OperationCanceledException){}
            catch(Exception){}
            finally{
                bool active=historicalLookup==task;
                if(active)historicalLookup=null;
                task.Dispose();
                if(active&&!closing){
                    if(result!=null)ShowSavedSummary(result.Summary,replay);
                    else window.Notify(L.Choose("No saved or public records for this match","Нет сохранённых или публичных записей этого матча"));
                }
            }
        }
        SummaryWindow CreateSummary(MatchSummary summary){
            return new SummaryWindow(summary,memory,(report,player)=>{
                profileReturnWindow=report;report.Hide();window.SelectPage(6);Open();
                window.Scout.OpenHistorical(player.AccountId,player.Name,player.Hero,()=>{
                    if(profileReturnWindow==report)profileReturnWindow=null;
                    if(!report.IsDisposed){report.Show();report.Activate();}
                });
            },settings);
        }
        SummaryWindow savedSummaryWindow,alternateSummaryWindow,profileReturnWindow;
        void ShowSavedSummary(MatchSummary summary){ShowSavedSummary(summary,false);}
        void ShowSavedSummary(MatchSummary summary,bool replay){
            if(summaryWindow!=null&&!summaryWindow.IsDisposed&&lastSummary==summary){if(replay)summaryWindow.Center.OpenReplay();summaryWindow.Show();summaryWindow.Activate();return;}
            bool alternate=savedSummaryWindow!=null&&savedSummaryWindow==profileReturnWindow&&savedSummaryWindow.MatchId!=summary.MatchId;
            var target=alternate?alternateSummaryWindow:savedSummaryWindow;
            if(target==null||target.IsDisposed)target=CreateSummary(summary);
            else if(target.MatchId!=summary.MatchId||target!=profileReturnWindow)target.UpdateSummary(summary);
            if(alternate)alternateSummaryWindow=target;else savedSummaryWindow=target;
            if(replay)target.Center.OpenReplay();
            target.Show();target.Activate();
        }
        void OpenCounterDetails(){OpenCounterDetails(0,0);}
        void OpenCounterDetails(long account,int hero){if(counterWindow==null||counterWindow.IsDisposed)counterWindow=new CounterAdviceWindow(hudAdvice,settings,()=>SettingsManager.Save(settings));counterWindow.ShowCategory(account,hero);if(!counterWindow.Visible){if(window.Visible)counterWindow.Show(window);else counterWindow.Show();}counterWindow.Activate();}
        void ShowViewer(long id){viewer.SelectMatch(id);viewer.Show();viewer.WindowState=FormWindowState.Normal;Refresh();}
        void Changed() { ownDetector.Enabled=settings.AutoMatch&&!state.Demo;cursorWasInteractive=false;L.Language=settings.Language;if(tray!=null&&tray.ContextMenuStrip!=null)foreach(ToolStripItem item in tray.ContextMenuStrip.Items)item.Text=L.ToLanguage(item.Text);if(appliedLanguage!=settings.Language){appliedLanguage=settings.Language;foreach(Form form in Application.OpenForms){L.Apply(form);var report=form as SummaryWindow;if(report!=null)report.Localize();}}string keys=settings.Hotkey+":"+string.Join(",",settings.PartHotkeys);if(registeredKeys!=keys){hotkeyOk=hotkey.Register(settings.Hotkey,settings.PartHotkeys);registeredKeys=keys;}
            if(!state.Demo&&detector==null){if(settings.AutoMatch)settings.LiveMatchId=0;var d=new AutoMatchDetector();detector=d;d.MatchChanged+=id=>{lock(gate){if(ReferenceEquals(detector,d))detectedMatch=id;}};d.Status+=message=>{lock(gate)detectorError=message;};d.ClockRead+=(id,seconds)=>{lock(gate){if(ReferenceEquals(detector,d)){clockMatch=id;clockSeconds=seconds;clockRead=DateTime.UtcNow;}}};d.ViewRead+=(id,text)=>{lock(gate){if(ReferenceEquals(detector,d)){viewedMatch=id;viewedName=text;}}};}
            if(state.Demo&&detector!=null){detector.Dispose();detector=null;lock(gate)detectedMatch=null;}
            if((selectedMatch!=settings.LiveMatchId||localMode&&!settings.AutoMatch)&&!state.Demo){FinishSummary(L.T("Переход к другому матчу / отключение"));RestartLive();} Refresh(); }
        void RestartLive() {
            localMode=false;latestLocal=null;localIdle=DateTime.MinValue;
            lock(gate){clockMatch=0;clockRead=DateTime.MinValue;}
            if(mapEvents!=null){mapEvents.Dispose();mapEvents=null;}
            if(real!=null){real.Dispose();real=null;}state.Reset();summaryIssued=false;matchCompleted=false;finalApplied=false;summaryWindow=null;selectedMatch=settings.LiveMatchId;
            lock(gate)pendingReal=null;
            if(selectedMatch>0){var connector=new LiveBroadcastConnector(selectedMatch);real=connector;connector.SnapshotData+=packet=>{lock(gate){if(!closing&&ReferenceEquals(real,connector)&&LiveRoster.NewerPacket(pendingReal,packet))pendingReal=packet;}};connector.Start();mapEvents=new MapEvents(selectedMatch);mapEvents.Start();}
        }
#if TEST_FIXTURES
        void SetDemo(bool on) {
            localMode=false;latestLocal=null;lock(gate)pendingLocal=null;
            if(mapEvents!=null){mapEvents.Dispose();mapEvents=null;}
            if(demo!=null){demo.Dispose();demo=null;} lock(gate){pendingDemo=null;pendingReal=null;} state.Reset(); state.Demo=on;
            if(real!=null){real.Dispose();real=null;}
            if(on){demo=new DemoConnector();demo.Snapshot+=json=>{lock(gate)pendingDemo=json;};demo.Start();}
            else RestartLive();
            Changed();Refresh();
        }
#endif
        void Tick() {
            LiveDiagnostics.Enabled=settings.LiveValidationDiagnostics;localSource.Enabled=settings.AutoMatch&&!state.Demo;
            HandleLocal();
            ownDetector.Enabled=settings.AutoMatch&&!state.Demo&&!localMode;
            long? detected;string error;lock(gate){detected=detectedMatch??ownDetectedMatch;detectedMatch=null;ownDetectedMatch=null;error=detectorError;detectorError=null;}
            if(!state.Demo&&!localMode&&settings.AutoMatch&&detected.HasValue&&detected.Value!=selectedMatch){FinishSummary(detected.Value==0?L.T("Выход из матча обнаружен"):L.T("Переход к следующему матчу"));autoError=null;settings.LiveMatchId=detected.Value;SettingsManager.Save(settings);RestartLive();}
            if(error!=null&&selectedMatch<=0){state.SourceStatus=error;autoError=error;}
            Dictionary<string,object> packet;
            lock(gate){
                packet=pendingReal;pendingReal=null;
#if TEST_FIXTURES
                if(state.Demo)packet=pendingDemo==null?null:Json.Obj(pendingDemo);
                pendingDemo=null;
#endif
            }
            if(!matchCompleted&&!localMode&&packet!=null)try{state.Apply(packet,DateTime.UtcNow);}catch(Exception e){Log.Write("Invalid snapshot",e);state.Healthy=false;state.SourceStatus=L.T("Ошибка формата данных");}
            var map=mapEvents!=null?mapEvents.Snapshot(DateTime.UtcNow,state.GameTick):new MapSnapshot();
            if(localMode&&latestLocal!=null){map=LocalSnapshot.Map(latestLocal);map.Fresh=(DateTime.UtcNow-localRead).TotalSeconds<2;if(map.Fresh&&!map.Paused&&map.Seconds.HasValue)map.Seconds+=(DateTime.UtcNow-localRead).TotalSeconds;}
            lock(gate){if(!localMode&&clockMatch==selectedMatch&&(DateTime.UtcNow-clockRead).TotalSeconds<12){map.Seconds=clockSeconds+(map.Paused?0:(DateTime.UtcNow-clockRead).TotalSeconds);map.ScreenClock=true;map.Fresh=true;}}
            map.Seconds=displayClock.Update(state.MatchId,map.Seconds,map.Paused,DateTime.UtcNow);
            var localAccount=PlayerInsightEngine.AccountId(localSteamId);if(localMode&&latestLocal!=null)state.ResolveLocalPerspective(localAccount,Json.Flag(latestLocal,"spectator"));var own=state.KnownRoster.FirstOrDefault(p=>p.Local||localAccount>0&&p.AccountId==localAccount);state.ViewedHeroId=own==null?0:own.Hero;
            if(detector!=null){detector.Suspended=localMode||settings.EditLayout||!settings.ScreenRecognition||(!settings.AutoMatch&&viewer.Visible);detector.ReadViewEnabled=own==null&&settings.ShowItems;}
            lock(gate){if(own==null&&viewedMatch==selectedMatch){var viewed=ViewedHero.Match(state,viewedName);if(viewed!=null)state.ViewedHeroId=viewed.Hero;}}
            if(localMode&&latestLocal!=null&&state.Spectator)state.ViewedHeroId=(int)(Json.Number(latestLocal,"viewed_hero")??0);
            if(localMode&&(memorySequence!=state.Sequence||memorySession!=state.Session||memoryWinner!=state.WinningTeam)){
                memorySequence=state.Sequence;memorySession=state.Session;memoryWinner=state.WinningTeam;memory.Observe(state,DateTime.UtcNow);
            }
            scout.ObserveState(state);
            map.Ended|=matchCompleted;
            if(!localMode&&!finalApplied&&finalMonitor.Update(state,map)){
                if(!summaryIssued)FinishSummary(L.T("Матч завершён · итоговые данные"));
                else {lastSummary=MatchSummary.Capture(state,L.T("Матч завершён · итоговые данные"));lastSummary.Source="public-broadcast-with-metadata";try{lastSummary.Save();}catch(Exception e){Log.Write("Final summary save",e);}if(summaryWindow!=null&&!summaryWindow.IsDisposed)summaryWindow.UpdateSummary(lastSummary);}
                finalApplied=true;StopCompletedMatch();
            }else if(map.Ended&&!matchCompleted){FinishSummary(localMode?L.Choose("Match completed · local statistics","Матч завершён · локальная статистика"):L.T("Матч завершён · ожидаем итоговые данные"),true);StopCompletedMatch(localMode);}
            var publicReport=lateReport.Poll(DateTime.UtcNow,settings.Scout.Network);
            if(publicReport!=null){
                try{publicReport.Save();}catch(Exception e){Log.Write("Public final report save",e);}
                if(lastSummary!=null&&lastSummary.MatchId==publicReport.MatchId&&lastSummary.Captured==publicReport.OriginalCapture){
                    lastSummary=publicReport;
                    if(summaryWindow!=null&&!summaryWindow.IsDisposed)summaryWindow.UpdateSummary(publicReport);
                }
            }
            hud.Map=map;foreach(var widget in mapWidgets)widget.Map=map;if(!viewer.Visible||counterWindow!=null&&!counterWindow.IsDisposed&&counterWindow.Visible)hudAdvice.Update(state,map,settings);if(counterWindow!=null&&!counterWindow.IsDisposed&&counterWindow.Visible&&DateTime.UtcNow>=nextCounterRefresh){nextCounterRefresh=DateTime.UtcNow.AddMilliseconds(200);counterWindow.RefreshAdvice();}
            if(window.Scout.Visible){int revision=hudAdvice.Revision;if(revision!=scoutAdviceRevision){scoutAdviceRevision=revision;window.Scout.Invalidate();}}
            Refresh();
            if(settings.Diagnostics && (DateTime.UtcNow-diagnostic).TotalSeconds>=30) {
                diagnostic=DateTime.UtcNow;using(var p=Process.GetCurrentProcess())Log.Write(string.Format("Resources mode={0} workingSetMB={1:F1} privateMB={2:F1} cpuSeconds={3:F3} handles={4} paints={5}",state.Demo?"demo":"live",p.WorkingSet64/1048576.0,p.PrivateMemorySize64/1048576.0,p.TotalProcessorTime.TotalSeconds,p.HandleCount,left.PaintCount+right.PaintCount));
            }
            if(exitSeconds>0 && life.Elapsed.TotalSeconds>=exitSeconds) Application.Exit();
        }
        void HandleLocal(){
            Dictionary<string,object> raw;lock(gate){raw=pendingLocal;pendingLocal=null;}
            if(!settings.AutoMatch||state.Demo||raw==null)return;
            string rawSession=Json.Str(raw,"session");var rawSequence=Json.Number(raw,"sequence");if(rawSequence.HasValue){if(rawSession==lastLocalSession&&rawSequence<=lastLocalSequence){LiveDiagnostics.Rejected("local");return;}lastLocalSession=rawSession;lastLocalSequence=rawSequence.Value;}
            scout.Observe(raw);
            string kind=Json.Str(raw,"kind");
            if(kind=="unavailable"){if(localMode){state.Healthy=false;state.SourceStatus=L.Choose("Local source unavailable · reconnecting","Локальный источник недоступен · переподключение");}return;}
            if(kind=="idle"||(kind=="snapshot"&&Json.Number(raw,"match_id")==0)){
                if(!localMode)return;if(localIdle==DateTime.MinValue)localIdle=DateTime.UtcNow;
                if((DateTime.UtcNow-localIdle).TotalSeconds<1)return;
                FinishSummary(L.Choose("Left match · last local data","Выход из матча · последние локальные данные"));
                state.Reset();latestLocal=null;selectedMatch=0;settings.LiveMatchId=0;matchCompleted=false;return;
            }
            if(localMode&&Json.Number(raw,"match_id")==selectedMatch&&LocalSnapshot.Ended(Json.Str(raw,"phase"))&&LocalSnapshot.Packet(raw)==null){
                state.WinningTeam=(int?)Json.Number(raw,"winner")??state.WinningTeam;
                FinishSummary(L.Choose("Match completed · last local statistics","Матч завершён · последние локальные показатели"),true);StopCompletedMatch(true);latestLocal=null;return;
            }
            var packet=LocalSnapshot.Packet(raw);if(packet==null)return;localIdle=DateTime.MinValue;
            long id=Json.Number(raw,"match_id").Value;
            if(!localMode||id!=selectedMatch){
                if(id!=selectedMatch)FinishSummary(L.Choose("Changed match","Переход к другому матчу"));
                if(real!=null){real.Dispose();real=null;}if(mapEvents!=null){mapEvents.Dispose();mapEvents=null;}
                lock(gate)pendingReal=null;state.Reset();summaryIssued=false;matchCompleted=false;finalApplied=false;summaryWindow=null;
                selectedMatch=id;settings.LiveMatchId=id;localMode=true;autoError=null;
                Log.Write("Local source connected: match="+id+" players="+(Json.Get(raw,"players") as object[]??new object[0]).Length);
            }
            if(!matchCompleted){var stamp=DateTime.UtcNow;if(!state.Apply(packet,stamp))return;latestLocal=raw;localRead=stamp;state.WinningTeam=(int?)Json.Number(raw,"winner");var seconds=LocalSnapshot.Number(raw,"seconds");if(seconds.HasValue)state.DurationSeconds=(long)Math.Max(0,seconds.Value);}
        }
        void FinishSummary(string reason,bool completed=false){
            if(state.Demo||summaryIssued||state.Players.Count==0)return;
            summaryIssued=true;lastSummary=MatchSummary.Capture(state,reason);lastSummary.Source=localMode?"local-capture":"public-broadcast";
            if(localMode&&latestLocal!=null){
                lastSummary.Mode=(int)(Json.Number(latestLocal,"match_mode")??0);
                lastSummary.MatchStartUnix=Json.Number(latestLocal,"match_start_unix");
            }
            lastSummary.ResultIsAbandoned=!completed&&!lastSummary.WinningTeam.HasValue;
            if(completed)lastSummary.RecordedPhase="PostGame";
            try{lastSummary.Save();}catch(Exception e){Log.Write("Summary save",e);}
            if(localMode&&!lastSummary.ResultIsAbandoned&&lastSummary.OwnerAccount>0)SaveArchive(lastSummary);
            if(settings.ShowSummary){summaryWindow=CreateSummary(lastSummary);summaryWindow.Show();}
        }
        async void SaveArchive(MatchSummary summary){
            try{await Task.Run(()=>archive.Record(summary));if(!closing&&!window.IsDisposed)archiveWorkspace.LocalChanged();}
            catch(Exception e){Log.Write("Match archive save",e);}
        }
        void StopCompletedMatch(bool verifyLocal=false){if(verifyLocal&&settings.Scout.Network&&lastSummary!=null&&lastSummary.MatchId==state.MatchId)lateReport.Queue(lastSummary,DateTime.UtcNow);if(LiveDiagnostics.Enabled)LiveDiagnostics.Event("lifecycle","completed match="+LiveDiagnostics.Match(state.MatchId));matchCompleted=true;state.Phase="PostGame";if(real!=null){real.Dispose();real=null;}if(mapEvents!=null){mapEvents.Dispose();mapEvents=null;}lock(gate)pendingReal=null;}
        void EndSession(){
            if(state.Demo||state.Players.Count==0)return;
            FinishSummary(L.Choose("Session ended · last received data","Сеанс завершён · последние полученные данные"));
            StopCompletedMatch();Refresh();
        }
        void Refresh() {
            if(closing)return;
            ExpireAccount();
            viewer.UpdateState(state,selectedMatch,finalApplied);
            // Limit layered surface updates to 4 Hz while the
            // player is using a menu; never freeze newly available widgets indefinitely.
            bool interactive=!state.Demo&&!settings.EditLayout&&Native.CursorInteraction();
            if(!viewer.Visible&&interactive&&cursorWasInteractive&&state.Active&&settings.Enabled&&!hidden&&(left.Visible||right.Visible)&&DateTime.UtcNow<nextMenuPaint)return;
            cursorWasInteractive=interactive;if(interactive)nextMenuPaint=DateTime.UtcNow.AddMilliseconds(250);
            Rectangle bounds=state.Demo?Screen.PrimaryScreen.Bounds:state.Active&&settings.Enabled&&!hidden?Native.OverlayGameBounds():Rectangle.Empty;
            if(!bounds.IsEmpty)lastGameBounds=bounds;else if(state.Active)bounds=lastGameBounds;
            if(settings.EditLayout)bounds=lastGameBounds.IsEmpty?Screen.PrimaryScreen.Bounds:lastGameBounds;bool show=!viewer.Visible&&(settings.EditLayout||(settings.Enabled&&!hidden&&state.Active&&!bounds.IsEmpty));
            // A transport outage is displayed briefly, then hidden because match lifetime is unknown.
            // Preserve the panels across Alt+Tab; stale values are rendered as unknown.
            widgets.Refresh(state,settings,bounds,show);Form[] forms={left,right,hud,mapWidgets[0],mapWidgets[1],mapWidgets[2]};for(int i=0;i<6;i++)handles[i].Update(settings,bounds,forms[i].Bounds);
            string text=state.Demo?L.T("ДЕМО · данные сгенерированы"):settings.AutoMatch&&selectedMatch<=0&&autoError!=null?autoError:settings.AutoMatch&&settings.LiveMatchId==0?L.T("Автоопределение: откройте матч в Deadlock"):state.SourceStatus;
            if(state.Active&&!state.LocalTeam.HasValue&&!state.Spectator)text+=L.T("\nОжидание определения вашей команды");
            else text+="\n"+(hidden?L.T("Скрыто горячей клавишей"):state.Active?L.T("Матч: ")+state.MatchId:L.T("Ожидание начала матча"));
            if(!hotkeyOk)text=L.T("Горячая клавиша занята — выберите другую.\n")+text;
            window.SetStatus(text);
        }
        void Cleanup() {
            if(historicalLookup!=null)historicalLookup.Cancel();
            if(!closing)memory.Flush();
#if TEST_FIXTURES
            if(demo!=null){demo.Dispose();demo=null;}
#endif
            if(closing)return;closing=true;CancelSteam();scout.Dispose();localSource.Dispose();ownDetector.Dispose();foreach(var handle in handles)handle.Dispose();if(counterWindow!=null)counterWindow.Dispose();if(savedSummaryWindow!=null)savedSummaryWindow.Dispose();if(alternateSummaryWindow!=null)alternateSummaryWindow.Dispose();if(summaryWindow!=null)summaryWindow.Dispose();hudAdvice.Dispose();if(mapEvents!=null)mapEvents.Dispose();advisor.Dispose();pulse.Stop();pulse.Dispose();if(detector!=null)detector.Dispose();if(real!=null)real.Dispose();hotkey.Dispose();tray.Visible=false;var menu=tray.ContextMenuStrip;tray.Dispose();menu.Dispose();widgets.Dispose();images.Dispose();viewer.Dispose();window.Dispose();
        }
        protected override void Dispose(bool disposing) { if(disposing)Cleanup();base.Dispose(disposing); }
    }
}















