using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public sealed partial class ArchiveWorkspace {
  int rosterPage;
  int artRevision=-1;
  SteamPerson[] candidates=new SteamPerson[0];
  Dictionary<long,SteamPerson> rosterNames=new Dictionary<long,SteamPerson>();
  readonly Dictionary<string,DateTime> imageAttempts=new Dictionary<string,DateTime>();
  static string Count(long? value){return ReviewComparison.Format(value,false);}
  static string Outcome(bool? value){return value==true?T("Victory","Победа"):value==false?T("Defeat","Поражение"):ScoutProfileData.Missing;}
  public void LocalChanged(){ready=false;if(Visible&&page!=9)RefreshHistory(false);}
  public void RefreshArtwork(){
   if(!Visible||page==9||artRevision==AssetLibrary.Revision)return;
   artRevision=AssetLibrary.Revision;
   if(selectedRoster!=null&&rosterPage==page)RenderRoster(selectedRoster);else RenderHistory();
   ownHeader.Invalidate();
  }
  public async void OpenLast(long locallyDetected=0){
   int origin=page;
   try{
    var matches=await Task.Run(()=>archive.LoadLocal(CancellationToken.None));
    if(IsDisposed||page!=origin)return;
    long account=selectedAccount==null?locallyDetected:selectedAccount.Account;
    var match=matches.FirstOrDefault(m=>m.Owner>0||account>0&&m.Summary.Players.Any(p=>p.AccountId==account));
    if(match==null){historyStatus.Text=T("No completed local match is available.","Сохранённого завершённого матча пока нет.");return;}
    ShowMatch(match.Id,match,true);
   }catch(IOException){historyStatus.Text=T("Local archive unavailable.","Локальный архив недоступен.");}
  }
  void ScheduleSearch(){
   Cancel(ref searchCancel);debounce.Stop();peopleList.Loading=false;
   if(query.Text.Trim().Length>0){peopleStatus.Text="";debounce.Start();}
   else {candidates=new SteamPerson[0];peopleList.Clear();peopleStatus.Text="";peopleList.EmptyText=T("Find a player by nickname, Steam ID or profile link.","Найдите игрока по нику, Steam ID или ссылке.");}
  }
  void RenderPeople(){
   var previous=Chosen<SteamPerson>(peopleList);
   var values=sortPeople.SelectedIndex==1?candidates.OrderByDescending(p=>p.RecentGames??-1):
    sortPeople.SelectedIndex==2?candidates.OrderByDescending(p=>ScoutProfileData.RankStep(p.TeamBadge)??-1):candidates.AsEnumerable();
   peopleList.BeginUpdate();
   try{
    peopleList.Items.Clear();
    foreach(var person in values){
     var row=new ListViewItem(person.Name){Tag=person,ImageKey="steam-"+person.Account};
     row.SubItems.Add(person.Account.ToString());row.SubItems.Add(ScoutView.Rank(person.TeamBadge??0));row.SubItems.Add(Count(person.RecentGames));
     row.ToolTipText=T("Last recorded team-average rank","Последний известный средний ранг команды");
     peopleList.Items.Add(row);
     if(previous!=null&&previous.Account==person.Account)peopleList.SelectItem(row);
    }
   }finally{peopleList.EndUpdate();}
  }
  async void SearchNow(){
   debounce.Stop();Cancel(ref searchCancel);
   var spec=SteamQuery.Parse(query.Text);
   if(spec==null){ShowSearchMessage(T("Enter a valid Steam nickname, profile URL or ID.","Введите корректный ник, ссылку Steam или ID."));return;}
   if(!online()){ShowSearchMessage(T("Public search is off. You can link an Account ID in the Steam menu.","Публичный поиск отключён. Указать Account ID можно в меню Steam."));return;}
   var job=new CancellationTokenSource();searchCancel=job;var token=job.Token;bool all=includeInactive;
   peopleStatus.Text=candidates.Length>0?T("Searching… Previous results are shown below.","Идёт поиск… Ниже результаты прошлого запроса."):T("Searching…","Идёт поиск…");
   peopleList.EmptyText=T("Searching public profiles…","Поиск публичных профилей…");peopleList.Loading=true;peopleList.Invalidate();
   try{
    var result=await Task.Run(()=>search.Search(spec,all,token),token);
    if(IsDisposed||searchCancel!=job)return;
    candidates=result;peopleList.Loading=false;
    peopleList.EmptyText=T("The public index found no match. Try an exact Steam ID or profile link.","В публичном индексе нет совпадений. Попробуйте точный Steam ID или ссылку на профиль.");
    RenderPeople();
    peopleStatus.Text=result.Length==0?"":T("Profiles found: ","Найдено профилей: ")+result.Length;
    foreach(var person in result){
     if(searchCancel!=job||token.IsCancellationRequested)return;
     if(pictures.Images.ContainsKey("steam-"+person.Account))continue;
     var image=await FetchAvatar(person,token);
     if(image==null)continue;
     using(image)if(!IsDisposed&&searchCancel==job){StoreAvatar(person,image);peopleList.Invalidate();}
    }
   }catch(OperationCanceledException){}catch(Exception error){
    if(!IsDisposed&&searchCancel==job){
     string reason=error is ArchiveTransport.CooldownException?T("Public search limit reached. Try again later.","Достигнут лимит публичного поиска. Повторите позже."):
      T("Public search is unavailable. Press Search to retry.","Публичный поиск недоступен. Нажмите «Найти», чтобы повторить.");
     ShowSearchMessage(reason);
    }
   }
  }
  void ShowSearchMessage(string message){
   peopleList.Loading=false;
   peopleList.EmptyText=message;
   peopleStatus.Text=candidates.Length==0?"":message+" "+T("Previous results are shown below.","Ниже результаты прошлого запроса.");
   peopleList.Invalidate();
  }
  async Task<Bitmap> FetchAvatar(SteamPerson person,CancellationToken token){
   Uri url;
   if(!Uri.TryCreate(person.Avatar,UriKind.Absolute,out url)||url.Scheme!="https"||!url.IsDefaultPort||url.UserInfo.Length>0||
    url.Host!="avatars.steamstatic.com"&&url.Host!="avatars.akamai.steamstatic.com")return null;
   try{return await Task.Run(()=>{
    byte[] bytes=ArchiveTransport.Download(url,token,256*1024);using(var data=new MemoryStream(bytes))using(var img=Image.FromStream(data)){
     if(img.Width>512||img.Height>512)return null;return new Bitmap(img,36,36);
    }
   },token);}catch(IOException){return null;}catch(System.Net.WebException){return null;}catch(ArgumentException){return null;}
  }
  public async Task<Bitmap> ReadAccountAvatar(SteamPerson person){
   var key="steam-"+person.Account;
   if(pictures.Images.ContainsKey(key)){var cached=new Bitmap(pictures.Images[key]);ownHeader.SetAvatar(cached);return cached;}
   var result=await FetchAvatar(person,CancellationToken.None);
   if(result!=null&&!IsDisposed&&selectedAccount!=null&&selectedAccount.Account==person.Account){StoreAvatar(person,result);ownHeader.SetAvatar(result);}
   return result;
  }
  void StoreAvatar(SteamPerson person,Image image){
   string key="steam-"+person.Account;
   if(pictures.Images.ContainsKey(key))return;
   if(imageAttempts.Count>=48){string oldest=imageAttempts.OrderBy(k=>k.Value).First().Key;imageAttempts.Remove(oldest);pictures.Images.RemoveByKey(oldest);}
   using(var copy=new Bitmap(image)){pictures.Images.Add(key,new Bitmap(copy));}
   imageAttempts[key]=DateTime.UtcNow;
  }
  void HeroImage(ListViewItem item,int hero){
   if(hero<=0)return;
   var image=heroes.Get(hero);
   if(image==null)return;
   string key="hero-"+hero;
   if(!pictures.Images.ContainsKey(key))pictures.Images.Add(key,new Bitmap(image,36,36));
   item.ImageKey=key;
  }
  void OpenPerson(){
   var person=Chosen<SteamPerson>(peopleList);
   if(person!=null)ShowProfile(person.Account,person.Name,0,9);
  }
  async void RefreshHistory(bool refresh){
   Cancel(ref historyCancel);var job=new CancellationTokenSource();historyCancel=job;var token=job.Token;
   long account=selectedAccount==null?0:selectedAccount.Account;
   bool connected=online()&&account>0;
   historyStatus.Text=T("Reading saved matches…","Чтение сохранённых матчей…");
   try{
    var data=await Task.Run(()=>new{Local=archive.LoadLocal(token),Public=account>0?archive.CachedHistory(account):null},token);
    if(historyCancel!=job||IsDisposed)return;
    local=data.Local;ready=true;
    SetHistory(data.Public,connected?T("Checking public history…","Проверка публичной истории…"):null);
    if(!connected)return;
    var updated=await Task.Run(()=>archive.History(account,refresh,token),token);
    if(historyCancel!=job||IsDisposed)return;
    SetHistory(updated,null);
   }catch(OperationCanceledException){}catch(Exception){
    if(historyCancel==job&&!IsDisposed){historyStatus.Text=T("Public history is temporarily unavailable · saved data remains visible.","Публичная история временно недоступна · сохранённые данные доступны.");ownStatus.Text=historyStatus.Text;}
   }
  }
  void SetHistory(MatchArchive.HistoryCache cache,string message){
   long account=selectedAccount==null?0:selectedAccount.Account;
   rows=MatchArchive.Merge(account,local,cache==null?new ScoutMatch[0]:cache.Rows);
   if(online())AssetLibrary.EnsureHeroes(rows.Take(30).Select(r=>r.Hero).Where(h=>h>0).Distinct().Take(12));
   if(cache!=null&&ReuseHistory!=null)ReuseHistory(cache);
   UpdateHeroes();RenderHistory();
   if(message!=null)historyStatus.Text=message;
   if(cache!=null&&cache.Updated!=default(DateTime))ownStatus.Text+="  ·  "+T("Updated ","Обновлено ")+cache.Updated.ToLocalTime().ToString("g",ScoutProfileData.Culture);
  }
  void UpdateHeroes(){
   int old;filterHeroes.TryGetValue(heroFilter.SelectedIndex,out old);
   var ids=rows.Select(r=>r.Hero).Where(h=>h>0).Distinct().OrderBy(LocalSnapshot.HeroName).ToArray();
   filterHeroes.Clear();
   for(int i=0;i<ids.Length;i++)filterHeroes[i+1]=ids[i];
   bool previous=selecting;selecting=true;
   FillCombo(heroFilter,Array.IndexOf(ids,old)+1,new[]{T("All heroes","Все герои")}.Concat(ids.Select(LocalSnapshot.HeroName)).ToArray());selecting=previous;
  }
  public void RenderHistory(){
   int hero;filterHeroes.TryGetValue(heroFilter.SelectedIndex,out hero);
   int mode=modeFilter.SelectedIndex==1?4:modeFilter.SelectedIndex==2?1:0;
   int outcome=resultFilter.SelectedIndex,period=periodFilter.SelectedIndex;
   long since=period>0?DateTimeOffset.UtcNow.AddDays(-new[]{0,7,30,90}[period]).ToUnixTimeSeconds():0;
   long target;bool hasId=long.TryParse(matchId.Text.Trim(),out target)&&target>0;
   var filtered=rows.Where(m=>(hero==0||m.Hero==hero)&&(mode==0||m.Mode==mode)&&(outcome<=0||m.Won==(outcome==1))&&
    (since==0||m.Start>=since)&&(string.IsNullOrWhiteSpace(matchId.Text)||hasId&&m.Id==target)).ToArray();
   RenderMatches(historyList,filtered.Take(limit));
   RenderMatches(ownList,rows.Take(30));
   historyList.EmptyText=selectedAccount==null?T("Choose a profile to browse your match history.","Выберите профиль для просмотра истории матчей."):T("No matches for these filters.","Матчей с такими фильтрами нет.");
   ownList.EmptyText=T("No match history is available for this account.","Для этого аккаунта нет доступной истории матчей.");
   encounterList.EmptyText=T("Your verified encounters will appear after playing tracked matches.","Здесь появятся игроки из ваших отслеженных матчей.");
   pulseView.UpdateGames(rows);
   pulseView.Visible=rows.Length>0&&own.ClientSize.Height>=460*DeviceDpi/96;
   if(more!=null)more.Enabled=filtered.Length>limit;
   historyStatus.Text=selectedAccount==null?T("Choose a Steam profile to see your history.","Выберите профиль Steam для просмотра истории."):
    Math.Min(filtered.Length,limit)+"/"+filtered.Length+T(" matches · open Match Review or 2D Replay"," матчей · откройте разбор или 2D-повтор");
   ownStatus.Text=selectedAccount==null?T("Sign in through Steam or choose your profile to browse match history.","Войдите через Steam или укажите свой профиль для просмотра истории."):
    T("Latest available matches ","Последние доступные матчи ")+Math.Min(30,rows.Length)+"/"+rows.Length;
   ownStats.Enabled=selectedAccount!=null;
   if(selectedAccount!=null){
    var sample=rows.Where(r=>r.Won.HasValue).Take(30).ToArray();
    var ranked=sample.Where(r=>r.Mode==4).ToArray();
    var badge=rows.Select(r=>r.Value(4)).FirstOrDefault(b=>b.HasValue);
    int main=rows.Where(r=>HeroCatalog.Known(r.Hero)).GroupBy(r=>r.Hero).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).Select(g=>g.Key).FirstOrDefault();
    var combat=rows.Take(30).Where(r=>r.Value(0).HasValue&&r.Value(1).HasValue&&r.Value(2).HasValue).ToArray();
    double? kda=combat.Length==0?null:(double?)combat.Sum(r=>r.Value(0).Value+r.Value(2).Value)/Math.Max(1,combat.Sum(r=>r.Value(1).Value));
    ownHeader.UpdateIdentity(selectedAccount,main,accountStatus+"  ·  "+ScoutView.Rank((int)(badge??0))+
     (main>0?"  ·  "+T("Most played in available history: ","Чаще всего по доступной истории: ")+LocalSnapshot.HeroName(main):"")+"\n"+
     T("Win rate ","Победы ")+Rate(sample)+"  ·  "+T("Ranked ","Рейтинг ")+Rate(ranked)+"  ·  KDA "+ScoutProfileData.N(kda));
    if(main>0&&online()){AssetLibrary.EnsureHeroes(new[]{main});AssetLibrary.EnsureHeroArt(main);}
   }
   RenderContacts();
  }
  string accountStatus;
  static string Rate(ArchiveEntry[] sample){return sample.Length==0?ScoutProfileData.Missing:(100d*sample.Count(r=>r.Won==true)/sample.Length).ToString("0.#",ScoutProfileData.Culture)+"% ("+sample.Length+")";}
  void RenderMatches(ArchiveList list,IEnumerable<ArchiveEntry> source){
   var selection=Chosen<ArchiveEntry>(list);
   int top=list.TopIndex;
   list.BeginUpdate();
   try{
    list.Items.Clear();
    foreach(var game in source){
     var row=new ListViewItem(game.Hero>0?LocalSnapshot.HeroName(game.Hero):ScoutProfileData.Missing){Tag=game};
     HeroImage(row,game.Hero);row.SubItems.Add(game.Id.ToString());row.SubItems.Add(ScoutProfileData.Date(game.Start));row.SubItems.Add(Outcome(game.Won));
     row.SubItems.Add(ScoutProfileData.Duration(game.Duration.HasValue?(int?)game.Duration:null));row.SubItems.Add(game.Mode==4?"Ranked":game.Mode==1?"Unranked":ScoutProfileData.Missing);
     row.SubItems.Add(Count(game.Value(0))+" / "+Count(game.Value(1))+" / "+Count(game.Value(2)));row.SubItems.Add(Count(game.Value(3)));
     int? delta=game.RankDelta;
     row.SubItems.Add(ScoutView.Rank((int)(game.Value(4)??0))+(delta.HasValue?" / "+delta.Value.ToString("+0;-0;0"):""));row.SubItems.Add(game.Sources);
     row.SubItems.Add(game.Local==null?T("History only","Только история"):game.Local.Summary.Players.Length+"/12 · "+game.Local.KnownTotals+T(" totals"," итогов"));
     row.ToolTipText=T("Kills","Убийства")+" · "+game.ValueSource(0)+"\n"+T("Deaths","Смерти")+" · "+game.ValueSource(1)+"\n"+
      T("Assists","Помощь")+" · "+game.ValueSource(2)+"\n"+T("Souls","Души")+" · "+game.ValueSource(3)+"\n"+T("Rank","Ранг")+" · "+game.ValueSource(4);
     if(game.Local!=null)row.ToolTipText+="\n"+T("Complete player totals ","Полных итогов игроков ")+game.Local.KnownTotals+"/12";
     list.Items.Add(row);if(selection!=null&&selection.Id==game.Id)list.SelectItem(row);
    }
   }finally{list.EndUpdate();}
   if(top>0)list.ScrollTo(Math.Min(top,list.Items.Count-1));
  }
  void RenderContacts(){
   if(memory==null||selectedAccount==null){encounterList.Clear();return;}
   var previous=Chosen<PlayerContact>(encounterList);encounterList.BeginUpdate();
   try{
    encounterList.Items.Clear();
    foreach(var contact in memory.RecentContacts(selectedAccount.Account,new HashSet<long>(local.Where(m=>m.Owner==selectedAccount.Account).Select(m=>m.Id)))){
     var row=new ListViewItem(contact.Name){Tag=contact};HeroImage(row,contact.Hero);
     row.SubItems.Add(LocalSnapshot.HeroName(contact.Hero));row.SubItems.Add(contact.Date.ToLocalTime().ToString("d",ScoutProfileData.Culture));
     row.SubItems.Add(contact.Ally?T("Ally","Союзник"):T("Opponent","Противник"));row.SubItems.Add(contact.Count.ToString());
     row.SubItems.Add(contact.Noted?T("Yes","Есть"):"");encounterList.Items.Add(row);if(previous!=null&&previous.Account==contact.Account)encounterList.SelectItem(row);
    }
   }finally{encounterList.EndUpdate();}
  }
  void OpenChosen(ArchiveList list,bool replay=false){var match=Chosen<ArchiveEntry>(list);if(match!=null)OpenDirect(match.Id,match.Local,replay);}
  void OpenDirect(long id,ArchiveMatch saved,bool replay){if(DirectMatch!=null)DirectMatch(id,replay);else ShowMatch(id,saved);}
  void OpenFromHistory(){
   string text=matchId.Text.Trim();
   if(text.Length==0){OpenChosen(historyList);return;}
   long id;
   if(!long.TryParse(text,out id)||id<=0){historyStatus.Text=T("Enter a numeric match ID.","Введите числовой ID матча.");return;}
   OpenDirect(id,local.FirstOrDefault(m=>m.Id==id),false);
  }
  public void OpenHistorical(long id,ArchiveMatch existing=null,Action back=null){
   returnFromArchive=back;ShowMatch(id,existing);
  }
  Action returnFromArchive;
  bool lastMatch;
  async void ShowMatch(long id,ArchiveMatch saved,bool last=false){
   if(id<=0)return;
   Cancel(ref rosterCancel);var job=new CancellationTokenSource();rosterCancel=job;var token=job.Token;
   selectedId=id;lastMatch=last;rosterPage=page;selectedRoster=null;rosterNames.Clear();rosterList.Clear();LayoutPage();
   rosterList.EmptyText=T("Loading the recorded roster…","Загрузка записанного состава…");rosterList.Loading=true;
   rosterStatus.Text=RosterTitle(id)+"  ·  "+T("Loading…","Загрузка…");
   try{
    var fallback=saved??await Task.Run(()=>archive.CachedDetails(id),token);
    if(rosterCancel!=job||IsDisposed)return;
    if(fallback!=null)RenderRoster(fallback);
    if(online()){
     var requested=await Task.Run(()=>archive.Details(id,token),token);
     if(rosterCancel!=job||IsDisposed)return;
     var chosen=MatchArchive.BestRoster(fallback,requested);
     if(chosen!=null)RenderRoster(chosen);
     if(chosen!=null){
      var missing=chosen.Summary.Players.Where(p=>p.AccountId>0&&string.IsNullOrWhiteSpace(p.Name)).Select(p=>p.AccountId).ToArray();
      if(missing.Length>0){
       var names=await Task.Run(()=>search.Resolve(missing,token),token);
       if(rosterCancel!=job||IsDisposed)return;
       rosterNames=names.ToDictionary(p=>p.Account);RenderRoster(chosen);
      }
     }
    }
    if(selectedRoster==null){rosterStatus.Text=RosterTitle(id);rosterList.EmptyText=T("No saved roster is available for this match.","Сохранённый состав для этого матча недоступен.");rosterList.Invalidate();}
   }catch(OperationCanceledException){}catch(Exception){
    if(rosterCancel==job&&!IsDisposed&&selectedRoster==null){rosterStatus.Text=RosterTitle(id);rosterList.EmptyText=T("Public metadata is unavailable.","Публичные метаданные недоступны.");rosterList.Invalidate();}
   }finally{if(rosterCancel==job&&!IsDisposed){rosterList.Loading=false;rosterList.Invalidate();}}
  }
  string RosterTitle(long id){return (lastMatch?T("Last match","Последний матч"):T("Historical match","Исторический матч"))+" #"+id;}
  string RosterName(Player player){
   SteamPerson info;
   return !string.IsNullOrWhiteSpace(player.Name)?player.Name:rosterNames.TryGetValue(player.AccountId,out info)?
    info.Name+T(" · current Steam name"," · текущий ник Steam"):player.AccountId>0?"Account "+player.AccountId:T("Unknown account","Аккаунт неизвестен");
  }
  void RenderRoster(ArchiveMatch match){
   selectedRoster=match;
   var selected=Chosen<Player>(rosterList);
   var summary=match.Summary;
   if(online())AssetLibrary.EnsureHeroes(summary.Players.Select(p=>p.Hero));
   rosterStatus.Text=RosterTitle(match.Id)+"  ·  "+summary.Players.Length+"/12  ·  "+
    (summary.Source=="local-capture"?T("Local roster","Локальный состав"):summary.Source=="archive-merged"?T("Local + public metadata","Локальные + публичные данные"):T("Public metadata","Публичные метаданные"))+
    "  ·  "+match.KnownTotals+T(" complete stat lines"," строк с полной статистикой");
   rosterList.BeginUpdate();
   try{
    rosterList.Items.Clear();rosterList.Groups.Clear();
    foreach(int team in new[]{2,3}){
     var group=new ListViewGroup(Patrons.Name(team)+(summary.WinningTeam.HasValue?"  ·  "+Outcome(summary.WinningTeam==team):""));rosterList.Groups.Add(group);
     foreach(var p in summary.Players.Where(p=>p.Team==team)){
      var row=new ListViewItem(RosterName(p),group){Tag=p};HeroImage(row,p.Hero);
      row.SubItems.Add(HeroCatalog.Name(p.Hero));row.SubItems.Add(ScoutView.Rank(p.RankBadge??0));row.SubItems.Add(Count(p.Kills)+" / "+Count(p.Deaths)+" / "+Count(p.Assists));
      row.SubItems.Add(Count(p.Souls));row.SubItems.Add(Count(p.Damage));row.SubItems.Add(Count(p.ObjectDamage));row.SubItems.Add(Count(p.Healing));
      row.SubItems.Add(memory!=null&&memory.HasNote(p.AccountId)?T("Yes","Есть"):"");
      row.SubItems.Add(p.HistoricalWinStreak>=6?T("Win streak ×","Серия побед ×")+p.HistoricalWinStreak.Value:"");rosterList.Items.Add(row);
      if(selected!=null&&(p.AccountId>0?p.AccountId==selected.AccountId:p.Slot==selected.Slot))rosterList.SelectItem(row);
     }
    }
   }finally{rosterList.EndUpdate();}
  }
  string LinkedName(Player player){SteamPerson current;return rosterNames.TryGetValue(player.AccountId,out current)?current.Name:RosterName(player);}
  void OpenRosterPlayer(){var player=Chosen<Player>(rosterList);if(player!=null&&player.AccountId>0)ShowProfile(player.AccountId,LinkedName(player),player.Hero,rosterPage);}
  void EditRosterNote(){var player=Chosen<Player>(rosterList);if(player!=null&&player.AccountId>0&&memory!=null){PlayerMemoryWindow.Edit(FindForm(),memory,player.AccountId,LinkedName(player));RenderRoster(selectedRoster);}}
 }
}
