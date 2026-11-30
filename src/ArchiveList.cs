using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 // ListViewItem is used as a detached row model. This control never creates a native ListView.
 sealed class ArchiveList:Control {
  public readonly List<ListViewItem> Items=new List<ListViewItem>();
  public readonly List<ListViewGroup> Groups=new List<ListViewGroup>();
  public ImageList SmallImageList;
  public string EmptyText="";
  public bool Loading;
  public Action<ListViewItem> Primary,Secondary;
  readonly ScrollRail rail=new ScrollRail();
  readonly SceneBackdrop scene=new SceneBackdrop();
  internal Settings VisualSettings;
  readonly ToolTip info=new ToolTip();
  int[] positions=new int[0];int offset,hover=-1,extent;
  bool compact;
  float Unit{get{return DeviceDpi/96f*(VisualSettings==null?1:VisualSettings.VisualScale/100f);}}
  public bool Compact{get{return compact;}set{if(compact!=value){compact=value;EndUpdate();}}}
  int RowHeight{get{return (int)((compact?58:82)*Unit);}}
  public ListViewItem SelectedItem{get;private set;}
  public int TopIndex{get{return Items.Count==0?0:IndexAt(offset);}}
  public ArchiveList(){
   Dock=DockStyle.Fill;BackColor=Theme.Background;ForeColor=Theme.Ink;DoubleBuffered=true;TabStop=true;
   AccessibleRole=AccessibleRole.List;SetStyle(ControlStyles.ResizeRedraw|ControlStyles.StandardDoubleClick,true);
   Controls.Add(rail);rail.Seek+=SetOffset;
  }
  public void BeginUpdate(){SelectedItem=null;hover=-1;info.Hide(this);}
  public void EndUpdate(){
   positions=new int[Items.Count];
   int next=10;ListViewGroup group=null;
   for(int i=0;i<Items.Count;i++){
    if(Items[i].Group!=null&&Items[i].Group!=group){group=Items[i].Group;next+=(int)(30*Unit);}
    positions[i]=next;next+=RowHeight;
   }
   extent=Math.Max(0,next+10-Height);SetOffset(offset);
  }
  public void Clear(){BeginUpdate();Items.Clear();Groups.Clear();offset=0;EndUpdate();}
  public void SelectItem(ListViewItem item){SelectedItem=item;Invalidate();}
  public void ScrollTo(int i){if(i>=0&&i<positions.Length)SetOffset(positions[i]);}
  void SetOffset(int value){offset=Math.Max(0,Math.Min(extent,value));rail.SetRange(extent,Height,offset);Invalidate();}
  int IndexAt(int y){
   if(positions.Length==0)return 0;
   int value=Array.BinarySearch(positions,y);
   return Math.Max(0,value>=0?value:~value-1);
  }
  protected override void OnResize(EventArgs e){base.OnResize(e);rail.SetBounds(Math.Max(0,Width-10),7,8,Math.Max(1,Height-14));EndUpdate();}
  protected override void OnPaintBackground(PaintEventArgs e){scene.Paint(e.Graphics,ClientRectangle,VisualSettings,"background");}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);
   var g=e.Graphics;float scale=Unit;g.ScaleTransform(scale,scale);g.SmoothingMode=SmoothingMode.AntiAlias;
   float w=(Width-20)/scale;
   if(w<130)return;
   if(Items.Count==0){
    ProfileVisuals.Empty(g,new RectangleF(12,16,w-16,64),EmptyText);
    if(Loading)for(int y=90;y<Math.Min(260,Height/scale);y+=53){
     Theme.Fill(g,Theme.Card,new RectangleF(12,y,w-16,45),7);
     Theme.Fill(g,Theme.SurfaceRaised,new RectangleF(23,y+9,26,26),5);
     Theme.Fill(g,Theme.SurfaceRaised,new RectangleF(60,y+13,Math.Min(150,w/3),6),3);
     Theme.Fill(g,Theme.SurfaceRaised,new RectangleF(60,y+26,Math.Min(95,w/4),5),2);
    }
    return;
   }
   for(int i=IndexAt(Math.Max(0,offset-(int)(30*scale)));i<positions.Length&&positions[i]<offset+Height+(int)(30*scale);i++){
    var item=Items[i];float y=(positions[i]-offset)/scale;
    if(item.Group!=null&&(i==0||Items[i-1].Group!=item.Group))
     Design.Text(g,item.Group.Header,15,item.Tag is Player&&((Player)item.Tag).Team==3?Theme.SoulsBlue:Theme.Gold,new RectangleF(18,y-25,w-28,22),true);
    if(y+(compact?58:82)<0||y>Height/scale)continue;
    DrawCard(g,item,i,new RectangleF(12,y,w-14,compact?52:75));
   }
  }
  static string Part(ListViewItem row,int i){return i<row.SubItems.Count?row.SubItems[i].Text:"";}
  RectangleF ActionRect(RectangleF card){return new RectangleF(card.Right-44,card.Y+5,38,card.Height-10);}
  void DrawCard(Graphics g,ListViewItem row,int i,RectangleF box){
   var game=row.Tag as ArchiveEntry;var player=row.Tag as Player;var person=row.Tag as SteamPerson;
   Color accent=game!=null?game.Won==true?Theme.Green:game.Won==false?Theme.Loss:Theme.Muted:player!=null&&player.Team==3?Theme.SoulsBlue:Theme.Gold;
   bool chosen=ReferenceEquals(row,SelectedItem);
   WorkspaceSkin.Card(g,box,VisualSettings,chosen||i==hover);
   Theme.Fill(g,accent,new RectangleF(box.X+2,box.Y+10,3,box.Height-20),1.5f);
   float edge=compact?35:46;
   var portrait=new RectangleF(box.X+13,box.Y+(box.Height-edge)/2,edge,edge);
   var image=SmallImageList!=null&&SmallImageList.Images.ContainsKey(row.ImageKey)?SmallImageList.Images[row.ImageKey]:null;
   ProfileVisuals.Portrait(g,image,portrait,row.Text);
   float x=portrait.Right+11, free=box.Width-(x-box.X)-(game!=null&&Secondary!=null?112:51);
   bool room=free>460;
   float first=room?Math.Min(285,free*.51f):free;
   Design.Text(g,row.Text,compact?14:18,Theme.Ink,new RectangleF(x,box.Y+(compact?3:8),first,compact?19:25),true);
   string subtitle;
   string detail;
   if(game!=null){
    subtitle=Part(row,3)+"   ·   "+Part(row,2)+"   ·   "+Part(row,5)+"   ·   "+Part(row,4);
    detail=Part(row,6)+"   ·   "+Part(row,7)+L.Choose(" souls"," душ")+"   ·   "+Part(row,8);
    if(game.LocalImpact.HasValue)detail+="   ·   "+L.Choose("Impact ","Вклад ")+ReviewComparison.Format(game.LocalImpact,true);
   }else if(person!=null){
    subtitle=Part(row,2)+"   ·   ID "+person.Account;
    detail=Part(row,3)+L.Choose(" games / 30 days"," матчей / 30 дней");
   }else if(player!=null){
    subtitle=Part(row,1)+"   ·   "+Part(row,2)+(Part(row,8).Length>0?"   ·   "+L.Choose("Note","Заметка"):"");
    detail=Part(row,3)+"   ·   "+Part(row,4)+"   ·   "+Part(row,5)+" / "+Part(row,6)+" / "+Part(row,7);
    if(Part(row,9).Length>0)detail+="   ·   "+Part(row,9);
   }else if(row.Tag is PersonalNote){
    subtitle=Part(row,1);
    detail=Part(row,2);
   }else{
    subtitle=Part(row,1)+"   ·   "+Part(row,2)+"   ·   "+Part(row,3);
    detail=Part(row,4)+L.Choose(" encounters"," встреч")+(Part(row,5).Length>0?"   ·   "+L.Choose("Note","Заметка"):"");
   }
   Design.Text(g,subtitle,11,accent,new RectangleF(x,box.Y+(compact?20:32),first,18));
   if(room)Design.Text(g,detail,13,Theme.Ink,new RectangleF(x+first+9,box.Y+(compact?16:21),free-first-13,22),true);
   else Design.Text(g,detail,compact?10:11,Theme.Muted,new RectangleF(x,box.Y+(compact?35:52),free,17));
   if(room&&game!=null&&!compact)Design.Text(g,"#"+game.Id+"   ·   "+Part(row,9)+"   ·   "+Part(row,10),11,Theme.Muted,new RectangleF(x+first+9,box.Y+46,free-first-13,19));
   if(game!=null&&Secondary!=null){
    var review=new RectangleF(box.Right-103,box.Y+4,98,box.Height/2-5);
    var replay=new RectangleF(review.X,box.Y+box.Height/2,review.Width,review.Height);
    Theme.Fill(g,Theme.SurfaceRaised,review,5);Theme.Fill(g,Theme.SurfaceRaised,replay,5);
    Design.Text(g,L.Choose("Match Review","Разбор матча"),10,Theme.Ink,new RectangleF(review.X+6,review.Y+3,review.Width-8,17));
    Design.Text(g,L.Choose("2D Replay","2D-повтор"),10,Theme.Green,new RectangleF(replay.X+6,replay.Y+3,replay.Width-8,17));
   }else if(Primary!=null)Design.Text(g,game!=null?"↗":"›",21,Theme.Gold,ActionRect(box));
   if(room&&person!=null&&Secondary!=null)Design.Text(g,"Steam ↗",11,Theme.SoulsBlue,new RectangleF(box.Right-111,box.Y+48,60,18));
  }
  protected override void OnMouseWheel(MouseEventArgs e){SetOffset(offset-e.Delta/120*RowHeight*2);}
  int Hit(Point p){
   if(p.X<8||p.X>=Width-14||positions.Length==0)return -1;
   int i=IndexAt(p.Y+offset);
   return p.Y+offset>=positions[i]&&p.Y+offset<positions[i]+RowHeight-5?i:-1;
  }
  protected override void OnMouseMove(MouseEventArgs e){
   base.OnMouseMove(e);int next=Hit(e.Location);if(hover==next)return;hover=next;
   info.SetToolTip(this,hover<0?"":Items[hover].ToolTipText);Cursor=hover>=0?Cursors.Hand:Cursors.Default;Invalidate();
  }
  protected override void OnMouseLeave(EventArgs e){hover=-1;info.Hide(this);Invalidate();base.OnMouseLeave(e);}
  protected override void OnMouseDown(MouseEventArgs e){
   base.OnMouseDown(e);int hit=Hit(e.Location);if(hit<0||e.Button!=MouseButtons.Left)return;
   Focus();var row=Items[hit];SelectItem(row);
   if(row.Tag is ArchiveEntry&&Secondary!=null&&e.X>Width-126*Unit&&e.Y+offset-positions[hit]>RowHeight/2-4*Unit){Secondary(row);return;}
   if(row.Tag is ArchiveEntry&&Primary!=null&&Secondary!=null){Primary(row);return;}
   if(Secondary!=null&&row.Tag is SteamPerson&&Width/Unit>590&&e.X>Width-123*Unit&&e.X<Width-66*Unit&&e.Y+offset-positions[hit]>46*Unit){Secondary(row);return;}
   if(Primary!=null&&e.X>Width-59*Unit)Primary(row);
  }
  protected override void OnDoubleClick(EventArgs e){if(Primary!=null&&SelectedItem!=null){if(!(SelectedItem.Tag is ArchiveEntry)||Secondary==null)Primary(SelectedItem);}else base.OnDoubleClick(e);}
  protected override bool IsInputKey(Keys key){return key==Keys.Up||key==Keys.Down||key==Keys.PageDown||key==Keys.PageUp||base.IsInputKey(key);}
  protected override void OnKeyDown(KeyEventArgs e){
   base.OnKeyDown(e);
   if(e.KeyCode==Keys.Enter&&SelectedItem!=null&&Primary!=null){if(e.Shift&&Secondary!=null&&SelectedItem.Tag is ArchiveEntry)Secondary(SelectedItem);else Primary(SelectedItem);e.Handled=true;return;}
   if(Items.Count==0)return;
   if(e.KeyCode!=Keys.Up&&e.KeyCode!=Keys.Down&&e.KeyCode!=Keys.PageUp&&e.KeyCode!=Keys.PageDown)return;
   int direction=e.KeyCode==Keys.Up||e.KeyCode==Keys.PageUp?-1:1;
   int step=e.KeyCode==Keys.PageUp||e.KeyCode==Keys.PageDown?Math.Max(1,Height/RowHeight):1;
   int next=Math.Max(0,Math.Min(Items.Count-1,SelectedItem==null?0:Items.IndexOf(SelectedItem)+direction*step));
   SelectItem(Items[next]);
   if(positions[next]<offset||positions[next]+RowHeight>offset+Height)ScrollTo(next);
   e.Handled=true;
  }
  protected override void Dispose(bool disposing){if(disposing){info.Dispose();scene.Dispose();}base.Dispose(disposing);}
 }
}
