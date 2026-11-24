using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed partial class OverlayApplication {
  SteamAccountClient steamAccount;
  ConfirmedSteam confirmedSteam;
  SteamPerson accountPerson;
  CancellationTokenSource steamAction;
  bool steamBusy,accountInitialized;
  string accountNotice="";
  static string AccountText(string en,string ru){return L.Choose(en,ru);}
  void SetupAccount(){
   steamAccount=new SteamAccountClient(Environment.GetEnvironmentVariable("DEADLOCK_STEAM_AUTH_ORIGIN"),SettingsManager.Folder);
   if(steamAccount.Ready)playerSearch.ResolveVanity=steamAccount.ResolveVanity;
   window.SteamMenu+=()=>{if(steamAccount.Ready&&accountPerson==null&&!steamBusy&&accountNotice.Length==0)SignIn();else ShowAccountMenu();};
   window.AccountLanguageChanged+=()=>{accountNotice="";UpdateAccount();if(accountPerson!=null)RefreshAccountPerson();};
   window.UseLocalAccount+=ChooseSteamId;
   archiveWorkspace.AccountMenu+=ShowAccountMenu;
   archiveWorkspace.ChooseLocalAccount+=ChooseSteamId;
   archiveWorkspace.FindAccount+=()=>window.SelectPage(9);
   if(steamAccount.Ready)archiveWorkspace.SignInAccount+=SignIn;
   archiveWorkspace.LinkRequested+=LinkProfile;
   UpdateAccount();
   window.Shown+=(s,e)=>{if(!accountInitialized){accountInitialized=true;RestoreAccount();}};
  }
  void UpdateAccount(){
   var old=accountPerson;
   long id=confirmedSteam==null?settings.LinkedSteamAccount:confirmedSteam.Account;
   if(old==null||id!=old.Account){
    string name=id==settings.LinkedSteamAccount&&settings.LinkedSteamName.Length>0?settings.LinkedSteamName:"Account "+id;
    accountPerson=id>0?new SteamPerson{Account=id,Name=name}:null;
   }
   var status=confirmedSteam!=null?AccountText("Steam Verified","Подтверждено Steam"):accountPerson!=null?AccountText("Local Linked Profile","Локально выбранный профиль"):AccountText("Guest","Гость");
   var official=accountPerson==null&&steamAccount.Ready&&!steamBusy?SteamAccountImages.SignIn():null;
   string guest=steamBusy?AccountText("Steam sign-in pending ▾","Подтверждение Steam ▾"):!steamAccount.Ready?
    AccountText("Steam sign-in unavailable ▾","Вход Steam недоступен ▾"):AccountText("Steam account ▾","Аккаунт Steam ▾");
   window.SetSteamCaption(official!=null?"":accountPerson==null?guest:SteamPerson.ShortName(accountPerson.Name)+" ▾",official);
   window.SetLocalAccountChoice(!steamAccount.Ready&&accountPerson==null);
   archiveWorkspace.SetAccount(accountPerson,status);
  }
  void ShowAccountMenu(){
   if(closing||window.IsDisposed)return;
   var menu=window.SteamCommands();
   Action<string,Action> item=(label,action)=>menu.Add(label,action);
   if(!string.IsNullOrEmpty(accountNotice))menu.Add(accountNotice);
   if(steamBusy)item(AccountText("Cancel Steam sign-in","Отменить вход через Steam"),()=>{CancelSteam();accountNotice="";UpdateAccount();});
   else if(confirmedSteam==null){
    if(steamAccount.Ready)item(AccountText("Sign in through Steam","Войти через Steam"),SignIn);
    else menu.Add(AccountText("Steam sign-in unavailable","Вход Steam недоступен"));
   }
   if(accountPerson!=null){
    item(AccountText("My Profile","Мой профиль"),()=>window.SelectPage(10));
    item(AccountText("Match History","История матчей"),()=>window.SelectPage(8));
    item(AccountText("Open Steam","Открыть Steam"),()=>Process.Start(accountPerson.ProfileUrl));
    item(AccountText("Refresh profile and history","Обновить профиль и историю"),()=>{RefreshAccountPerson();archiveWorkspace.RefreshAccount();});
   }
   item(AccountText("Use local profile","Выбрать локальный профиль"),ChooseSteamId);
   item(AccountText("Find a Steam profile","Найти профиль Steam"),()=>window.SelectPage(9));
   long detected=PlayerInsightEngine.AccountId(localSteamId);
   if(detected>0&&(accountPerson==null||accountPerson.Account!=detected))item(AccountText("Use locally detected profile","Выбрать локально найденный профиль"),()=>LinkProfile(new SteamPerson{Account=detected,Name="Account "+detected}));
   if(accountPerson!=null)item(AccountText("Sign out","Выйти"),SignOut);
   window.ShowSteamMenu();
  }
  void ChooseSteamId(){
   string caption=AccountText("Choose local profile","Выбрать локальный профиль");
   using(var form=new WorkspaceDialog(caption,620,298)){
    var title=new Label{Text=caption,Dock=DockStyle.Top,Height=44,ForeColor=WorkspaceSkin.Gold,
     Font=new Font("Palatino Linotype",19,FontStyle.Bold)};
    var hint=new Label{Text=AccountText("Enter a Steam Account ID, SteamID64 or a /profiles/ link.",
     "Введите Steam Account ID, SteamID64 или ссылку /profiles/."),Dock=DockStyle.Top,Height=35};
    var field=new WorkspaceInput(hint.Text){Dock=DockStyle.Top};
    var input=field.Field;input.MaxLength=240;field.Placeholder(AccountText("Steam ID or profile link","Steam ID или ссылка на профиль"));
    var status=new Label{Text=AccountText("Used for My Profile and match history on this device.",
     "На этом устройстве профиль используется для статистики и истории матчей."),Dock=DockStyle.Fill,
     ForeColor=WorkspaceSkin.Muted,Padding=new Padding(0,12,0,0)};
    var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=44,FlowDirection=FlowDirection.RightToLeft};
    var inspect=new Button{Text=AccountText("Preview","Предпросмотр"),Width=136};
    var button=new Button{Text=AccountText("Choose profile","Выбрать профиль"),Width=173,Enabled=false};
    var close=new Button{Text=AccountText("Cancel","Отмена"),Width=101,DialogResult=DialogResult.Cancel};
    WorkspaceSkin.ButtonStyle(button,true);WorkspaceSkin.ButtonStyle(inspect);WorkspaceSkin.ButtonStyle(close);
    bar.Controls.Add(button);bar.Controls.Add(inspect);bar.Controls.Add(close);
    SteamPerson candidate=null;
    CancellationTokenSource lookup=null;
    input.TextChanged+=(s,e)=>{
     var stale=lookup;lookup=null;if(stale!=null)stale.Cancel();
     candidate=null;button.Enabled=false;inspect.Enabled=true;form.AcceptButton=inspect;
     status.ForeColor=WorkspaceSkin.Muted;status.Text=AccountText("Used on this device.","Используется на этом устройстве.");
    };
    form.FormClosed+=(s,e)=>{var stale=lookup;lookup=null;if(stale!=null)stale.Cancel();};
    inspect.Click+=async (s,e)=>{
     var choice=SteamQuery.Parse(input.Text);
     if(choice==null||choice.Account==0){
      status.ForeColor=WorkspaceSkin.Warning;
      status.Text=AccountText("Enter a numeric ID or choose a candidate in Player Search.","Введите числовой ID или выберите профиль в поиске.");
      input.Focus();return;
     }
     var job=new CancellationTokenSource();lookup=job;inspect.Enabled=false;
     status.ForeColor=WorkspaceSkin.Muted;status.Text=AccountText("Looking up public profile…","Ищем публичный профиль…");
     SteamPerson person=null;string source="";bool latest;
     try{
      if(settings.Scout.Network){
       var token=job.Token;
       person=await Task.Run(()=>playerSearch.Search(SteamQuery.Numeric(choice.Account,false),true,token)
        .FirstOrDefault(p=>p.Account==choice.Account),token);
      }
     }catch(OperationCanceledException){return;}
     catch(Exception){source=AccountText("Public lookup unavailable","Публичный поиск недоступен");}
     finally{
      latest=lookup==job;
      if(latest){lookup=null;inspect.Enabled=true;}
      job.Dispose();
     }
     if(!latest||form.IsDisposed||!form.Visible)return;
     candidate=person??new SteamPerson{Account=choice.Account,Name="Account "+choice.Account};
     status.ForeColor=person==null?WorkspaceSkin.Muted:WorkspaceSkin.Teal;
     if(source.Length==0)source=person==null?AccountText("Local ID","Локальный ID"):AccountText("Public profile","Публичный профиль");
     status.Text=source+" · "+candidate.Name+" · "+candidate.Account;
     button.Enabled=true;form.AcceptButton=button;
    };
    button.Click+=(s,e)=>{if(candidate!=null)form.DialogResult=DialogResult.OK;};
    form.Controls.Add(status);form.Controls.Add(field);form.Controls.Add(hint);form.Controls.Add(title);form.Controls.Add(bar);
    form.AcceptButton=inspect;form.CancelButton=close;form.ActiveControl=input;
    if(form.ShowDialog(window)==DialogResult.OK&&candidate!=null)LinkProfile(candidate);
   }
  }
  void LinkProfile(SteamPerson person){
   if(person==null||person.Account<=0||person.Account>uint.MaxValue)return;
   if(confirmedSteam!=null)SignOut();else CancelSteam();
   settings.LinkedSteamAccount=person.Account;settings.LinkedSteamName=person.Name??"";
   SettingsManager.Save(settings);
   accountPerson=person;accountNotice="";
   UpdateAccount();window.SelectPage(10);RefreshAccountPerson();
  }
  void CancelSteam(){
   var cancel=steamAction;steamAction=null;steamBusy=false;
   if(cancel!=null)cancel.Cancel();
  }
  async void RestoreAccount(){
   if(!steamAccount.Ready){RefreshAccountPerson();return;}
   var job=new CancellationTokenSource();steamAction=job;var token=job.Token;
   try{
    var restored=await Task.Run(()=>steamAccount.Restore(token),token);
    if(closing||steamAction!=job)return;
    confirmedSteam=restored;UpdateAccount();RefreshAccountPerson();
   }catch(Exception){if(!closing&&steamAction==job)accountNotice=AccountText("Steam confirmation service unavailable","Сервис подтверждения Steam недоступен");}
   finally{if(steamAction==job)steamAction=null;job.Dispose();}
  }
  async void SignIn(){
   if(steamBusy||!steamAccount.Ready)return;
   CancelSteam();steamBusy=true;accountNotice="";UpdateAccount();
   var job=new CancellationTokenSource();steamAction=job;var token=job.Token;
   try{
    var verified=await steamAccount.SignIn(url=>Process.Start(url),token);
    if(closing||steamAction!=job)return;
    if(verified==null){accountNotice=AccountText("Sign-in cancelled or expired","Вход отменён или время истекло");return;}
    confirmedSteam=verified;
    try{steamAccount.Remember(verified);}catch(Exception){accountNotice=AccountText("Confirmed for this run. Session could not be saved.","Вход подтверждён до закрытия программы. Сохранить сеанс не удалось.");}
    UpdateAccount();window.SelectPage(10);RefreshAccountPerson();
   }catch(OperationCanceledException){}catch(Exception){
    if(!closing&&steamAction==job)accountNotice=AccountText("Steam confirmation failed · retry from this menu","Подтверждение Steam не удалось · повторите из этого меню");
   }finally{if(steamAction==job){steamAction=null;steamBusy=false;if(!closing)UpdateAccount();}job.Dispose();}
  }
  async void SignOut(){
   CancelSteam();
   var old=confirmedSteam;confirmedSteam=null;accountPerson=null;accountNotice="";
   settings.LinkedSteamAccount=0;settings.LinkedSteamName="";
   try{steamAccount.Forget();SettingsManager.Save(settings);}
   catch(Exception){accountNotice=AccountText("Could not clear the saved session","Не удалось очистить сохранённый сеанс");}
   UpdateAccount();
   try{await Task.Run(()=>steamAccount.Revoke(old,CancellationToken.None));}catch(Exception){
    if(!closing&&accountPerson==null)accountNotice=AccountText("Signed out locally. Service unavailable for revocation.","Локальный выход выполнен. Сервис отзыва недоступен.");
   }
  }
  async void RefreshAccountPerson(){
   var active=accountPerson;
   if(active==null||!settings.Scout.Network)return;
   try{
    var fresh=await Task.Run(()=>playerSearch.Search(SteamQuery.Numeric(active.Account,false),true,CancellationToken.None).FirstOrDefault());
    if(closing||fresh==null||accountPerson==null||accountPerson.Account!=active.Account)return;
    accountPerson=fresh;UpdateAccount();
    using(var avatar=await archiveWorkspace.ReadAccountAvatar(fresh)){
     if(avatar!=null&&!closing&&accountPerson==fresh)window.SetSteamCaption(SteamPerson.ShortName(fresh.Name)+" ▾",SteamAccountImages.Round(avatar));
    }
   }catch(Exception){/* Identity remains available from the saved link or confirmed session. */}
  }
  void ExpireAccount(){
   if(confirmedSteam!=null&&confirmedSteam.Expires<=DateTimeOffset.UtcNow.ToUnixTimeSeconds()){
    confirmedSteam=null;accountPerson=null;try{steamAccount.Forget();}catch(System.IO.IOException){}
    UpdateAccount();accountNotice=AccountText("Steam session expired · sign in again","Сеанс Steam истёк · войдите снова");
   }
  }
 }

 static class SteamAccountImages {
  public static Bitmap Round(Image source){
   var bmp=new Bitmap(29,29);
   using(var g=Graphics.FromImage(bmp))using(var path=new GraphicsPath()){
    g.SmoothingMode=SmoothingMode.AntiAlias;path.AddEllipse(0,0,29,29);g.SetClip(path);g.DrawImage(source,0,0,29,29);
   }
   return bmp;
  }
  public static Bitmap SignIn(){
   try{using(var image=Image.FromFile(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","brand","steam-signin.png")))return new Bitmap(image);}
   catch(System.IO.IOException){return null;}catch(ArgumentException){return null;}
  }
 }
}
