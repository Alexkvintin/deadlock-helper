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
  readonly HeroImages heroes=new HeroImages();
  readonly Panel history=new Panel(),people=new Panel(),own=new Panel(),roster=new Panel();
  readonly Label historyStatus=Status(),peopleStatus=Status(),ownStatus=Status(),rosterStatus=Status();
  readonly ListView historyList=List(),peopleList=List(),ownList=List(),rosterList=List(),encounterList=List();
  readonly ImageList pictures=new ImageList{ColorDepth=ColorDepth.Depth32Bit,ImageSize=new Size(36,36)};
  readonly System.Windows.Forms.Timer debounce=new System.Windows.Forms.Timer{Interval=420};
  readonly TextBox query=Input(),matchId=Input();
  readonly CheckBox inactive=new CheckBox{AutoSize=true};
  readonly ScrollSafeComboBox heroFilter=Combo(),modeFilter=Combo(),resultFilter=Combo(),periodFilter=Combo();
  readonly Button more;
  readonly Button ownStats;
  readonly Button archiveBack;
  readonly Label ownIdentity=Status();
  readonly ProfileHeader ownHeader=new ProfileHeader();
  readonly Dictionary<int,int> filterHeroes=new Dictionary<int,int>();
  ArchiveMatch[] local=new ArchiveMatch[0];
  ArchiveEntry[] rows=new ArchiveEntry[0];
  SteamPerson selectedAccount;
  ArchiveMatch selectedRoster;
  long selectedId;
  int page=8,limit=30;
  bool selecting,ready;
  CancellationTokenSource searchCancel,historyCancel,rosterCancel;
  public event Action<SteamPerson> LinkRequested;
  public event Action AccountMenu;
  public event Action<MatchArchive.HistoryCache> ReuseHistory;
  public int Page{get{return page;}}
  static string T(string en,string ru){return L.Choose(en,ru);}
  static Button Button(string text,Action click){
   var b=new Button{Text=text,AutoSize=true,Height=35,UseVisualStyleBackColor=false};
   b.Click+=(s,e)=>click();Theme.Skin(b);return b;
  }
  static Label Status(){return new Label{Dock=DockStyle.Top,Height=32,Padding=new Padding(8,6,4,0),ForeColor=Theme.Muted,AutoEllipsis=true};}
  static TextBox Input(){return new TextBox{Width=258,BackColor=Theme.Card,ForeColor=Theme.Ink,BorderStyle=BorderStyle.FixedSingle};}
  static ScrollSafeComboBox Combo(){return new ScrollSafeComboBox{Width=130,DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Theme.Card,ForeColor=Theme.Ink};}
  static ListView List(){return new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,
   BackColor=Theme.Background,ForeColor=Theme.Ink,UseCompatibleStateImageBehavior=false,HideSelection=false};}
  static FlowLayoutPanel Bar(){return new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,MinimumSize=new Size(0,36),Padding=new Padding(5,3,2,3),BackColor=Theme.Card};}
  static TRow Chosen<TRow>(ListView list) where TRow:class{return list.SelectedItems.Count==1?list.SelectedItems[0].Tag as TRow:null;}
  static void FillCombo(ComboBox combo,int selected,params string[] names){combo.Items.Clear();combo.Items.AddRange(names);combo.SelectedIndex=Math.Max(0,Math.Min(selected,names.Length-1));}
  public ArchiveWorkspace(MatchArchive archive,PlayerSearchService search,PlayerMemory memory,Func<bool> online,
   Action<long,string,int,Action> profile,Action<MatchSummary> review){
   this.archive=archive;this.search=search;this.memory=memory;this.online=online;this.profile=profile;this.review=review;
   BackColor=Theme.Background;ForeColor=Theme.Ink;DoubleBuffered=true;Dock=DockStyle.Fill;
   historyList.ShowItemToolTips=true;ownList.ShowItemToolTips=true;
   foreach(var panel in new[]{history,people,own,roster}){panel.Dock=DockStyle.Fill;Controls.Add(panel);}
   foreach(var list in new[]{historyList,peopleList,ownList,rosterList,encounterList})list.SmallImageList=pictures;
   var filters=Bar();
   filters.Controls.AddRange(new Control[]{heroFilter,modeFilter,resultFilter,periodFilter,matchId,Button(T("Refresh","Обновить"),()=>RefreshHistory(true))});
   var historyActions=Bar();
   historyActions.Controls.Add(Button(T("Open match","Открыть матч"),()=>OpenChosen(historyList)));
   more=Button(T("Show older matches","Показать более старые"),()=>{limit+=30;RenderHistory();});historyActions.Controls.Add(more);
   history.Controls.Add(historyList);history.Controls.Add(historyActions);history.Controls.Add(historyStatus);history.Controls.Add(filters);
   historyList.DoubleClick+=(s,e)=>OpenChosen(historyList);
   foreach(var combo in new[]{heroFilter,modeFilter,resultFilter,periodFilter})combo.SelectedIndexChanged+=(s,e)=>{if(!selecting){limit=30;RenderHistory();}};
   matchId.TextChanged+=(s,e)=>{limit=30;RenderHistory();};
   var searchBar=Bar();searchBar.Controls.AddRange(new Control[]{query,inactive,Button(T("Search","Найти"),()=>SearchNow())});
   query.TextChanged+=(s,e)=>ScheduleSearch();inactive.CheckedChanged+=(s,e)=>ScheduleSearch();
   query.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){SearchNow();e.SuppressKeyPress=true;}};
   debounce.Tick+=(s,e)=>{debounce.Stop();SearchNow();};
   var playerActions=Bar();
   playerActions.Controls.Add(Button(T("Open profile","Открыть профиль"),OpenPerson));
   playerActions.Controls.Add(Button(T("Open Steam","Открыть Steam"),()=>{var item=Chosen<SteamPerson>(peopleList);if(item!=null)System.Diagnostics.Process.Start(item.ProfileUrl);}));
   playerActions.Controls.Add(Button(T("Use as my profile","Выбрать моим профилем"),()=>{var item=Chosen<SteamPerson>(peopleList);if(item!=null&&LinkRequested!=null)LinkRequested(item);}));
   people.Controls.Add(peopleList);people.Controls.Add(playerActions);people.Controls.Add(peopleStatus);people.Controls.Add(searchBar);
   peopleList.DoubleClick+=(s,e)=>OpenPerson();
   var ownActions=Bar();
   ownActions.Controls.Add(Button(T("Steam account","Аккаунт Steam"),()=>{if(AccountMenu!=null)AccountMenu();}));
   ownStats=Button(T("Statistics and graphs","Статистика и графики"),()=>{if(selectedAccount!=null)ShowProfile(selectedAccount.Account,selectedAccount.Name,0,10);});ownActions.Controls.Add(ownStats);
   ownActions.Controls.Add(Button(T("Open match","Открыть матч"),()=>OpenChosen(ownList)));
   var recent=new Panel{Dock=DockStyle.Bottom,Height=149,BackColor=Theme.Background};
   var encounterHeader=Status();encounterHeader.Text=T("Recently encountered players","Недавние встречи с игроками");encounterHeader.ForeColor=Theme.Gold;
   recent.Controls.Add(encounterList);recent.Controls.Add(encounterHeader);
   own.Controls.Add(ownList);own.Controls.Add(recent);own.Controls.Add(ownStatus);own.Controls.Add(ownHeader);own.Controls.Add(ownActions);
   ownList.DoubleClick+=(s,e)=>OpenChosen(ownList);
   encounterList.DoubleClick+=(s,e)=>{var contact=Chosen<PlayerContact>(encounterList);if(contact!=null)ShowProfile(contact.Account,contact.Name,contact.Hero,10);};
   var rosterActions=Bar();
   archiveBack=Button(T("← History","← История"),()=>{Cancel(ref rosterCancel);selectedId=0;selectedRoster=null;LayoutPage();var back=returnFromArchive;returnFromArchive=null;if(back!=null)back();});rosterActions.Controls.Add(archiveBack);
   rosterActions.Controls.Add(Button(T("Player profile","Профиль игрока"),OpenRosterPlayer));
   rosterActions.Controls.Add(Button(T("Personal note","Личная заметка"),EditRosterNote));
   rosterActions.Controls.Add(Button(T("Match Review","Разбор матча"),()=>{if(selectedRoster!=null&&review!=null)review(selectedRoster.Summary);}));
   roster.Controls.Add(rosterList);roster.Controls.Add(rosterStatus);roster.Controls.Add(rosterActions);
   rosterList.DoubleClick+=(s,e)=>OpenRosterPlayer();
   Translate();LayoutPage();
  }
  public void Translate(){
   selecting=true;
   Columns(historyList,MatchColumns());Columns(ownList,MatchColumns());
   Columns(peopleList,new[]{T("Player","Игрок"),"Steam Account ID",T("Last team rank","Ранг последней команды"),T("Games · 30 days","Матчи · 30 дней")});
   Columns(rosterList,new[]{T("Player","Игрок"),T("Hero","Герой"),T("Rank","Ранг"),"K / D / A",T("Souls","Души"),T("Damage","Урон"),T("Objectives","Строения"),T("Healing","Лечение"),T("Note","Заметка"),T("At match start","На начало матча")});
   Columns(encounterList,new[]{T("Player","Игрок"),T("Hero","Герой"),T("Last seen","Последняя встреча"),T("Team","Команда"),T("Encounters","Встречи"),T("Note","Заметка")});
   inactive.Text=T("Include inactive players","Включая малоактивных");
   query.AccessibleName=T("Nickname, Steam URL or ID","Ник, ссылка Steam или ID");
   matchId.AccessibleName=T("Search by Match ID","Поиск по Match ID");
   FillCombo(modeFilter,modeFilter.SelectedIndex,T("All modes","Все режимы"),"Ranked","Unranked");
   FillCombo(resultFilter,resultFilter.SelectedIndex,T("All results","Все результаты"),T("Wins","Победы"),T("Losses","Поражения"));
   FillCombo(periodFilter,periodFilter.SelectedIndex,T("All dates","За всё время"),T("Last 7 days","Последние 7 дней"),T("Last 30 days","Последние 30 дней"),T("Last 90 days","Последние 90 дней"));
   UpdateHeroes();selecting=false;RenderHistory();if(selectedRoster!=null)RenderRoster(selectedRoster);
  }
  string[] MatchColumns(){return new[]{T("Hero","Герой"),"Match ID",T("Date","Дата"),T("Result","Результат"),T("Duration","Длительность"),
   T("Mode","Режим"),"K / D / A",T("Souls","Души"),T("Rank / change","Ранг / изменение"),T("Sources","Источники"),T("Coverage","Полнота")};}
  static void Columns(ListView list,string[] titles){
   if(list.Columns.Count==titles.Length){for(int i=0;i<titles.Length;i++)list.Columns[i].Text=titles[i];return;}
   for(int i=0;i<titles.Length;i++)list.Columns.Add(titles[i],i==0?176:i==1?118:112);
  }
  public void Select(int index){
   page=index;LayoutPage();
   if(index==8||index==10){if(!ready)RefreshHistory(false);else RenderHistory();}
  }
  void LayoutPage(){
   bool match=selectedId>0&&(page==8||page==10)&&page==rosterPage;
   history.Visible=page==8&&!match;people.Visible=page==9;own.Visible=page==10&&!match;roster.Visible=match;
   foreach(var c in new[]{history,people,own,roster})if(c.Visible)c.BringToFront();
  }
  public void SetAccount(SteamPerson account,string status){
   bool changed=selectedAccount==null||account==null||selectedAccount.Account!=account.Account;
   selectedAccount=account;accountStatus=status;
   ownIdentity.Text=(account==null?T("Guest","Гость"):account.Name)+"  ·  "+status;
   ownHeader.UpdateIdentity(account,0,ownIdentity.Text);
   if(changed){Cancel(ref historyCancel);rows=new ArchiveEntry[0];ready=false;limit=30;selectedId=0;selectedRoster=null;LayoutPage();RenderHistory();}
   if(page!=9&&Visible&&!ready)RefreshHistory(false);
  }
  public void SetQuery(string text){query.Text=text??"";if(query.Text.Length>0)ScheduleSearch();}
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
