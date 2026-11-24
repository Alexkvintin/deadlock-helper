"use strict";

function createProfileNotes(ui) {
  const {node, button, pick, send, image, games}=ui;
  const dialog=node("dialog","note-dialog");
  const toast=node("output","toast");
  toast.setAttribute("aria-live","polite");
  document.body.append(dialog,toast);
  let session, info, profile, tags, text, original, dirtyView, error, formStatus, confirmBox, editor, order, toastTimer;
  let tagIndex=-1, tagColor, toastRevision=0, pending=false;
  const hex=color=>"#"+color.toString(16).padStart(6,"0");
  function tagSwatch(color) {
    const mark=node("span","note-swatch");
    mark.style.setProperty("--swatch",hex(color));
    return mark;
  }
  function action(label, fn, css="") {
    const control=button(label,fn,css);
    return control;
  }
  function handler(op, fields={}) { send(op,{session,...fields}); }
  function draft() { return {text:text.value,tags}; }
  function isDirty() { return JSON.stringify(draft())!==original||!editor.hidden; }
  function confirmation(title, body, yes, execute, save = null) {
    if (!confirmBox.hidden) return;
    const cancel=action(pick("Keep editing","Продолжить редактирование"),()=>{
      confirmBox.hidden=true; text.focus();
    });
    confirmBox.replaceChildren(node("h3","",title),node("p","small",body),
      node("div","note-actions",cancel,action(yes,execute,"danger"),save));
    confirmBox.hidden=false;cancel.focus();
  }
  function closeFollowing(op="noteClose") {
    if (pending) return;
    if (isDirty()) {
      confirmation(pick("Unsaved changes","Несохранённые изменения"),
        pick("You have changes in this note.","В заметке есть изменения."),
        pick("Discard changes","Не сохранять"),()=>handler(op),
        action(pick("Save note","Сохранить заметку"),()=>{confirmBox.hidden=true;formStatus.click();},"primary"));
      return;
    }
    handler(op);
  }
  function renderTags() {
    const children=tags.map((tag,index)=>{
      const edit=action("",()=>editTag(index),"note-chip");
      edit.append(tagSwatch(tag.Color),node("span","",tag.Name));
      edit.title=pick("Edit tag","Изменить метку");edit.disabled=info.readOnly;
      const remove=action("×",()=>{tags.splice(index,1);editor.hidden=true;renderTags();},"note-remove");
      remove.setAttribute("aria-label",pick("Remove ","Удалить метку ")+tag.Name);
      remove.disabled=info.readOnly;
      return node("div","note-tag",edit,remove);
    });
    const add=action(pick("+ Add tag","+ Добавить метку"),()=>editTag(-1),"quiet");
    add.disabled=info.readOnly||tags.length>=6;
    order.replaceChildren(...children,add);
    dirtyView.textContent=text.value.length+" / 2000";
  }
  function showPalette(container) {
    container.replaceChildren(...[...new Set([...info.palette,tagColor])].map(color=>{
      const control=action("",()=>{tagColor=color;showPalette(container);container.querySelector('[aria-pressed="true"]').focus();},"note-color");
      control.title=hex(color);control.setAttribute("aria-label",pick("Tag color ","Цвет метки ")+hex(color));
      control.setAttribute("aria-pressed",String(color===tagColor));control.append(tagSwatch(color));return control;
    }));
  }
  function editTag(index) {
    tagIndex=index;tagColor=tags[index]?.Color ?? info.palette[0];
    const input=node("input","field");
    input.value=tags[index]?.Name ?? "";input.maxLength=32;
    input.placeholder=pick("Name this tag","Название метки");input.setAttribute("aria-label",input.placeholder);
    const palette=node("div","note-palette");
    const apply=()=>{
      const name=input.value.trim();
      const key=name.normalize("NFC").toLocaleLowerCase();
      if (!name||tags.some((tag,i)=>i!==tagIndex&&tag.Name.normalize("NFC").toLocaleLowerCase()===key)) {
        error.textContent=pick("Enter a new tag name.","Введите новое название метки.");input.focus();return;
      }
      const tag={Name:name,Color:tagColor};
      if(tagIndex<0)tags.push(tag);else tags[tagIndex]=tag;
      editor.hidden=true;error.textContent="";renderTags();order.querySelector("button")?.focus();
    };
    input.addEventListener("keydown",event=>{if(event.key==="Enter"){event.preventDefault();apply();}});
    const existing=info.suggestions.filter(tag=>!tags.some(current=>current.Name.toLowerCase()===tag.Name.toLowerCase()));
    const suggestions=node("div","note-chips",
      ...existing.slice(0,8).map(tag=>action(tag.Name,()=>{input.value=tag.Name;tagColor=tag.Color;showPalette(palette);input.focus();},"quiet")));
    editor.replaceChildren(node("div","note-tag-edit",input,palette),suggestions,
      node("div","note-actions",action(pick("Cancel","Отмена"),()=>{editor.hidden=true;error.textContent="";order.querySelector("button")?.focus();}),
        action(pick("Apply tag","Применить метку"),apply,"primary")));
    editor.hidden=false;showPalette(palette);input.focus();input.select();
  }
  function render() {
    tags=info.tags.map(tag=>({...tag}));pending=false;
    const heading=node("h2","",pick("Personal note","Личная заметка"));heading.id="note-title";
    dialog.setAttribute("aria-labelledby",heading.id);
    text=node("textarea","field note-text");text.maxLength=2000;text.value=info.text;text.readOnly=info.readOnly;
    text.setAttribute("aria-label",pick("My observations","Мои наблюдения"));
    text.placeholder=pick("For example, tends to rotate after clearing a wave…","Например, часто уходит на соседнюю линию после зачистки волны…");
    dirtyView=node("small","","");
    text.addEventListener("input",()=>{dirtyView.textContent=text.value.length+" / 2000";});
    error=node("output","note-error");error.setAttribute("aria-live","polite");
    editor=node("div","note-editor");editor.hidden=true;
    confirmBox=node("div","note-confirm");confirmBox.hidden=true;
    order=node("div","note-chips");
    const headingRow=node("header","note-identity",profile.avatar?image("avatar","portrait"):node("div","note-monogram",profile.name.slice(0,1)),
      node("div","",node("h3","",profile.name),node("small","",profile.rank+" · "+info.account)));
    const remove=node("details","note-menu",node("summary","",pick("More","Ещё")),action(pick("Delete note","Удалить заметку"),()=>{
      remove.open=false;
      confirmation(pick("Delete note","Удалить заметку"),pick("The note and tags will be removed from this device.",
        "Заметка и метки будут удалены с этого устройства."),pick("Delete","Удалить"),()=>handler("noteDelete"));
    },"danger"));
    const save=action(pick("Save note","Сохранить заметку"),()=>{
      if (!editor.hidden) {error.textContent=pick("Apply or cancel the tag edit first.","Примените или отмените правку метки.");return;}
      if (!text.value.trim()&&!tags.length){error.textContent=pick("Write a note or add a tag.","Напишите заметку или добавьте метку.");return;}
      pending=true;save.disabled=true;handler("noteSave",draft());
    },"primary");
    save.disabled=info.readOnly;
    formStatus=save;
    dialog.replaceChildren(headingRow,heading,node("p","small",pick("Only visible to you · stored on this device","Видна только вам · хранится на этом устройстве")),
      node("section","note-section",node("h3","",pick("Personal tags","Личные метки")),order,editor),
      node("section","note-section",node("div","spread",node("h3","",pick("My observations","Мои наблюдения")),dirtyView),text),
      info.encounters?node("section","note-meetings",node("div","",node("strong","",pick("Our matches","Наши встречи")),
        node("p","small",games(info.encounters)+" · "+info.last+" · "+(info.ally?pick("Teammate","Союзник"):pick("Opponent","Противник")))),
        info.match?action(pick("Open match","Открыть матч"),()=>closeFollowing("noteReview"),"quiet"):null):null,
      error,confirmBox,node("footer","note-actions",info.existing&&!info.readOnly?remove:null,action(pick("Cancel","Отмена"),()=>closeFollowing()),save));
    original=JSON.stringify(draft());renderTags();dialog.showModal();text.focus({preventScroll:true});
  }
  dialog.addEventListener("cancel",event=>{event.preventDefault();closeFollowing();});
  return state=>{
    profile=state;info=state.noteEditor;
    if(!info&&dialog.open){dialog.close();dialog.replaceChildren();session=undefined;}
    else if(info&&session!==info.session){if(dialog.open)dialog.close();session=info.session;render();}
    if(info&&info.feedback){error.textContent=info.feedback;pending=false;formStatus.disabled=info.readOnly;}
    if(state.noticeRevision!==toastRevision){
      toastRevision=state.noticeRevision;
      if(state.noteNotice){
        toast.textContent=state.noteNotice;toast.classList.add("show");
        clearTimeout(toastTimer);toastTimer=setTimeout(()=>toast.classList.remove("show"),3200);
      }
    }
  };
}
