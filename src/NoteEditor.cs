using System;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class NoteEditor:WorkspaceDialog {
  readonly PlayerMemory store;
  readonly NoteDraft draft;
  readonly Action<long> review;
  readonly FlowLayoutPanel chips=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true};
  readonly FlowLayoutPanel tagEditor=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=true};
  readonly FlowLayoutPanel palette=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(0)};
  readonly WorkspaceInput tagName=new WorkspaceInput(T("Tag name","Название метки")){Width=218};
  readonly WorkspaceInput text=new WorkspaceInput(T("My observations","Мои наблюдения"),true){Dock=DockStyle.Fill};
  readonly Label feedback=new Label{Dock=DockStyle.Bottom,Height=26,ForeColor=WorkspaceSkin.Warning};
  readonly Label count=new Label{Dock=DockStyle.Bottom,Height=22,TextAlign=ContentAlignment.MiddleRight,ForeColor=WorkspaceSkin.Muted};
  readonly PopupMenu menu;
  int editing=-1,color;
  bool editingTag;
  bool committed;
  public bool Saved{get;private set;}
  public long OpenAfter{get;private set;}
  static string T(string en,string ru){return L.Choose(en,ru);}
  static Label Label(string caption,int height,bool heading=false){
   return new Label{Dock=DockStyle.Top,Height=height,Text=caption,AutoEllipsis=true,
    ForeColor=heading?WorkspaceSkin.Gold:WorkspaceSkin.Muted,Font=new Font("Segoe UI",heading?11:9.5f,heading?FontStyle.Bold:FontStyle.Regular)};
  }
  static Button Button(string caption,Action pressed,bool primary=false){
   var button=new Button{Text=caption,AutoSize=true,Margin=new Padding(4,2,4,2)};
   WorkspaceSkin.ButtonStyle(button,primary);button.Click+=(s,e)=>pressed();return button;
  }
  public NoteEditor(PlayerMemory store,long account,string name,string rank,string avatar,Action<long> review)
   :base(T("Personal note","Личная заметка"),710,590){
   this.store=store;this.review=review;draft=new NoteDraft(store,account,name);menu=new PopupMenu(this);
   var identity=new Panel{Dock=DockStyle.Top,Height=88};
   var portrait=new PictureBox{Size=new Size(51,51),Location=new Point(0,4),SizeMode=PictureBoxSizeMode.Zoom,BackColor=WorkspaceSkin.Elevated};
   if(!string.IsNullOrEmpty(avatar)&&File.Exists(avatar))try{using(var original=Image.FromFile(avatar))portrait.Image=new Bitmap(original,51,51);}
   catch(ArgumentException){}catch(IOException){}
   if(portrait.Image==null)portrait.Paint+=(s,e)=>ProfileVisuals.Portrait(e.Graphics,null,portrait.ClientRectangle,name);
   portrait.Disposed+=(s,e)=>{if(portrait.Image!=null)portrait.Image.Dispose();};
   var caption=new Label{Text=name,Font=new Font("Palatino Linotype",20,FontStyle.Bold),ForeColor=WorkspaceSkin.Text,Location=new Point(64,0),
    Height=39,AutoEllipsis=true,Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top,Width=553};
   var privacy=new Label{Text=T("Private on this device","Видна только вам · на этом устройстве"),Location=new Point(64,61),AutoSize=true,ForeColor=WorkspaceSkin.Muted};
   var stamp=new Label{Text=(string.IsNullOrEmpty(rank)?"":rank+" · ")+T("Steam Account ID ","Steam Account ID ")+account,
    Location=new Point(64,40),AutoSize=true,ForeColor=WorkspaceSkin.Gold};
   identity.Controls.AddRange(new Control[]{portrait,caption,stamp,privacy});
   tagName.Field.MaxLength=NoteDraft.MaxTag;tagName.Placeholder(T("Type a tag","Введите метку"));
   var apply=Button(T("Apply tag","Применить"),ApplyTag,true);
   var closeTag=Button(T("Cancel tag edit","Отменить правку"),CloseTag);
   tagEditor.Controls.AddRange(new Control[]{tagName,palette,apply,closeTag});
   tagEditor.Visible=false;
   tagName.Field.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;ApplyTag();}};
   var tags=new FlowLayoutPanel{Dock=DockStyle.Top,AutoSize=true,WrapContents=false};
   var add=Button(T("+ Add tag","+ Добавить метку"),()=>EditTag(-1));
   var existing=Button(T("Saved tags","Мои метки"),()=>{});
   existing.Click+=(s,e)=>SavedTags(existing);
   tags.Controls.AddRange(new Control[]{add,existing});tags.Enabled=!store.ReadOnly;
   text.Field.MaxLength=NoteDraft.MaxText;text.Field.Text=draft.Text;text.Field.ReadOnly=store.ReadOnly;
   text.Field.TextChanged+=(s,e)=>{draft.Text=text.Field.Text;UpdateCount();};
   UpdateCount();
   var encounters=store.Encounters(account);
   var last=encounters.FirstOrDefault();
   var meeting=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=last==null?0:67};
   if(last!=null){
    meeting.WrapContents=true;
    var line=Label(T("Our matches","Наши встречи")+" · "+ScoutProfileData.MatchCount(encounters.Length)+" · "+
     last.Date.ToLocalTime().ToString("d",ScoutProfileData.Culture)+" · "+
     (last.Team==last.OwnTeam?T("Teammate","Союзник"):T("Opponent","Противник")),28,true);
    line.Width=616;meeting.Controls.Add(line);meeting.SizeChanged+=(s,e)=>line.Width=Math.Max(100,meeting.ClientSize.Width-8);
    if(review!=null)meeting.Controls.Add(Button(T("Open last match","Открыть последнюю встречу"),()=>OpenMatch(last.Match)));
   }
   var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=46,FlowDirection=FlowDirection.RightToLeft};
   var save=Button(T("Save note","Сохранить заметку"),Save,true);save.Enabled=!store.ReadOnly;
   var cancel=Button(T("Cancel","Отмена"),Close);
   var options=Button(T("More","Ещё"),()=>{});
   options.Enabled=draft.Original!=null&&!store.ReadOnly;
   options.Click+=(s,e)=>{menu.Reset();menu.Add(T("Delete note","Удалить заметку"),Delete);menu.Show(options,new Point(0,options.Height),true);};
   actions.Controls.AddRange(new Control[]{save,cancel,options});
   Controls.Add(text);Controls.Add(count);Controls.Add(meeting);Controls.Add(feedback);Controls.Add(actions);
   Controls.Add(Label(T("For example, often rotates after clearing a wave.","Например, часто уходит на соседнюю линию после зачистки волны."),25));
   Controls.Add(Label(T("My observations","Мои наблюдения"),30,true));
   Controls.Add(tagEditor);Controls.Add(chips);Controls.Add(tags);
   Controls.Add(Label(T("Personal tags","Личные метки"),25,true));Controls.Add(identity);
   FormClosing+=(s,e)=>{
    if(committed||(!draft.Dirty&&!editingTag))return;
    var answer=PromptClose();
    if(answer==DialogResult.No)return;
    if(answer==DialogResult.Yes&&!editingTag){
     try{draft.Save(store);Saved=committed=true;return;}
     catch(Exception error){Report(error);}
    }
    if(answer==DialogResult.Yes&&editingTag)feedback.Text=T("Apply or cancel the tag edit first.","Примените или отмените правку метки.");
    e.Cancel=true;
   };
   CancelButton=cancel;ActiveControl=text.Field;RebuildChips();
  }
  DialogResult PromptClose(){
   string title=T("Unsaved changes","Несохранённые изменения");
   using(var dialog=new WorkspaceDialog(title,530,150)){
    var caption=Label(title,33,true);
    var actions=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=46,FlowDirection=FlowDirection.RightToLeft};
    var save=Button(T("Save note","Сохранить заметку"),()=>dialog.DialogResult=DialogResult.Yes,true);
    var discard=Button(T("Discard changes","Не сохранять"),()=>dialog.DialogResult=DialogResult.No);
    var keep=Button(T("Keep editing","Продолжить"),()=>dialog.DialogResult=DialogResult.Cancel);
    actions.Controls.AddRange(new Control[]{save,discard,keep});
    dialog.Controls.Add(actions);dialog.Controls.Add(caption);dialog.CancelButton=keep;dialog.ActiveControl=keep;
    return dialog.ShowDialog(this);
   }
  }
  void UpdateCount(){count.Text=draft.Text.Length+"/"+NoteDraft.MaxText;}
  void EditTag(int index){
   if(index<0&&draft.Tags.Count>=NoteDraft.MaxTags){feedback.Text=T("You can add up to six tags.","Можно добавить до шести меток.");return;}
   editing=index;tagName.Field.Text=index<0?"":draft.Tags[index].Name;color=index<0?NoteDraft.Palette[0]:draft.Tags[index].Color;
   RebuildPalette();editingTag=true;tagEditor.Visible=true;tagName.Field.Focus();tagName.Field.SelectAll();
  }
  void CloseTag(){editingTag=false;tagEditor.Visible=false;feedback.Text="";}
  void ApplyTag(){
   string label=tagName.Field.Text.Trim();
   if(label.Length==0||draft.Tags.Where((t,i)=>i!=editing).Any(t=>string.Equals(t.Name,label,StringComparison.OrdinalIgnoreCase))){
    feedback.Text=T("Enter a unique tag name.","Введите новое название метки.");return;
   }
   var tag=new PersonalTag{Name=label,Color=color};
   if(editing<0)draft.Tags.Add(tag);else draft.Tags[editing]=tag;
   CloseTag();RebuildChips();
  }
  void SavedTags(Button anchor){
   menu.Reset();
   foreach(var tag in NoteDraft.Suggestions(store).Where(t=>!draft.Tags.Any(current=>string.Equals(current.Name,t.Name,StringComparison.OrdinalIgnoreCase)))){
    var choice=tag;menu.Add(tag.Name,()=>{EditTag(-1);if(tagEditor.Visible){tagName.Field.Text=choice.Name;color=choice.Color;ApplyTag();}});
   }
   if(menu.Count==0)menu.Add(T("No saved tags to add","Нет сохранённых меток для добавления"));
   menu.Show(anchor,new Point(0,anchor.Height));
  }
  static Color Swatch(int value){return Color.FromArgb(unchecked((int)0xff000000)|value);}
  void RebuildPalette(){
   while(palette.Controls.Count>0)palette.Controls[0].Dispose();
   foreach(int option in NoteDraft.Palette.Concat(new[]{color}).Distinct()){
    int choice=option;var chip=Button(option==color?"✓":" ",()=>{color=choice;RebuildPalette();});chip.AutoSize=false;chip.Width=29;chip.Height=29;chip.Margin=new Padding(2,5,2,5);
    chip.AccessibleName=T("Tag color ","Цвет метки ")+option.ToString("X6",CultureInfo.InvariantCulture);chip.BackColor=Swatch(option);chip.ForeColor=WorkspaceSkin.Background;
    chip.FlatAppearance.MouseOverBackColor=Swatch(option);chip.FlatAppearance.MouseDownBackColor=Swatch(option);
    palette.Controls.Add(chip);
   }
  }
  void RebuildChips(){
   while(chips.Controls.Count>0)chips.Controls[0].Dispose();
   for(int i=0;i<draft.Tags.Count;i++){
    int index=i;var tag=draft.Tags[i];
    var edit=Button("◆  "+tag.Name,()=>EditTag(index));edit.ForeColor=Swatch(tag.Color);edit.Enabled=!store.ReadOnly;
    var remove=Button("×",()=>{CloseTag();draft.Tags.RemoveAt(index);RebuildChips();});remove.AutoSize=false;remove.Width=34;remove.Enabled=!store.ReadOnly;
    remove.AccessibleName=T("Remove ","Удалить метку ")+tag.Name;
    var pair=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=new Padding(0,0,4,4),BackColor=WorkspaceSkin.Solid};
    pair.Controls.AddRange(new Control[]{edit,remove});chips.Controls.Add(pair);
   }
  }
  void OpenMatch(long match){
   OpenAfter=match;
   Close();
   if(Visible)OpenAfter=0;
  }
  void Save(){
   if(editingTag){feedback.Text=T("Apply or cancel the tag edit first.","Примените или отмените правку метки.");return;}
   Finish(()=>draft.Save(store));
  }
  void Delete(){
   if(Confirm(this,T("Delete note","Удалить заметку"),
    T("Delete this note and its tags from this device?","Удалить заметку и её метки с этого устройства?"),T("Delete","Удалить"),true))
    Finish(()=>store.DeleteNote(draft.Account));
  }
  void Finish(Action operation){
   try{operation();committed=true;Saved=true;Close();}
   catch(Exception error){Report(error);}
  }
  void Report(Exception error){
   Log.Write("Save personal note",error);feedback.Text=error is InvalidOperationException?error.Message:
    T("Could not save the note. Try again.","Не удалось сохранить заметку. Повторите попытку.");
  }
  protected override void Dispose(bool disposing){if(disposing&&menu!=null)menu.Dispose();base.Dispose(disposing);}
 }
}
