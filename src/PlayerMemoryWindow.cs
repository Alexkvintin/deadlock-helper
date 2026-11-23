using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public static class PlayerMemoryWindow {
  static string T(string en,string ru){return L.Choose(en,ru);}
  static Form Window(string title,int width,int height){
   var form=new Form{Text=title,Size=new Size(width,height),MinimumSize=new Size(470,385),
    AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,BackColor=Theme.Background,ForeColor=Theme.Ink,
    Font=new Font("Segoe UI",10),StartPosition=FormStartPosition.CenterParent,ShowInTaskbar=false};
   form.Shown+=(s,e)=>Design.Fit(form);
   return form;
  }
  static Button Button(string text,Action action){
   var button=new Button{Text=text,AutoSize=true,Height=33,FlatStyle=FlatStyle.Flat};
   button.Click+=(s,e)=>action();return button;
  }
  static void Attempt(Form owner,Action action){
   try{action();}catch(Exception e){MessageBox.Show(owner,e.Message,T("Player notes","Заметки об игроках"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  }
  public static void Edit(IWin32Window owner,PlayerMemory store,long account,string name){
   if(store==null||account<=0||account>uint.MaxValue)return;
   var original=store.Note(account);
   using(var form=Window(T("Personal note","Личная заметка")+" · "+name,690,500)){
    var hint=new Label{Dock=DockStyle.Top,Height=38,Text=T("Private on this device · your own observations","Хранится на этом устройстве · ваши личные наблюдения"),ForeColor=Theme.Muted};
    var text=new TextBox{Dock=DockStyle.Fill,Multiline=true,ScrollBars=ScrollBars.Vertical,MaxLength=2000,Text=original==null?"":original.Text,BackColor=Theme.Card,ForeColor=Theme.Ink};
    var labels=new TableLayoutPanel{Dock=DockStyle.Top,Height=150,ColumnCount=2,RowCount=3};
    labels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));labels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
    var names=new TextBox[6];var colors=new Color[6];var colorButtons=new Button[6];
    for(int i=0;i<6;i++){
     int iTag=i;var existing=original!=null&&i<original.Tags.Length?original.Tags[i]:null;
     colors[i]=existing==null?Theme.Green:Color.FromArgb(unchecked((int)0xff000000)|existing.Color);
     var slot=new Panel{Dock=DockStyle.Fill,Height=38,Padding=new Padding(4)};
     names[i]=new TextBox{Dock=DockStyle.Fill,MaxLength=32,Text=existing==null?"":existing.Name,BackColor=Theme.Card,ForeColor=Theme.Ink,
      AccessibleName=T("Tag ","Метка ")+(i+1)};
     colorButtons[i]=new Button{Dock=DockStyle.Right,Width=45,Text="●",ForeColor=colors[i],BackColor=Theme.Card,FlatStyle=FlatStyle.Flat,AccessibleName=T("Tag color","Цвет метки")};
     colorButtons[i].Click+=(s,e)=>{using(var picker=new ColorDialog{Color=colors[iTag],FullOpen=true})if(picker.ShowDialog(form)==DialogResult.OK){colors[iTag]=picker.Color;colorButtons[iTag].ForeColor=picker.Color;}};
     slot.Controls.Add(names[i]);slot.Controls.Add(colorButtons[i]);labels.Controls.Add(slot,i%2,i/2);
     if(i%2==0)labels.RowStyles.Add(new RowStyle(SizeType.Percent,100f/3));
    }
    var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=49};
    var save=Button(T("Save note","Сохранить"),()=>Attempt(form,()=>{
     var tags=names.Select((n,i)=>new PersonalTag{Name=n.Text,Color=colors[i].ToArgb()&0xffffff}).Where(t=>!string.IsNullOrWhiteSpace(t.Name)).ToArray();
     if(string.IsNullOrWhiteSpace(text.Text)&&tags.Length==0)store.DeleteNote(account);
     else store.SaveNote(new PersonalNote{Account=account,Name=name,Text=text.Text,Tags=tags});
     form.DialogResult=DialogResult.OK;
    }));
    var delete=Button(T("Delete note","Удалить"),()=>Attempt(form,()=>{
     if(MessageBox.Show(form,T("Delete the personal note and its tags?","Удалить личную заметку и её метки?"),form.Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes){
      store.DeleteNote(account);form.DialogResult=DialogResult.OK;
     }
    }));
    save.Enabled=!store.ReadOnly;delete.Enabled=original!=null&&!store.ReadOnly;
    buttons.Controls.Add(save);buttons.Controls.Add(delete);buttons.Controls.Add(Button(T("Cancel","Отмена"),()=>form.DialogResult=DialogResult.Cancel));
    form.Controls.Add(text);form.Controls.Add(buttons);form.Controls.Add(labels);
    form.Controls.Add(new Label{Dock=DockStyle.Top,Height=22,Text=T("Personal tags and colors","Личные метки и цвета"),ForeColor=Theme.Gold});form.Controls.Add(hint);
    Theme.Skin(buttons);
    form.ShowDialog(owner);
   }
  }
  public static void Library(IWin32Window owner,PlayerMemory store,Action<PersonalNote> openProfile){
   PersonalNote chosen=null;
   using(var form=Window(T("Personal notes","Личные заметки"),780,535)){
    var search=new TextBox{Dock=DockStyle.Top,AccessibleName=T("Find note","Поиск заметки"),BackColor=Theme.Card,ForeColor=Theme.Ink};
    var list=new ListView{Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,BackColor=Theme.Card,ForeColor=Theme.Ink};
    list.Columns.Add(T("Player","Игрок"),180);list.Columns.Add(T("Personal tags","Личные метки"),220);list.Columns.Add(T("Modified","Изменена"),150);
    Action reload=()=>{
     string query=search.Text.Trim();list.BeginUpdate();
     try{
      list.Items.Clear();
      foreach(var note in store.Notes().Where(n=>query.Length==0||n.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||n.Text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0||n.Tags.Any(t=>t.Name.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)||n.Account.ToString().Contains(query))){
       var row=new ListViewItem(note.Name.Length>0?note.Name:note.Account.ToString()){Tag=note};
       row.SubItems.Add(string.Join(", ",note.Tags.Select(t=>t.Name)));row.SubItems.Add(note.Modified.ToLocalTime().ToString("g"));list.Items.Add(row);
      }
     }finally{list.EndUpdate();}
    };
    Action open=()=>{if(list.SelectedItems.Count!=1)return;chosen=(PersonalNote)list.SelectedItems[0].Tag;form.DialogResult=DialogResult.OK;};
    search.TextChanged+=(s,e)=>reload();list.DoubleClick+=(s,e)=>open();
    var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=52};
    bar.Controls.Add(Button(T("Open profile","Открыть профиль"),open));
    bar.Controls.Add(Button(T("Edit","Редактировать"),()=>{if(list.SelectedItems.Count!=1)return;var n=(PersonalNote)list.SelectedItems[0].Tag;Edit(form,store,n.Account,n.Name);reload();}));
    bar.Controls.Add(Button(T("Import notes","Импорт"),()=>Attempt(form,()=>{
     using(var dialog=new OpenFileDialog{Filter="JSON (*.json)|*.json"})if(dialog.ShowDialog(form)==DialogResult.OK){
      store.ImportNotes(dialog.FileName);reload();
     }
    })));
    bar.Controls.Add(Button(T("Export notes","Экспорт"),()=>Attempt(form,()=>{
     if(MessageBox.Show(form,T("The export contains your private notes and Steam account IDs. Share it only with people you trust.","Файл будет содержать ваши личные заметки и Steam Account ID. Делитесь им только с теми, кому доверяете."),form.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK)return;
     using(var dialog=new SaveFileDialog{Filter="JSON (*.json)|*.json",FileName="deadlock-personal-notes.json"})if(dialog.ShowDialog(form)==DialogResult.OK)store.ExportNotes(dialog.FileName);
    })));
    Theme.Skin(bar);form.Controls.Add(list);form.Controls.Add(bar);form.Controls.Add(search);reload();form.ShowDialog(owner);
   }
   if(chosen!=null&&openProfile!=null)openProfile(chosen);
  }
 }
}
