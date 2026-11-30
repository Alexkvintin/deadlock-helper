using System;
using System.Diagnostics;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;

namespace DeadlockOverlay {
    public sealed class SettingsWindow : Form {
        public event Action<long> ReconnectRequested;
        public event Action<long> ViewMatchRequested;
        public event Action EndSessionRequested;
        public event Action CounterDetailsRequested;
        public readonly ScoutView Scout=new ScoutView();
        readonly Button steamButton=new Button{AutoSize=false,Width=204,Height=38,TextAlign=ContentAlignment.MiddleCenter};
        readonly Button localAccountButton=new Button{Width=204,Height=27,Visible=false};
        readonly PopupMenu accountPopup;
        public ArchiveWorkspace Archive{get;private set;}
        public int SelectedPage{get{return selectedPage;}}
        public event Action SteamMenu;
        internal event Action AccountLanguageChanged;
        readonly System.Collections.Generic.List<Action> scoutTranslations=new System.Collections.Generic.List<Action>();
        readonly Settings settings;
        readonly Action changed;
        readonly Action<bool> demo;
        CheckBox layoutCheck;
        CheckBox compactCards;
#if WEBVIEW2
        CheckBox nativeProfileCheck;
#endif
#if TEST_FIXTURES
        CheckBox demoCheck;
#endif
        protected override bool ShowWithoutActivation{get{return true;}}
        readonly Panel pageHost=new Panel();
        readonly SettingsPage[] pages=new SettingsPage[16];
        internal const int CountersPage=15;
        internal CounterAdvicePanel CounterPanel { get; private set; }
        bool starting=true; int page=0,selectedPage=0;
        readonly WorkspaceNavigation navigation=new WorkspaceNavigation();
        readonly Label pageTitle=new Label();
        readonly Panel header=new Panel();
        readonly FlowLayoutPanel categories=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(16,0,8,5),BackColor=Theme.Background};
        int settingCategory=7;
        OverlayPreview preview;readonly System.Collections.Generic.Dictionary<int,CheckBox> partChecks=new System.Collections.Generic.Dictionary<int,CheckBox>();
        readonly SceneBackdrop scene=new SceneBackdrop();
        readonly ShellScenePreview scenePreview;
        readonly Label liveStatus=new Label{AutoEllipsis=true,ForeColor=Theme.Green,BackColor=Color.Transparent};
        readonly WorkspaceInput quickSearchFrame=new WorkspaceInput("Player search");
        Action fitSearch;
        readonly Timer noticeTimer=new Timer{Interval=3600};
        readonly Label notice=new Label{Visible=false,AutoEllipsis=true,BackColor=WorkspaceSkin.Elevated,ForeColor=WorkspaceSkin.Teal,
            TextAlign=ContentAlignment.MiddleLeft,Padding=new Padding(12,0,12,0),AccessibleRole=AccessibleRole.StatusBar};
        internal void Notify(string text){
            if(IsDisposed)return;
            int height=(int)(38*DeviceDpi/96f);
            int width=Math.Min(ClientSize.Width-24,(int)(400*DeviceDpi/96f));
            notice.SetBounds(ClientSize.Width-width-12,ClientSize.Height-height-12,width,height);
            notice.Text=text;notice.Visible=true;notice.BringToFront();
            noticeTimer.Stop();noticeTimer.Start();
        }
        string[] PageNames{get{return new[]{L.Choose("General","Общие"),L.Choose("Overlay","Оверлей"),L.Choose("Statistics","Статистика"),L.Choose("Appearance","Внешний вид"),L.Choose("Hotkeys","Горячие клавиши"),L.Choose("About","О программе"),"Scout",L.Choose("Settings","Настройки"),L.Choose("Match History","История матчей"),L.Choose("Player Search","Поиск игроков"),L.Choose("My Profile","Мой профиль"),L.Choose("Player tags","Метки игроков"),L.Choose("Party detection","Определение пати"),L.Choose("Privacy & data","Данные и приватность"),L.Choose("Performance","Производительность"),"Counter Items"};}}
        void Add(Control c){pages[page].AddSetting(c);}
        public void SelectPage(int index){
            if(index<0||index>=pages.Length)return;
            bool archive=index>=8&&index<=10;
            bool config=index==3||index==7||index>=11&&index<CountersPage;
            if(config)settingCategory=index;
            int host=archive?8:index;
            SuspendLayout();selectedPage=index;pageTitle.Visible=index!=6;categories.Visible=config;
            pageHost.SuspendLayout();
            for(int i=0;i<pages.Length;i++)pages[i].Visible=i==host;
            pages[host].BringToFront();pages[host].PerformLayout();if(archive&&Archive!=null)Archive.Select(index);
            pageHost.ResumeLayout(true);pageTitle.Text=config?PageNames[7]:PageNames[index];
            var names=PageNames;
            foreach(WorkspaceNavButton button in navigation.Controls){
                int target=(int)button.Tag;
                if(button.Text!=names[target])button.Text=names[target];
                button.Active=target==index||target==7&&config;
            }
            foreach(Control c in categories.Controls){int target=(int)c.Tag;c.Text=target==7?"Scout":PageNames[target];c.BackColor=target==index?Theme.SurfaceRaised:Theme.Card;c.ForeColor=target==index?Theme.Gold:Theme.Ink;}
            if(preview!=null){preview.Visible=index==1;preview.Width=Math.Max(300,Math.Min(700,ClientSize.Width/2));preview.Invalidate();}
            FitScenePreview();ResumeLayout(true);FitNavigation();if(fitSearch!=null)fitSearch();
        }
        void FitScenePreview(){
            if(scenePreview==null)return;
            scenePreview.ShowSample=selectedPage==3;
            scenePreview.Width=Math.Max(240,Math.Min(400,ClientSize.Width/3));
            scenePreview.Visible=(selectedPage==0||selectedPage==3)&&ClientSize.Width>=940*DeviceDpi/96;
            scenePreview.Invalidate();
        }
        public void AttachArchive(ArchiveWorkspace archive){
            Archive=archive;archive.VisualSettings=settings;archive.CardDensityChanged+=compact=>compactCards.Checked=compact;
            pages[8].Controls.Add(archive);archive.BringToFront();
        }
        internal void AttachCounters(HudAdvice advice){
            CounterPanel=new CounterAdvicePanel(advice,settings,Save);
            pages[CountersPage].Controls.Add(CounterPanel);
            CounterPanel.BringToFront();
        }
        public void SetSteamCaption(string caption,Image image){var old=steamButton.Image;steamButton.Image=image;steamButton.Text=caption;steamButton.ImageAlign=caption.Length==0?ContentAlignment.MiddleCenter:ContentAlignment.MiddleLeft;steamButton.AccessibleName=caption.Length==0?L.Choose("Sign in through Steam","Войти через Steam"):caption;if(old!=null)old.Dispose();}
        public PopupMenu SteamCommands(){accountPopup.Reset();return accountPopup;}
        public void ShowSteamMenu(){accountPopup.Show(steamButton,new Point(0,steamButton.Height),true);}
        public event Action UseLocalAccount;
        public void SetLocalAccountChoice(bool visible){
            localAccountButton.Text=L.Choose("Choose local profile","Локальный профиль");
            localAccountButton.Visible=visible;
        }
        void FitNavigation(){
            int count=navigation.Controls.Count;
            if(count==0)return;
            float dpi=DeviceDpi/96f;
            int available=Math.Max(1,navigation.ClientSize.Height-navigation.Padding.Vertical);
            int gap=Math.Min((int)(4*dpi),available/(count*6));
            int height=Math.Max(1,Math.Min((int)(43*dpi),available/count-gap));
            int width=Math.Max(1,navigation.ClientSize.Width-navigation.Padding.Horizontal);
            navigation.SuspendLayout();
            try{
                foreach(Control button in navigation.Controls){
                    if(button.Size.Width!=width||button.Size.Height!=height)button.Size=new Size(width,height);
                    if(button.Margin.Bottom!=gap)button.Margin=new Padding(0,0,0,gap);
                }
            }finally{navigation.ResumeLayout(true);}
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);Design.Fit(this);FitNavigation();}
        protected override void Dispose(bool disposing){if(disposing){noticeTimer.Dispose();if(accountPopup!=null)accountPopup.Dispose();scene.Dispose();if(steamButton.Image!=null){steamButton.Image.Dispose();steamButton.Image=null;}}base.Dispose(disposing);}
        protected override void OnPaintBackground(PaintEventArgs e){
            scene.Paint(e.Graphics,ClientRectangle,settings,"background");
        }

        public SettingsWindow(Settings settings,Action changed,Action<bool> demo) {
            this.settings=settings; this.changed=changed; this.demo=demo;accountPopup=new PopupMenu(this);scenePreview=new ShellScenePreview(settings);
            Scout.VisualSettings=settings;
#if WEBVIEW2
            Scout.UseNativeProfile=()=>nativeProfileCheck.Checked=true;
#endif
            L.Language=settings.Language;ItemPresentation.Configure(settings);
            Text="Deadlock Helper by kvintin · v"+Application.ProductVersion; Size=new Size(1320,880); MinimumSize=new Size(860,560); Icon=Design.AppIcon; StartPosition=FormStartPosition.CenterScreen;
            SetStyle(ControlStyles.ResizeRedraw|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);BackColor=Theme.Background; ForeColor=Theme.Ink; Font=new Font("Segoe UI",10.5f);
            AutoScaleDimensions=new SizeF(96,96); AutoScaleMode=AutoScaleMode.Dpi;
            pageHost.Dock=DockStyle.Fill;pageHost.BackColor=Color.FromArgb(16,24,29);
            for(int i=0;i<pages.Length;i++){pages[i]=new SettingsPage{Dock=DockStyle.Fill,Visible=false,VisualSettings=settings};pageHost.Controls.Add(pages[i]);}
            header.Dock=DockStyle.Top;header.Height=86;header.BackColor=Color.Transparent;
            var title=new Label{Text="Deadlock Helper",Font=new Font("Palatino Linotype",24,FontStyle.Regular),ForeColor=Theme.Gold,AutoSize=true,Location=new Point(71,12),BackColor=Color.Transparent};header.Controls.Add(title);
            var emblem=new PictureBox{Image=Icon.ToBitmap(),BackColor=Color.Transparent,SizeMode=PictureBoxSizeMode.Zoom,Size=new Size(42,42),Location=new Point(20,21)};
            emblem.Disposed+=(s,e)=>emblem.Image.Dispose();header.Controls.Add(emblem);
            liveStatus.SetBounds(74,54,282,22);header.Controls.Add(liveStatus);
            steamButton.Anchor=AnchorStyles.Right|AnchorStyles.Top;steamButton.Location=new Point(Math.Max(0,header.Width-224),11);steamButton.Text="Steam ▾";steamButton.Click+=(s,e)=>{if(SteamMenu!=null)SteamMenu();};header.Controls.Add(steamButton);header.Resize+=(s,e)=>steamButton.Left=Math.Max(0,header.ClientSize.Width-steamButton.Width-20);WorkspaceSkin.ButtonStyle(steamButton);
            localAccountButton.Location=new Point(steamButton.Left,steamButton.Bottom+1);
            steamButton.LocationChanged+=(s,e)=>localAccountButton.Location=new Point(steamButton.Left,steamButton.Bottom+1);
            localAccountButton.Click+=(s,e)=>{if(UseLocalAccount!=null)UseLocalAccount();};
            header.Controls.Add(localAccountButton);WorkspaceSkin.ButtonStyle(localAccountButton);localAccountButton.Height=30;
            var quickSearch=quickSearchFrame.Field;quickSearch.MaxLength=160;
            var find=new Label{AutoSize=true,ForeColor=Theme.Gold,BackColor=Color.Transparent};
            Action searchLabels=()=>{find.Text=L.Choose("FIND PLAYER","ПОИСК ИГРОКА");quickSearch.AccessibleName=L.Choose("Quick player search","Быстрый поиск игрока");};
            scoutTranslations.Add(searchLabels);searchLabels();header.Controls.Add(find);header.Controls.Add(quickSearchFrame);
            fitSearch=()=>{
                int margin=Math.Max(12,(int)(20*DeviceDpi/96f));
                int width=Math.Min((int)(317*DeviceDpi/96f),Math.Max(90,(steamButton.Left-(int)(310*DeviceDpi/96f)-2*margin)));
                quickSearchFrame.SetBounds(steamButton.Left-margin-width,36,width,(int)(36*DeviceDpi/96f));
                find.Location=new Point(quickSearchFrame.Left,17);
                quickSearchFrame.Visible=find.Visible=selectedPage!=9&&quickSearchFrame.Left>title.Right+margin;
            };
            header.Resize+=(s,e)=>fitSearch();
            quickSearch.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter&&Archive!=null){SelectPage(9);Archive.SetQuery(quickSearch.Text.Trim());e.SuppressKeyPress=true;}};
            navigation.Dock=DockStyle.Left;navigation.Width=168;navigation.FlowDirection=FlowDirection.TopDown;navigation.WrapContents=false;navigation.Padding=new Padding(12,13,10,0);navigation.SizeChanged+=(s,e)=>FitNavigation();
            foreach(int target in new[]{6,CountersPage,8,9,10,0,1,2,4,7,5}){var b=new WorkspaceNavButton(target){Text=PageNames[target],Tag=target,Width=146,Height=43};b.Click+=(a,e)=>SelectPage(target==7?settingCategory:target);navigation.Controls.Add(b);}
            foreach(int target in new[]{3,7,11,12,13,14}){var b=new Button{Tag=target,AutoSize=true,Height=35,UseMnemonic=false};b.Click+=(s,e)=>SelectPage(target);WorkspaceSkin.ButtonStyle(b);categories.Controls.Add(b);}
            preview=new OverlayPreview(settings){Dock=DockStyle.Right,Width=530};
            pageTitle.BackColor=WorkspaceSkin.Solid;pageTitle.Dock=DockStyle.Top;pageTitle.Height=62;pageTitle.Font=new Font("Palatino Linotype",22,FontStyle.Regular);pageTitle.Padding=new Padding(24,12,0,0);pageTitle.ForeColor=WorkspaceSkin.Text;
            var content=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Background};content.Controls.Add(pageHost);content.Controls.Add(scenePreview);content.Controls.Add(categories);content.Controls.Add(pageTitle);Controls.Add(content);Controls.Add(preview);Controls.Add(navigation);Controls.Add(header);Controls.Add(notice);notice.Anchor=AnchorStyles.Bottom|AnchorStyles.Right;
            noticeTimer.Tick+=(s,e)=>{noticeTimer.Stop();notice.Visible=false;};
            Resize+=(a,e)=>{FitNavigation();FitScenePreview();preview.Visible=selectedPage==1;preview.Width=Math.Max(340,Math.Min(700,ClientSize.Width/2));};
            var language=new ArchiveFilter();language.Fill(settings.Language=="ru"?1:0,new[]{"English (EN)","Русский (RU)"});
            language.SelectedIndexChanged+=(a,b)=>{
                settings.Language=language.SelectedIndex==1?"ru":"en";L.Language=settings.Language;L.Apply(this);
                foreach(var translate in scoutTranslations)translate();
                if(Archive!=null)Archive.Translate();
                if(AccountLanguageChanged!=null)AccountLanguageChanged();
                SelectPage(selectedPage);Scout.ProfileAppearanceChanged();Save();
            };Add(language);
            var englishItems=ScoutCheck("English item names","Английские названия предметов",settings.EnglishItemNames,v=>{settings.EnglishItemNames=v;ItemPresentation.Configure(settings);Scout.ProfileAppearanceChanged();});
            Action itemVisibility=()=>englishItems.Visible=settings.Language=="ru";scoutTranslations.Add(itemVisibility);itemVisibility();
            var automatic=Check(L.T("Автоматически определять активный матч"),settings.AutoMatch,v=>settings.AutoMatch=v);
            Check(L.Choose("Screen recognition (match, hero, clock)","Распознавание экрана (матч, герой, время)"),settings.ScreenRecognition,v=>settings.ScreenRecognition=v);
            Check(L.T("Показывать сводку после выхода из матча"),settings.ShowSummary,v=>settings.ShowSummary=v);
            page=1;ScoutCheck("Show player ranks in overlay","Ранги игроков в оверлее",settings.ShowRanks,v=>settings.ShowRanks=v);Section(L.Choose("LAYOUT & APPEARANCE","РАСПОЛОЖЕНИЕ И ОФОРМЛЕНИЕ"));LayoutControls();
            Check(L.Choose("Keep panels from overlapping","Не допускать пересечения панелей"),settings.AvoidOverlap,v=>settings.AvoidOverlap=v);
            PartCheck(0);PartCheck(1);
            Section(L.T("ПОДСКАЗКИ ПО ПРЕДМЕТАМ"));
            PartCheck(2);
            var counterDetailsButton=Button(L.Choose("Open Counter Items","Открыть Counter Items"),()=>{if(CounterDetailsRequested!=null)CounterDetailsRequested();});scoutTranslations.Add(()=>counterDetailsButton.Text=L.Choose("Open Counter Items","Открыть Counter Items"));
            Add(new Label{Text=L.Choose("Recommendations follow enemy portraits. Place each map timer wherever it suits you.","Подсказки следуют за портретами противников. Каждый таймер можно разместить отдельно."),Width=400,Height=62,ForeColor=Theme.Muted});
            Section(L.T("ТАЙМЕРЫ КАРТЫ"));
            PartCheck(5);
            PartCheck(3);
            PartCheck(4);
            page=1;
            Section(L.Choose("GAME ART LIBRARY","БИБЛИОТЕКА ИЗОБРАЖЕНИЙ"));
            Add(new Label{Text=L.Choose("Import images you are permitted to use. Stored independently of program updates. Importing files does not grant redistribution rights.","Импортируйте изображения, которые вправе использовать. Они сохранятся после обновления программы. Импорт не даёт права на распространение."),AutoSize=true});
            Button(L.Choose("Import an existing assets folder","Импортировать папку изображений"),()=>{using(var dialog=new FolderBrowserDialog{Description=L.Choose("Select your existing assets folder","Выберите существующую папку assets")})if(dialog.ShowDialog(this)==DialogResult.OK){int count=AssetLibrary.Import(dialog.SelectedPath);preview.Invalidate();Invalidate(true);MessageBox.Show(this,L.Choose("Images imported: ","Импортировано изображений: ")+count);}});
            page=0;Section(L.T("ПОДКЛЮЧЕНИЕ К МАТЧУ"));
            Add(new Label {Text=L.T("ID матча (указан внизу справа в игре)"),AutoSize=true});
            var matchField=new WorkspaceInput("Match ID");var matchInput=matchField.Field;
            matchInput.MaxLength=19;matchInput.Text=settings.LiveMatchId>0?settings.LiveMatchId.ToString():"";Add(matchField);
            Button(L.T("Подключиться вручную"),()=>{long id;if(!long.TryParse(matchInput.Text.Trim(),out id)||id<=0)throw new Exception(L.T("Введите числовой ID матча"));long previous=settings.LiveMatchId;automatic.Checked=false;settings.LiveMatchId=id;Save();if(previous==id&&ReconnectRequested!=null)ReconnectRequested(id);if(ViewMatchRequested!=null)ViewMatchRequested(id);});
            Button(L.T("Отключиться от трансляции"),()=>{automatic.Checked=false;settings.LiveMatchId=0;matchInput.Text="";Save();});
            Button(L.Choose("End session and show report","Завершить сеанс и показать сводку"),()=>{if(EndSessionRequested!=null)EndSessionRequested();});
            page=1;Check(L.T("Показывать оверлей"),settings.Enabled,v=>settings.Enabled=v);
            Section(L.T("ВИД ОВЕРЛЕЯ"));
#if TEST_FIXTURES
            demoCheck=Check(L.T("Тестовый матч 6 × 6 (имитация)"),false,v=>demo(v));
#endif
            page=2;Check(L.T("Сортировать по урону"),settings.Sort,v=>settings.Sort=v);
            Check(L.T("Показывать числа"),settings.Numbers,v=>settings.Numbers=v);
            Check(L.T("Отобразить хилл (лечение героев)"),settings.ShowHealing,v=>settings.ShowHealing=v);
            Check(L.T("Показывать полосы урона"),settings.Bars,v=>settings.Bars=v);
            Check(L.T("Сокращать большие числа (12.5k)"),settings.Compact,v=>settings.Compact=v);
            page=4;Section(L.Choose("ALL PANELS","ВСЕ ПАНЕЛИ"));var hk=new ArchiveFilter();
            string[] shortcuts=Enumerable.Range(1,12).Select(i=>"Ctrl + Shift + F"+i).ToArray();
            hk.Fill(settings.Hotkey-112,shortcuts);hk.SelectedIndexChanged+=(a,b)=>{int key=112+hk.SelectedIndex;if(Array.IndexOf(settings.PartHotkeys,key)>=0){hk.SetSelection(settings.Hotkey-112);return;}settings.Hotkey=key;Save();};Add(hk);
            Section(L.Choose("INDIVIDUAL PANELS · CTRL + SHIFT","ОТДЕЛЬНЫЕ ПАНЕЛИ · CTRL + SHIFT"));
            for(int i=0;i<6;i++){
                int part=i;Add(new Label{Text=LayoutHandle.Names[i],AutoSize=true});var bind=new ArchiveFilter();
                Action label=()=>bind.Fill(settings.PartHotkeys[part]==0?0:settings.PartHotkeys[part]-111,new[]{L.Choose("Not assigned","Не назначено")}.Concat(shortcuts).ToArray());
                label();scoutTranslations.Add(label);
                bind.SelectedIndexChanged+=(a,b)=>{int key=bind.SelectedIndex==0?0:bind.SelectedIndex+111;
                    bool duplicate=key!=0&&(key==settings.Hotkey||Array.FindIndex(settings.PartHotkeys,k=>k==key)!=-1&&settings.PartHotkeys[part]!=key);
                    if(duplicate){bind.SetSelection(settings.PartHotkeys[part]==0?0:settings.PartHotkeys[part]-111);return;}
                    settings.PartHotkeys[part]=key;Save();};
                Add(bind);
            }
            Add(new Label{Text=L.Choose("Already assigned shortcuts cannot be reused. Each shortcut toggles only its own panel.","Занятое сочетание нельзя назначить повторно. Каждый бинд переключает только свой блок."),AutoSize=true});
            page=0;Check(L.T("Запускать с Windows (в трей)"),settings.Autostart,v=>{if(!UiReview.Active)SettingsManager.SetAutostart(v);settings.Autostart=v;});
            page=5;Section("DEADLOCK HELPER BY KVINTIN   v"+Application.ProductVersion);
            Add(new Label{Text=L.Choose("Personal noncommercial use. Modifications, sales and redistribution require prior written permission from kvintin, subject to the license exceptions.","Личное некоммерческое использование. Изменения, продажа и распространение требуют письменного разрешения kvintin с учётом исключений лицензии."),AutoSize=true});
            Button(L.Choose("Read the license","Условия использования"),()=>Process.Start("https://github.com/Alexkvintin/deadlock-helper/blob/main/LICENSE"));
            Section(L.Choose("FEEDBACK & IDEAS","ОТЗЫВЫ И ПОЖЕЛАНИЯ"));
            Add(new Label{Text=L.Choose("Feedback is optional. Share an idea, leave a review or report an issue on GitHub. Nothing is sent automatically.","Обратная связь по желанию. Оставьте отзыв, предложите идею или сообщите об ошибке на GitHub. Ничего не отправляется автоматически."),AutoSize=true});
            Button(L.Choose("Leave a review","Оставить отзыв"),()=>Process.Start("https://github.com/Alexkvintin/deadlock-helper/issues/new?template=review.yml"));
            Button(L.Choose("Suggest an idea","Предложить идею"),()=>Process.Start("https://github.com/Alexkvintin/deadlock-helper/issues/new?template=idea.yml"));
            Button(L.Choose("Report an issue","Сообщить об ошибке"),()=>Process.Start("https://github.com/Alexkvintin/deadlock-helper/issues/new?template=bug.yml"));
            Add(new Label{Text=L.Choose("Independent companion. Not affiliated with Valve.\nGame artwork belongs to its respective owners.","Независимое приложение. Не связано с Valve.\nПрава на игровые материалы принадлежат их владельцам."),Width=400,Height=65,ForeColor=Theme.Muted});
            page=14;
            ScoutCheck("Resource diagnostics (every 30 seconds)","Диагностика ресурсов (раз в 30 секунд)",settings.Diagnostics,v=>settings.Diagnostics=v);
            ScoutCheck("Live state diagnostic log","Журнал игрового состояния",settings.LiveValidationDiagnostics,v=>settings.LiveValidationDiagnostics=v);
            Button(L.T("Открыть настройки и журнал"),()=>Process.Start("explorer.exe",SettingsManager.Folder));
            page=5;
            Button(L.T("Завершить приложение"),()=>Application.Exit());
            var note=new Label { Text=L.T("Закрытие окна сворачивает приложение в трей.\nTab и Alt+Tab не скрывают панели.\nПосле настройки снимите галочку перемещения."),AutoSize=true,ForeColor=Color.FromArgb(146,156,170),Margin=new Padding(0,12,0,12) }; Add(note);
            FormClosing+=(a,e)=>{if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;EndLayoutEdit();Hide();}};
            Resize+=(a,e)=>{if(WindowState==FormWindowState.Minimized)EndLayoutEdit();};
            Scout.Dock=DockStyle.Fill;pages[6].Controls.Add(Scout);Scout.BringToFront();
            ScoutSettings();
            SelectPage(0);fitSearch();starting=false;
        }
        void ScoutSettings(){
            page=7;SettingIntro("Scout","Scout","Roster, rank and match context on your second screen.","Состав, ранги и контекст матча на втором экране.");
            ScoutCheck("Enable Scout","Включить Scout",settings.Scout.Enabled,v=>settings.Scout.Enabled=v);
            ScoutCheck("Open on another monitor without focus","Открывать на другом мониторе без фокуса",settings.Scout.AutoOpen,v=>settings.Scout.AutoOpen=v);
            var monitor=new ArchiveFilter();var screens=UiReview.Active?new string[0]:Screen.AllScreens.Select(s=>s.DeviceName).ToArray();
            Action showMonitors=()=>monitor.Fill(Array.IndexOf(screens,settings.Scout.Monitor)+1,new[]{L.Choose("Automatic second monitor","Автоматически второй монитор")}.Concat(screens).ToArray());
            showMonitors();scoutTranslations.Add(showMonitors);monitor.SelectedIndexChanged+=(a,e)=>{settings.Scout.Monitor=monitor.SelectedIndex==0?"":screens[monitor.SelectedIndex-1];Save();};Add(monitor);
            ScoutCheck("Highlight personal notes and encounters","Выделять личные заметки и встречи",settings.Scout.HighlightNotes,v=>settings.Scout.HighlightNotes=v);
            page=11;SettingIntro("Player tags","Метки игроков","Tags describe the available sample. Select which indicators appear in Scout.","Метки описывают доступную выборку. Выберите, какие индикаторы будут видны в Scout.");
            ScoutNumber("Ranked sample (20–30)","Рейтинговая выборка (20–30)",20,30,settings.Scout.Sample,v=>settings.Scout.Sample=v);
            ScoutNumber("SMURF win rate above (%)","СМУРФ: винрейт выше (%)",70,99,Math.Max(70,settings.Scout.SmurfPercent),v=>settings.Scout.SmurfPercent=v);
            SettingHint("Minimum ranked win rate for the statistical SMURF indicator.","Минимальный процент побед в рейтинге для статистической метки СМУРФ.");
            ScoutNumber("Confirmed early departures","Подтверждённые выходы",1,20,settings.Scout.Leaves,v=>settings.Scout.Leaves=v);
            page=12;SettingIntro("Party detection","Определение пати","Dashed borders show groups inferred from earlier matches.","Пунктир показывает группы, предположенные по прошлым матчам.");
            ScoutCheck("Show party groups","Показывать пати",settings.Scout.ShowParty,v=>settings.Scout.ShowParty=v);
            ScoutCheck("Include likely groups (dashed)","Вероятные пати (пунктир)",settings.Scout.ShowLikelyParty,v=>settings.Scout.ShowLikelyParty=v);
            ScoutCheck("Party marks in overlay","Метки пати в оверлее",settings.Scout.OverlayParty,v=>settings.Scout.OverlayParty=v);
            ScoutNumber("Party highlight intensity (%)","Интенсивность выделения пати (%)",15,100,settings.Scout.PartyIntensity,v=>settings.Scout.PartyIntensity=v);
            ScoutCheck("Highlight parties in Scout","Выделять пати в Scout",settings.Scout.HighlightParty,v=>settings.Scout.HighlightParty=v);
            page=11;
            ScoutCheck("Highlight MAIN","Выделять MAIN",settings.Scout.HighlightMain,v=>settings.Scout.HighlightMain=v);
            ScoutCheck("Highlight other statistical tags","Выделять прочие статистические метки",settings.Scout.HighlightTags,v=>settings.Scout.HighlightTags=v);
            ScoutCheck("Highlight limited hero experience","Выделять малый опыт на герое",settings.Scout.HighlightNew,v=>settings.Scout.HighlightNew=v);
            string[] keys={"smurf","leaver","main","new","streak"};string[] en={"SMURF","LEAVER","MAIN","NEW TO HERO","WIN STREAK"};string[] ru={"СМУРФ","РУИНЕР","МЕЙНЕР","НОВИЧОК","ВИНСТРИК"};
            for(int i=0;i<keys.Length;i++){string key=keys[i];ScoutCheck(en[i],ru[i],!(settings.Scout.DisabledTags??"").Split(',').Contains(key),v=>{var list=(settings.Scout.DisabledTags??"").Split(',').Where(x=>x.Length>0&&x!=key).ToList();if(!v)list.Add(key);settings.Scout.DisabledTags=string.Join(",",list);});}
            page=13;SettingIntro("Privacy & data","Данные и приватность","Personal notes and encounters stay on this device.","Личные заметки и встречи хранятся на этом устройстве.");
            ScoutCheck("Public API analysis (sends player Account IDs)","Анализ через публичный API (передаёт Account ID игроков)",settings.Scout.Network,v=>settings.Scout.Network=v);
            var notes=Button(L.Choose("Open personal notes","Открыть личные заметки"),()=>Scout.ShowNotes());
            scoutTranslations.Add(()=>notes.Text=L.Choose("Open personal notes","Открыть личные заметки"));
            page=14;SettingIntro("Advanced settings","Расширенные настройки","Local diagnostics for investigating match and performance issues.","Локальная диагностика подключения к матчу и производительности.");
            ScoutNumber("Low efficiency percentile (reserved)","Процентиль низкой эффективности (резерв)",1,40,settings.Scout.LowPercentile,v=>settings.Scout.LowPercentile=v);
            ScoutNumber("Low efficiency matches (reserved)","Матчей с низкой эффективностью (резерв)",10,20,settings.Scout.LowGames,v=>settings.Scout.LowGames=v);
            page=3;SettingIntro("Visual effects","Визуальные эффекты","Applies to the companion window and player profile.","Для основного окна и профиля игрока.");
            var backgroundCheck=ScoutCheck("Game backgrounds","Игровые фоны",settings.VisualBackground,v=>{settings.VisualBackground=v;RefreshAppearance();});
            var sceneChoice=new ArchiveFilter();
            Action sceneLabels=()=>sceneChoice.Fill(settings.VisualScene,new[]{
                L.Choose("Background · automatic","Фон · автоматически"),L.Choose("Background · map artwork","Фон · арт карты"),L.Choose("Background · skyline","Фон · силуэты города")});
            sceneLabels();scoutTranslations.Add(sceneLabels);Add(sceneChoice);
            sceneChoice.SelectedIndexChanged+=(s,e)=>{settings.VisualScene=sceneChoice.SelectedIndex;RefreshAppearance();Save();};
            ScoutNumber("Background darkness (%)","Затемнение фона (%)",40,90,settings.VisualDarkness,v=>{settings.VisualDarkness=v;RefreshAppearance();});
            var blurControl=ScoutNumber("Background blur","Размытие фона",0,16,settings.VisualBlur,v=>{settings.VisualBlur=v;RefreshAppearance();});
            ScoutNumber("Panel opacity (%)","Непрозрачность панелей (%)",75,100,settings.VisualOpacity,v=>{settings.VisualOpacity=v;RefreshAppearance();});
            ScoutNumber("Profile & analysis scale (%)","Масштаб профиля и аналитики (%)",85,125,settings.VisualScale,v=>{settings.VisualScale=v;RefreshAppearance();});
            compactCards=ScoutCheck("Compact Scout and match cards","Компактные карточки Scout и матчей",settings.VisualCompact,v=>{
                settings.VisualCompact=v;if(Archive!=null)Archive.ApplyDensity(v);Scout.Invalidate();
            });
            var motionCheck=ScoutCheck("Decorative motion","Декоративная анимация",settings.VisualMotion,v=>{settings.VisualMotion=v;RefreshAppearance();});
            var lightweight=Button(L.Choose("Use lightweight effects","Упростить эффекты"),()=>{
                starting=true;
                try{backgroundCheck.Checked=false;motionCheck.Checked=false;blurControl.Value=0;}
                finally{starting=false;}
                RefreshAppearance();Save();
            });
            scoutTranslations.Add(()=>lightweight.Text=L.Choose("Use lightweight effects","Упростить эффекты"));
#if WEBVIEW2
            nativeProfileCheck=ScoutCheck("Use the native profile renderer","Использовать нативный профиль",settings.NativeProfile,v=>{settings.NativeProfile=v;RefreshAppearance();});
#endif
        }
        void SettingHint(string en,string ru){var label=new Label{AutoSize=true,Text=L.Choose(en,ru)};Add(label);label.ForeColor=Theme.Muted;scoutTranslations.Add(()=>label.Text=L.Choose(en,ru));}
        void SettingIntro(string en,string ru,string detailEn,string detailRu){var title=new Label{AutoSize=true,Font=new Font("Georgia",19),ForeColor=Theme.Gold,Text=L.Choose(en,ru)};Add(title);scoutTranslations.Add(()=>title.Text=L.Choose(en,ru));SettingHint(detailEn,detailRu);}
        RangeSlider ScoutNumber(string en,string ru,int min,int max,int value,Action<int> set){
            var slider=new RangeSlider{Minimum=min,Maximum=max,Value=value};
            var label=new Label{Text=L.Choose(en,ru)+"  ·  "+slider.Value,AutoSize=true};
            Action display=()=>label.Text=L.Choose(en,ru)+"  ·  "+slider.Value;
            Add(label);Add(slider);scoutTranslations.Add(display);
            slider.ValueChanged+=(a,e)=>{display();set(slider.Value);if(!slider.Capture)Save();};
            slider.MouseCaptureChanged+=(a,e)=>{if(!slider.Capture)Save();};
            return slider;
        }
        CheckBox ScoutCheck(string en,string ru,bool value,Action<bool> set){var c=Check(L.Choose(en,ru),value,set);scoutTranslations.Add(()=>c.Text=L.Choose(en,ru));return c;}
        void PartCheck(int part){partChecks[part]=Check(L.Choose("Show ","Показывать ")+LayoutHandle.Names[part],settings.ShowHudPart(part),value=>{if(settings.ShowHudPart(part)!=value)settings.TogglePart(part);});}
        public void SyncVisibility(){bool was=starting;starting=true;foreach(var pair in partChecks)pair.Value.Checked=settings.ShowHudPart(pair.Key);starting=was;if(preview!=null)preview.Invalidate();}
        public void SetStatus(string text) {
            string caption=L.ToLanguage(text??"");
            string brief=caption.Replace("\r","").Replace("\n","  ·  ");
            if(liveStatus.Text!=brief)liveStatus.Text=brief;
        }
        void LayoutControls(){
            layoutCheck=Check(L.Choose("Move panels over the game","Перемещать панели поверх игры"),false,v=>settings.EditLayout=v);
            var choose=new ArchiveFilter();choose.Fill(0,LayoutHandle.Names);Add(choose);
            scoutTranslations.Add(()=>choose.Fill(choose.SelectedIndex,LayoutHandle.Names));
            bool updating=false;
            var size=new RangeSlider{Minimum=50,Maximum=200,Width=400};var alpha=new RangeSlider{Minimum=20,Maximum=100,Width=400};var sizeLabel=new Label{AutoSize=true};var alphaLabel=new Label{AutoSize=true};
            Action load=()=>{updating=true;var p=settings.Placement(choose.SelectedIndex);size.Value=(int)(p.Scale*100);alpha.Value=(int)(p.Opacity*100);sizeLabel.Text=L.T("Размер блока: ")+size.Value+"%";alphaLabel.Text=L.T("Непрозрачность блока: ")+alpha.Value+"%";updating=false;};
            choose.SelectedIndexChanged+=(a,b)=>{preview.Selected=choose.SelectedIndex;load();};preview.SelectionChanged+=index=>choose.SetSelection(index);preview.Edited+=()=>{load();Save();};size.ValueChanged+=(a,b)=>{if(updating)return;settings.Placement(choose.SelectedIndex).Scale=size.Value/100.0;sizeLabel.Text=L.T("Размер блока: ")+size.Value+"%";if(!size.Capture)Save();else preview.Invalidate();};alpha.ValueChanged+=(a,b)=>{if(updating)return;settings.Placement(choose.SelectedIndex).Opacity=alpha.Value/100.0;alphaLabel.Text=L.T("Непрозрачность блока: ")+alpha.Value+"%";if(!alpha.Capture)Save();else preview.Invalidate();};
            size.MouseCaptureChanged+=(a,b)=>{if(!size.Capture)Save();};alpha.MouseCaptureChanged+=(a,b)=>{if(!alpha.Capture)Save();};
            Add(sizeLabel);Add(size);Add(alphaLabel);Add(alpha);load();
            Button(L.T("Сбросить расположение блоков"),()=>{settings.Layout=null;settings.Validate();load();Save();});
        }
#if TEST_FIXTURES
        public void SetDemoCheck(bool value) { if(demoCheck.Checked!=value)demoCheck.Checked=value; }
#endif
        public void EndLayoutEdit(){if(layoutCheck!=null&&layoutCheck.Checked)layoutCheck.Checked=false;else if(settings.EditLayout){settings.EditLayout=false;changed();}}
        void Section(string text){Add(new Label{Text=text,ForeColor=Theme.Gold,Font=new Font("Bahnschrift",10,FontStyle.Regular),AutoSize=true,Margin=new Padding(0,22,0,10)});}
        void RefreshAppearance(){if(starting)return;Invalidate(true);Scout.ProfileAppearanceChanged();if(Archive!=null)Archive.RefreshVisualScale();}
        void Save() { if(starting)return; try { ItemPresentation.Configure(settings);if(!UiReview.Active)SettingsManager.Save(settings); changed(); if(preview!=null)preview.Invalidate(); } catch(Exception e) { Log.Write("Settings save",e); MessageBox.Show(this,e.Message,L.T("Не удалось сохранить")); } }
        CheckBox Check(string text,bool value,Action<bool> set) {
            var c=new Toggle { Text=text,Checked=value,Margin=new Padding(0,3,0,3) };
            c.CheckedChanged+=(a,b)=>{try{set(c.Checked);Save();}catch(Exception e){Log.Write("Setting",e);MessageBox.Show(this,e.Message);}}; Add(c); return c;
        }
        void Slider(string title,int min,int max,int value,Action<int> set) {
            var panel=new FlowLayoutPanel { Width=410,Height=47,Margin=new Padding(0,5,0,0) };
            var label=new Label { Text=title+" · "+value+"%",Width=175,Height=26,Padding=new Padding(0,6,0,0) };
            var slider=new RangeSlider { Minimum=min,Maximum=max,Value=value,Width=220 };
            slider.ValueChanged+=(a,b)=>{label.Text=title+" · "+slider.Value+"%";set(slider.Value);Save();}; panel.Controls.Add(label);panel.Controls.Add(slider);Add(panel);
        }
        void Position(string title,double x,double y,Action<double,double> set) {
            var panel=new FlowLayoutPanel { Width=410,Height=34,Margin=new Padding(0,3,0,3) };
            panel.Controls.Add(new Label { Text=title,Width=220,Height=28,Padding=new Padding(0,4,0,0) });
            var nx=new NumericUpDown {Minimum=0,Maximum=100,DecimalPlaces=1,Value=(decimal)(x*100),Width=80,BackColor=WorkspaceSkin.Solid,ForeColor=WorkspaceSkin.Text};
            var ny=new NumericUpDown {Minimum=0,Maximum=100,DecimalPlaces=1,Value=(decimal)(y*100),Width=80,BackColor=WorkspaceSkin.Solid,ForeColor=WorkspaceSkin.Text};
            EventHandler h=(a,b)=>{set((double)nx.Value/100,(double)ny.Value/100);Save();}; nx.ValueChanged+=h;ny.ValueChanged+=h;
            panel.Controls.Add(nx);panel.Controls.Add(ny);Add(panel);
        }
        Button Button(string text,Action action) { var b=new Button { Text=text,Width=400,Height=33,FlatStyle=FlatStyle.Flat,Margin=new Padding(0,5,0,0) };WorkspaceSkin.ButtonStyle(b);b.TextAlign=ContentAlignment.MiddleLeft;b.Padding=new Padding(9,0,0,0);b.Click+=(a,e)=>{try{action();}catch(Exception ex){Log.Write(text,ex);MessageBox.Show(this,ex.Message,text);}};Add(b);return b; }
    }
}
