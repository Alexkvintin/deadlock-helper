using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeadlockOverlay {
 // The owner keeps the menu alive until it is disposed. Commands run after the
 // WinForms click/close stack has unwound, including commands that open a modal.
 public sealed class PopupMenu:IDisposable {
  readonly Control owner;
  readonly ContextMenuStrip menu=new ContextMenuStrip{BackColor=Theme.Card,ForeColor=Theme.Ink};
  bool disposed;
  public PopupMenu(Control owner){this.owner=owner;}
  public int Count{get{return menu.Items.Count;}}
  public void Reset(){
   if(disposed)return;
   if(menu.Visible)menu.Close();
   while(menu.Items.Count>0){var item=menu.Items[0];menu.Items.RemoveAt(0);item.Dispose();}
  }
  public ToolStripMenuItem Add(string label,Action action=null,bool selected=false){
   if(disposed)throw new ObjectDisposedException("PopupMenu");
   var item=new ToolStripMenuItem(label){Enabled=action!=null,Checked=selected};
   if(action!=null)item.Click+=(s,e)=>Post(action);
   menu.Items.Add(item);return item;
  }
  void Post(Action action){
   if(disposed||owner.IsDisposed||!owner.IsHandleCreated)return;
   try{owner.BeginInvoke((Action)(()=>{if(!disposed&&!owner.IsDisposed)action();}));}
   catch(InvalidOperationException){if(!owner.IsDisposed&&owner.IsHandleCreated)throw;}
  }
  public void Show(Control anchor,Point location){if(!disposed&&!anchor.IsDisposed&&anchor.Visible&&menu.Items.Count>0)menu.Show(anchor,location);}
  public void Close(){if(!disposed&&menu.Visible)menu.Close();}
  public void Dispose(){if(disposed)return;disposed=true;menu.Dispose();}
 }
}
