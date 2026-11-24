using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeadlockOverlay {
 // The owner keeps the menu alive until it is disposed. Commands run after the
 // WinForms click/close stack has unwound, including commands that open a modal.
 public sealed class PopupMenu:IDisposable {
  readonly Control owner;
  readonly ContextMenuStrip menu=new ContextMenuStrip{BackColor=WorkspaceSkin.Solid,ForeColor=WorkspaceSkin.Text,Padding=new Padding(5),ShowImageMargin=false};
  bool disposed;
  public PopupMenu(Control owner){
   this.owner=owner;menu.Renderer=new MenuRenderer();
  }
  public int Count{get{return menu.Items.Count;}}
  public void Reset(){
   if(disposed)return;
   if(menu.Visible)menu.Close();
   while(menu.Items.Count>0){var item=menu.Items[0];menu.Items.RemoveAt(0);item.Dispose();}
   menu.ShowCheckMargin=false;
  }
  public ToolStripMenuItem Add(string label,Action action=null,bool selected=false){
   if(disposed)throw new ObjectDisposedException("PopupMenu");
   var item=new ToolStripMenuItem(label){Enabled=action!=null,Checked=selected,Padding=new Padding(9,6,12,6),Font=menu.Font};
   if(selected)menu.ShowCheckMargin=true;
   if(action!=null)item.Click+=(s,e)=>Post(action);
   menu.Items.Add(item);return item;
  }
  void Post(Action action){
   if(disposed||owner.IsDisposed||!owner.IsHandleCreated)return;
   try{owner.BeginInvoke((Action)(()=>{if(!disposed&&!owner.IsDisposed)action();}));}
   catch(InvalidOperationException){if(!owner.IsDisposed&&owner.IsHandleCreated)throw;}
  }
  public void Show(Control anchor,Point location,bool alignRight=false){
   if(disposed||anchor.IsDisposed||!anchor.Visible||menu.Items.Count==0)return;
   if(alignRight)menu.Show(anchor,new Point(anchor.ClientSize.Width,location.Y),ToolStripDropDownDirection.BelowLeft);
   else menu.Show(anchor,location);
  }
  public void Close(){if(!disposed&&menu.Visible)menu.Close();}
  public void Dispose(){if(disposed)return;disposed=true;menu.Dispose();}
  sealed class MenuRenderer:ToolStripProfessionalRenderer {
   public MenuRenderer():base(new MenuColors()){RoundedEdges=false;}
   protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){e.TextColor=e.Item.Enabled?WorkspaceSkin.Text:WorkspaceSkin.Muted;base.OnRenderItemText(e);}
  }
  sealed class MenuColors:ProfessionalColorTable {
   public override Color ToolStripDropDownBackground{get{return WorkspaceSkin.Solid;}}
   public override Color MenuBorder{get{return WorkspaceSkin.Border;}}
   public override Color MenuItemBorder{get{return WorkspaceSkin.Elevated;}}
   public override Color MenuItemSelected{get{return WorkspaceSkin.Elevated;}}
   public override Color ImageMarginGradientBegin{get{return WorkspaceSkin.Solid;}}
   public override Color ImageMarginGradientMiddle{get{return WorkspaceSkin.Solid;}}
   public override Color ImageMarginGradientEnd{get{return WorkspaceSkin.Solid;}}
  }
 }
}
