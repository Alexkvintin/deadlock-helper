using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public sealed partial class ArchiveWorkspace:Panel {
  readonly MatchArchive archive;
  readonly PlayerSearchService search;
  readonly PlayerMemory memory;
  readonly Func<bool> online;
  readonly Action<long,string,int,Action> profile;
  readonly Action<MatchSummary> review;
  internal Action<long,bool> DirectMatch;
  readonly HeroImages heroes=new HeroImages();
  readonly Panel history=new Panel(),people=new Panel(),own=new Panel(),roster=new Panel();
  readonly Panel guest=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Background};
  readonly ProfilePulse pulseView=new ProfilePulse();
  readonly Label historyStatus=Status(),peopleStatus=Status(),ownStatus=Status(),rosterStatus=Status();
  readonly ArchiveList historyList=new ArchiveList(),peopleList=new ArchiveList(),ownList=new ArchiveList(),rosterList=new ArchiveList(),encounterList=new ArchiveList{Compact=true};
  readonly ImageList pictures=new ImageList{ColorDepth=ColorDepth.Depth32Bit,ImageSize=new Size(36,36)};
  readonly System.Windows.Forms.Timer debounce=new System.Windows.Forms.Timer{Interval=420};
  readonly WorkspaceInput queryFrame=new WorkspaceInput("Player search"),matchFrame=new WorkspaceInput("Match ID");
  readonly TextBox query,matchId;
  bool includeInactive;
  readonly ArchiveFilter sortPeople=new ArchiveFilter(),searchOptions=new ArchiveFilter();
  readonly ArchiveFilter heroFilter=new ArchiveFilter(),modeFilter=new ArchiveFilter(),resultFilter=new ArchiveFilter(),periodFilter=new ArchiveFilter();
  readonly Button more;
  readonly Button ownStats;
  readonly Button archiveBack;
  readonly ProfileHeader ownHeader=new ProfileHeader();
  readonly Dictionary<int,int> filterHeroes=new Dictionary<int,int>();
  readonly List<Action> localization=new List<Action>();
  ArchiveMatch[] local=new ArchiveMatch[0];
  ArchiveEntry[] rows=new ArchiveEntry[0];
  SteamPerson selectedAccount;
  ArchiveMatch selectedRoster;
  long selectedId;
  int page=8,limit=30;
  bool selecting,ready,showContacts;
  CancellationTokenSource searchCancel,historyCancel,rosterCancel;
  public event Action<SteamPerson> LinkRequested;
  internal event Action<bool> CardDensityChanged;
  public event Action AccountMenu;
  public event Action ChooseLocalAccount,FindAccount,SignInAccount;
  public event Action<MatchArchive.HistoryCache> ReuseHistory;
  public int Page{get{return page;}}
  internal Settings VisualSettings{set{
   foreach(var list in new[]{historyList,peopleList,ownList,rosterList,encounterList})list.VisualSettings=value;
   ApplyDensity(value!=null&&value.VisualCompact);
  }}
  internal void ApplyDensity(bool compact){historyList.Compact=ownList.Compact=compact;}
  internal void RefreshVisualScale(){
   foreach(var list in new[]{historyList,peopleList,ownList,rosterList,encounterList})list.EndUpdate();
  }
  static string T(string en,string ru){return L.Choose(en,ru);}
  Button Button(string en,string ru,Action click){
   var b=new Button{Text=T(en,ru),AutoSize=true,Height=35,UseVisualStyleBackColor=false};
   localization.Add(()=>b.Text=T(en,ru));
   b.Click+=(s,e)=>click();WorkspaceSkin.ButtonStyle(b);return b;
  }
  static Label Status(){return new Label{Dock=DockStyle.Top,Height=32,Padding=new Padding(8,6,4,0),ForeColor=Theme.Muted,AutoEllipsis=true};}
  static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,MinimumSize=new Size(0,36),Padding=new Padding(5,3,2,3),BackColor=WorkspaceSkin.Solid};}
  static TRow Chosen<TRow>(ArchiveList list) where TRow:class{return list.SelectedItem==null?null:list.SelectedItem.Tag as TRow;}
  static void FillCombo(ArchiveFilter combo,int selected,params string[] names){combo.Fill(selected,names);}
  public ArchiveWorkspace(MatchArchive archive,PlayerSearchService search,PlayerMemory memory,Func<bool> online,
   Action<long,string,int,Action> profile,Action<MatchSummary> review){
   this.archive=archive;this.search=search;this.memory=memory;this.online=online;this.profile=profile;this.review=review;
   query=queryFrame.Field;matchId=matchFrame.Field;matchId.MaxLength=19;query.MaxLength=160;
   BackColor=Theme.Background;ForeColor=Theme.Ink;DoubleBuffered=true;Dock=DockStyle.Fill;
   peopleStatus.TextChanged+=(s,e)=>peopleStatus.Visible=peopleStatus.Text.Length>0;
   peopleStatus.Visible=false;
   foreach(var panel in new[]{history,people,own,roster,guest}){panel.Dock=DockStyle.Fill;Controls.Add(panel);}
   foreach(var list in new[]{historyList,peopleList,ownList,rosterList,encounterList})list.SmallImageList=pictures;
   var filters=Bar();
   var matchLabel=new Label{Text="Match ID",AutoSize=true,Margin=new Padding(6,5,1,0)};
   matchFrame.Width=129;filters.Controls.AddRange(new Control[]{heroFilter,modeFilter,resultFilter,periodFilter,matchLabel,matchFrame,Button("Refresh","Обновить",()=>RefreshHistory(true))});
   var historyActions=Bar();
   historyActions.Controls.Add(Button("Match Review","Разбор матча",OpenFromHistory));
   var density=Button("Density","Плотность",()=>{
    bool compact=!historyList.Compact;ApplyDensity(compact);if(CardDensityChanged!=null)CardDensityChanged(compact);
   });
   historyActions.Controls.Add(density);
   more=Button("Show older matches","Показать более старые",()=>{limit+=30;RenderHistory();});historyActions.Controls.Add(more);
   history.Controls.Add(historyList);history.Controls.Add(historyActions);history.Controls.Add(historyStatus);history.Controls.Add(filters);
   historyList.Primary=_=>OpenChosen(historyList);
   historyList.Secondary=_=>OpenChosen(historyList,true);
   foreach(var combo in new[]{heroFilter,modeFilter,resultFilter,periodFilter})combo.SelectedIndexChanged+=(s,e)=>{if(!selecting){limit=30;RenderHistory();}};
   matchId.TextChanged+=(s,e)=>{limit=30;RenderHistory();};
   matchId.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){OpenFromHistory();e.SuppressKeyPress=true;}};
   var queryLabel=new Label{Text="⌕",Width=30,Height=36,TextAlign=ContentAlignment.MiddleCenter,ForeColor=Theme.Gold};
   var searchBar=Bar();searchBar.Controls.AddRange(new Control[]{queryLabel,queryFrame,Button("Search","Найти",()=>SearchNow())});
   queryFrame.Margin=new Padding(2,3,3,4);searchBar.SizeChanged+=(s,e)=>queryFrame.Width=Math.Max(140,searchBar.ClientSize.Width-171);
   query.TextChanged+=(s,e)=>ScheduleSearch();
   searchOptions.SelectedIndexChanged+=(s,e)=>{includeInactive=searchOptions.SelectedIndex==1;if(!selecting)ScheduleSearch();};
   sortPeople.SelectedIndexChanged+=(s,e)=>{if(!selecting)RenderPeople();};
   query.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){SearchNow();e.SuppressKeyPress=true;}};
   debounce.Tick+=(s,e)=>{debounce.Stop();SearchNow();};
   var playerActions=Bar();
   playerActions.Controls.Add(sortPeople);playerActions.Controls.Add(searchOptions);
   playerActions.Controls.Add(Button("Open profile","Открыть профиль",OpenPerson));
   playerActions.Controls.Add(Button("Open Steam","Открыть Steam",()=>{var item=Chosen<SteamPerson>(peopleList);if(item!=null)System.Diagnostics.Process.Start(item.ProfileUrl);}));
   playerActions.Controls.Add(Button("Use as my profile","Выбрать моим профилем",()=>{var item=Chosen<SteamPerson>(peopleList);if(item!=null&&LinkRequested!=null)LinkRequested(item);}));
   people.Controls.Add(peopleList);people.Controls.Add(playerActions);people.Controls.Add(peopleStatus);people.Controls.Add(searchBar);
   peopleList.Primary=_=>OpenPerson();
   peopleList.Secondary=row=>System.Diagnostics.Process.Start(((SteamPerson)row.Tag).ProfileUrl);
   var ownActions=Bar();
   ownActions.Controls.Add(Button("Steam account","Аккаунт Steam",()=>{if(AccountMenu!=null)AccountMenu();}));
   ownStats=Button("Statistics and graphs","Статистика и графики",()=>{if(selectedAccount!=null)ShowProfile(selectedAccount.Account,selectedAccount.Name,0,10);});ownActions.Controls.Add(ownStats);
   ownActions.Controls.Add(Button("Match Review","Разбор матча",()=>OpenChosen(ownList)));
   var recent=new Panel{Dock=DockStyle.Bottom,Height=149,BackColor=Theme.Background};
   var encounterHeader=Status();localization.Add(()=>encounterHeader.Text=T("Recently encountered players","Недавние встречи с игроками"));encounterHeader.ForeColor=Theme.Gold;
   Button contactsButton=null;
   Action sizeOwn=()=>{
    int available=own.ClientSize.Height;
    ownHeader.Height=Math.Min(118*DeviceDpi/96,Math.Max(75,available/4));
    ownStatus.Height=Math.Min(32*DeviceDpi/96,Math.Max(25,available/10));
    bool compact=available<430*DeviceDpi/96;
    if(contactsButton!=null)contactsButton.Visible=compact;
    recent.Visible=!compact||showContacts;
    if(compact&&showContacts)recent.Height=Math.Min(210*DeviceDpi/96,available*2/5);
    else recent.Height=Math.Min(138*DeviceDpi/96,Math.Max(62,available/5));
   };
   contactsButton=Button("Recent players","Недавние игроки",()=>{showContacts=!showContacts;sizeOwn();});
   ownActions.Controls.Add(contactsButton);
   own.Resize+=(s,e)=>sizeOwn();
   own.VisibleChanged+=(s,e)=>{if(own.Visible)sizeOwn();};
   recent.Controls.Add(encounterList);recent.Controls.Add(encounterHeader);
   own.Controls.Add(ownList);own.Controls.Add(recent);own.Controls.Add(ownStatus);own.Controls.Add(pulseView);own.Controls.Add(ownHeader);own.Controls.Add(ownActions);
   own.Resize+=(s,e)=>{pulseView.Height=Math.Min(92*DeviceDpi/96,Math.Max(1,own.ClientSize.Height/5));pulseView.Visible=rows.Length>0&&own.ClientSize.Height>=460*DeviceDpi/96;};
   var guestActions=Bar();guestActions.Padding=new Padding(21,6,12,9);
   var sign=Button("Sign in through Steam","Войти через Steam",()=>{if(SignInAccount!=null)SignInAccount();});
   var choose=Button("Choose local profile","Выбрать локальный профиль",()=>{if(ChooseLocalAccount!=null)ChooseLocalAccount();});
   var find=Button("Find profile","Найти профиль",()=>{if(FindAccount!=null)FindAccount();});
   guestActions.Controls.AddRange(new Control[]{sign,choose,find});
   var guestHero=new ProfileHeader{Height=130};
   Action guestText=()=>{
    sign.Enabled=SignInAccount!=null;
    guestHero.UpdateIdentity(null,0,sign.Enabled?T("Connect a Steam account or select a local profile.","Подключите аккаунт Steam или выберите локальный профиль."):
     T("Steam sign-in is unavailable. You can choose a local profile.","Steam-вход пока недоступен. Можно выбрать локальный профиль."));
   };
   localization.Add(guestText);guest.VisibleChanged+=(s,e)=>guestText();
   guest.Controls.Add(guestActions);guest.Controls.Add(guestHero);
   ownList.Primary=_=>OpenChosen(ownList);
   ownList.Secondary=_=>OpenChosen(ownList,true);
   encounterList.Primary=_=>{var contact=Chosen<PlayerContact>(encounterList);if(contact!=null)ShowProfile(contact.Account,contact.Name,contact.Hero,10);};
   var rosterActions=Bar();
   archiveBack=Button("← History","← История",()=>{Cancel(ref rosterCancel);selectedId=0;selectedRoster=null;LayoutPage();var back=returnFromArchive;returnFromArchive=null;if(back!=null)back();});rosterActions.Controls.Add(archiveBack);
   rosterActions.Controls.Add(Button("Player profile","Профиль игрока",OpenRosterPlayer));
   rosterActions.Controls.Add(Button("Personal note","Личная заметка",EditRosterNote));
   rosterActions.Controls.Add(Button("Match Review","Разбор матча",()=>{if(selectedRoster!=null&&review!=null)review(selectedRoster.Summary);}));
   rosterActions.Controls.Add(Button("2D Replay","2D-повтор",()=>{if(selectedId>0&&DirectMatch!=null)DirectMatch(selectedId,true);}));
   roster.Controls.Add(rosterList);roster.Controls.Add(rosterStatus);roster.Controls.Add(rosterActions);
   rosterList.Primary=_=>OpenRosterPlayer();
   Translate();LayoutPage();
  }
  public void Translate(){
   selecting=true;
   foreach(var translate in localization)translate();
   FillCombo(sortPeople,sortPeople.SelectedIndex,T("Closest match","Точность"),T("Most active","Активность"),T("Team rank","Ранг команды"));
   searchOptions.Width=168;
   FillCombo(searchOptions,searchOptions.SelectedIndex,T("Active first","Сначала активные"),T("All profiles","Все профили"));
   query.AccessibleName=T("Nickname, Steam URL or ID","Ник, ссылка Steam или ID");
   query.HandleCreated+=(s,e)=>SetCue(query,T("Nickname, SteamID or profile link","Никнейм, SteamID или ссылка на профиль"));
   if(query.IsHandleCreated)SetCue(query,T("Nickname, SteamID or profile link","Никнейм, SteamID или ссылка на профиль"));
   matchId.AccessibleName=T("Search by Match ID","Поиск по Match ID");
   FillCombo(modeFilter,modeFilter.SelectedIndex,T("All modes","Все режимы"),"Ranked","Unranked");
   FillCombo(resultFilter,resultFilter.SelectedIndex,T("All results","Все результаты"),T("Wins","Победы"),T("Losses","Поражения"));
   FillCombo(periodFilter,periodFilter.SelectedIndex,T("All dates","За всё время"),T("Last 7 days","Последние 7 дней"),T("Last 30 days","Последние 30 дней"),T("Last 90 days","Последние 90 дней"));
   UpdateHeroes();selecting=false;RenderHistory();RenderPeople();if(selectedRoster!=null)RenderRoster(selectedRoster);
  }
  [System.Runtime.InteropServices.DllImport("user32",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
  static extern IntPtr SendMessage(IntPtr h,int message,IntPtr flags,string text);
  static void SetCue(TextBox input,string text){SendMessage(input.Handle,0x1501,IntPtr.Zero,text);}
  public void Select(int index){
   if(page==9&&index!=9){debounce.Stop();Cancel(ref searchCancel);peopleList.Loading=false;}
   page=index;LayoutPage();
   if(index==8||index==10){if(!ready)RefreshHistory(false);else RenderHistory();}
  }
  void LayoutPage(){
   bool match=selectedId>0&&(page==8||page==10)&&page==rosterPage;
   history.Visible=page==8&&!match;people.Visible=page==9;own.Visible=page==10&&!match&&selectedAccount!=null;
   guest.Visible=page==10&&!match&&selectedAccount==null;roster.Visible=match;
   foreach(var c in new[]{history,people,own,roster,guest})if(c.Visible)c.BringToFront();
  }
  public void SetAccount(SteamPerson account,string status){
   bool changed=selectedAccount==null||account==null||selectedAccount.Account!=account.Account;
   selectedAccount=account;accountStatus=status;
   ownHeader.UpdateIdentity(account,0,status);
   if(changed){Cancel(ref historyCancel);rows=new ArchiveEntry[0];ready=false;limit=30;selectedId=0;selectedRoster=null;LayoutPage();RenderHistory();}
   if(page!=9&&Visible&&!ready)RefreshHistory(false);
  }
  public void SetQuery(string text){if(query.Text==(text??"")){if(query.Text.Length>0)ScheduleSearch();}else query.Text=text??"";}
  public void RefreshAccount(){RefreshHistory(true);}
  void ShowProfile(long account,string name,int hero,int origin){if(profile!=null)profile(account,name,hero,()=>{Select(origin);if(selectedRoster!=null)RenderRoster(selectedRoster);});}
  static void Cancel(ref CancellationTokenSource source){
   var obsolete=source;source=null;
   if(obsolete!=null)Task.Run(()=>{try{obsolete.Cancel();}finally{obsolete.Dispose();}});
  }
  protected override void Dispose(bool disposing){
   if(disposing){Cancel(ref searchCancel);Cancel(ref historyCancel);Cancel(ref rosterCancel);debounce.Dispose();pictures.Dispose();heroes.Dispose();}
   base.Dispose(disposing);
  }
 }
}
