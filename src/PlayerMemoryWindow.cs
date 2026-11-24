using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public static class PlayerMemoryWindow {
  static string T(string en,string ru){return L.Choose(en,ru);}
  static Button Button(string text,Action action){
   var button=new Button{Text=text,AutoSize=true,Height=33,FlatStyle=FlatStyle.Flat};
   WorkspaceSkin.ButtonStyle(button);button.Click+=(s,e)=>action();return button;
  }
  static void Attempt(Form owner,Action action){
   try{action();}catch(Exception e){MessageBox.Show(owner,e.Message,T("Player notes","Заметки об игроках"),MessageBoxButtons.OK,MessageBoxIcon.Warning);}
  }
  public static void Edit(IWin32Window owner,PlayerMemory store,long account,string name,
   string rank=null,string avatar=null,Action<long> review=null){
   if(store==null||account<=0||account>uint.MaxValue)return;
   bool saved;
   long next;
   using(var editor=new NoteEditor(store,account,name,rank,avatar,review)){
    editor.ShowDialog(owner);saved=editor.Saved;next=editor.OpenAfter;
   }
   var shell=owner as SettingsWindow;
   if(saved&&shell!=null)shell.Notify(T("Personal note updated","Личная заметка обновлена"));
   if(next>0&&review!=null)review(next);
  }
  public static void Library(IWin32Window owner,PlayerMemory store,Action<PersonalNote> openProfile){
   PersonalNote chosen=null;
   using(var form=new WorkspaceDialog(T("Personal notes","Личные заметки"),780,535)){
    var heading=new Label{Text=form.Text,Font=new Font("Palatino Linotype",19,FontStyle.Bold),Dock=DockStyle.Top,Height=44,
     ForeColor=WorkspaceSkin.Gold};
    var field=new WorkspaceInput(T("Find note","Поиск заметки")){Dock=DockStyle.Top};
    var search=field.Field;field.Placeholder(T("Search notes and tags","Поиск по заметкам и меткам"));
    var list=new ArchiveList{EmptyText=T("No matching personal notes.","Нет подходящих личных заметок.")};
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
    Action open=()=>{if(list.SelectedItem==null)return;chosen=(PersonalNote)list.SelectedItem.Tag;form.DialogResult=DialogResult.OK;};
    search.TextChanged+=(s,e)=>reload();list.Primary=_=>open();
    var bar=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=52};
    bar.Controls.Add(Button(T("Open profile","Открыть профиль"),open));
    bar.Controls.Add(Button(T("Edit","Редактировать"),()=>{if(list.SelectedItem==null)return;var n=(PersonalNote)list.SelectedItem.Tag;Edit(form,store,n.Account,n.Name);reload();}));
    bar.Controls.Add(Button(T("Import notes","Импорт"),()=>Attempt(form,()=>{
     using(var dialog=new OpenFileDialog{Filter="JSON (*.json)|*.json"})if(dialog.ShowDialog(form)==DialogResult.OK){
      store.ImportNotes(dialog.FileName);reload();
     }
    })));
    bar.Controls.Add(Button(T("Export notes","Экспорт"),()=>Attempt(form,()=>{
     if(MessageBox.Show(form,T("The export contains your private notes and Steam account IDs. Share it only with people you trust.","Файл будет содержать ваши личные заметки и Steam Account ID. Делитесь им только с теми, кому доверяете."),form.Text,MessageBoxButtons.OKCancel,MessageBoxIcon.Warning)!=DialogResult.OK)return;
     using(var dialog=new SaveFileDialog{Filter="JSON (*.json)|*.json",FileName="deadlock-personal-notes.json"})if(dialog.ShowDialog(form)==DialogResult.OK)store.ExportNotes(dialog.FileName);
    })));
        var close=Button(T("Close","Закрыть"),form.Close);bar.Controls.Add(close);form.CancelButton=close;
    form.Controls.Add(list);form.Controls.Add(bar);form.Controls.Add(field);form.Controls.Add(heading);reload();form.ShowDialog(owner);
   }
   if(chosen!=null&&openProfile!=null)openProfile(chosen);
  }
 }
}
