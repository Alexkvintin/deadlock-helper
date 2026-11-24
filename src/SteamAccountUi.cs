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
   using(var form=new Form{Text=AccountText("Choose Steam profile","Выбрать профиль Steam"),Size=new Size(540,193),
    BackColor=WorkspaceSkin.Solid,ForeColor=WorkspaceSkin.Text,StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false,
    AutoScaleMode=AutoScaleMode.Dpi,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
    Font=new Font("Segoe UI",10),Padding=new Padding(16)}){
    var hint=new Label{Text=AccountText("Steam Account ID, SteamID64 or /profiles/ link","Steam Account ID, SteamID64 или ссылка /profiles/"),Dock=DockStyle.Top,Height=39};
    var input=new TextBox{Dock=DockStyle.Top,MaxLength=240,BackColor=WorkspaceSkin.Glass,ForeColor=WorkspaceSkin.Text};
    var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=44,FlowDirection=FlowDirection.RightToLeft};
    var button=new Button{Text=AccountText("Link locally","Привязать локально"),Width=173};
    var close=new Button{Text=AccountText("Cancel","Отмена"),Width=101,DialogResult=DialogResult.Cancel};
    bar.Controls.Add(button);bar.Controls.Add(close);Theme.Skin(bar);
    SteamQuery choice=null;
    button.Click+=(s,e)=>{choice=SteamQuery.Parse(input.Text);if(choice==null||choice.Account==0){hint.Text=AccountText("Enter a numeric account or choose a candidate in Player Search.","Введите числовой ID или выберите профиль в поиске.");return;}form.DialogResult=DialogResult.OK;};
    form.Controls.Add(input);form.Controls.Add(hint);form.Controls.Add(bar);form.AcceptButton=button;form.CancelButton=close;
    if(form.ShowDialog(window)==DialogResult.OK)LinkProfile(new SteamPerson{Account=choice.Account,Name="Account "+choice.Account});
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
