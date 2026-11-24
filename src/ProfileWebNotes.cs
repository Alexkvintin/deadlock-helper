using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DeadlockOverlay {
 public sealed partial class ScoutView {
  NoteDraft webNote;
  int noteSession,noticeRevision;
  string noteFeedback="",noteNotice="";
  long lastNoteMatch;
  PersonalTag[] noteSuggestions=new PersonalTag[0];
  object WebNotes(ScoutRow row){
   if(webNote==null||Memory==null||webNote.Account!=row.Account)return null;
   var encounters=Memory.Encounters(row.Account);
   var latest=encounters.FirstOrDefault();
   lastNoteMatch=latest==null?0:latest.Match;
   return new{session=noteSession,text=webNote.Text,tags=webNote.Tags,existing=webNote.Original!=null,
    readOnly=Memory.ReadOnly,feedback=noteFeedback,palette=NoteDraft.Palette,suggestions=noteSuggestions,
    account=row.Account.ToString(CultureInfo.InvariantCulture),encounters=encounters.Length,
    last=latest==null?null:latest.Date.ToLocalTime().ToString("d",ScoutProfileData.Culture),
    ally=latest==null?(bool?)null:latest.Team==latest.OwnTeam,
    match=latest!=null&&OpenSavedMatch!=null?latest.Match.ToString(CultureInfo.InvariantCulture):null};
  }
  bool HandleNoteCommand(string action,Dictionary<string,object> command,ScoutRow row){
   if(action=="note"&&Memory!=null&&webNote==null){
    webNote=new NoteDraft(Memory,row.Account,row.Name);noteSession++;noteFeedback="";noteNotice="";
    noteSuggestions=NoteDraft.Suggestions(Memory);ProfileSelectionChanged();return true;
   }
   if(webNote==null||Memory==null)return false;
   if(Json.Number(command,"session")!=noteSession||row.Account!=webNote.Account)return true;
   if(action=="noteClose"){ResetWebNote();ProfileSelectionChanged();return true;}
   if(action=="noteReview"&&lastNoteMatch>0&&OpenSavedMatch!=null){
    long match=lastNoteMatch;ResetWebNote();ProfileSelectionChanged();OpenSavedMatch(match);return true;
   }
   if(Memory.ReadOnly)return true;
   try{
    if(action=="noteSave"){
     var tags=Json.Get(command,"tags") as object[];
     var text=Json.Get(command,"text") as string;
     if(tags==null||tags.Length>NoteDraft.MaxTags||text==null||text.Length>NoteDraft.MaxText)throw new InvalidOperationException(T("Check the note length and tags.","Проверьте длину заметки и метки."));
     var draft=new NoteDraft(Memory,row.Account,row.Name){Text=text};
     draft.Tags.Clear();
     foreach(var tag in tags){
      var parsed=Json.Obj(tag);var name=Json.Get(parsed,"Name") as string;var color=Json.Number(parsed,"Color");
      if(name==null||name.Length>NoteDraft.MaxTag||!color.HasValue||color<0||color>0xffffff)throw new InvalidOperationException(T("Check the tag name or color.","Проверьте название или цвет метки."));
      draft.Tags.Add(new PersonalTag{Name=name,Color=(int)color.Value});
     }
     draft.Save(Memory);noteNotice=T("Note saved","Заметка сохранена");
    }else if(action=="noteDelete"&&webNote.Original!=null){
     Memory.DeleteNote(row.Account);noteNotice=T("Note deleted","Заметка удалена");
    }else return true;
    noticeRevision++;ResetWebNote();Invalidate();
   }catch(Exception error){
    Log.Write("Update personal note",error);
    noteFeedback=error is InvalidOperationException?error.Message:T("Could not save changes. Try again.","Не удалось сохранить изменения. Повторите попытку.");
   }
   ProfileSelectionChanged();return true;
  }
  void ResetWebNote(){webNote=null;noteFeedback="";lastNoteMatch=0;noteSuggestions=new PersonalTag[0];}
 }
}
