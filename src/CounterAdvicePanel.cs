using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
    public sealed class CounterAdvicePanel : UserControl {
        readonly HudAdvice advice;
        readonly Settings settings;
        readonly Action changed;
        readonly ProfileImages images = new ProfileImages();
        readonly HeroImages heroes = new HeroImages();
        readonly ToolTip tips = new ToolTip();
        readonly Label context = new Label { Dock=DockStyle.Top,Height=64,AutoEllipsis=true,Padding=new Padding(16,8,10,0) };
        readonly FlowLayoutPanel header = Bar();
        readonly FlowLayoutPanel manual = Bar();
        readonly FlowLayoutPanel lane = Bar();
        readonly FlowLayoutPanel cards = new FlowLayoutPanel { Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(12,6,12,14) };
        readonly ArchiveFilter mode = new ArchiveFilter { Width=192 };
        readonly ArchiveFilter marked = new ArchiveFilter { Width=216 };
        readonly Button more,options,clearLane,undo,clearMarks;
        bool expanded,manualOpen,updating;
        int revision=-1,itemRevision=-1,artRevision=-1;
        string language,laneKey,markedKey,modeKey;
        long antiHealAccount;
        int antiHealHero;
        string antiHealIdentity;

        static string T(string en,string ru) { return L.Choose(en,ru); }
        static FlowLayoutPanel Bar() { return new FlowLayoutPanel { Dock=DockStyle.Top,AutoSize=true,WrapContents=true,Padding=new Padding(12,1,12,4),BackColor=WorkspaceSkin.Solid }; }
        static Button Button(FlowLayoutPanel bar,Action clicked) {
            var button = new Button { AutoSize=true,MinimumSize=new Size(0,34),Padding=new Padding(8,0,8,0),UseMnemonic=false };
            WorkspaceSkin.ButtonStyle(button);
            button.Click += (sender,args)=>clicked();
            bar.Controls.Add(button);
            return button;
        }

        public CounterAdvicePanel(HudAdvice advice,Settings settings,Action changed) {
            this.advice=advice;this.settings=settings;this.changed=changed;
            Dock=DockStyle.Fill;BackColor=WorkspaceSkin.Background;ForeColor=WorkspaceSkin.Text;DoubleBuffered=true;
            context.BackColor=WorkspaceSkin.Solid;context.ForeColor=WorkspaceSkin.Text;
            cards.BackColor=WorkspaceSkin.Background;
            more=Button(header,()=>{expanded=!expanded;RefreshAdvice(true);});
            options=Button(header,()=>{manualOpen=!manualOpen;RefreshAdvice(true);});
            manual.Controls.Add(mode);manual.Controls.Add(marked);
            clearLane=Button(manual,()=>{advice.SelectLane("");RefreshAdvice(true);});
            undo=Button(manual,()=>{var ids=advice.MarkedOwned;if(marked.SelectedIndex>=0&&marked.SelectedIndex<ids.Length)advice.SetOwned(ids[marked.SelectedIndex],false);RefreshAdvice(true);});
            clearMarks=Button(manual,()=>{advice.ClearOwned();RefreshAdvice(true);});
            mode.SelectedIndexChanged+=(sender,args)=>{
                if(updating||mode.SelectedIndex<0)return;
                antiHealAccount=0;settings.CounterMode=mode.SelectedIndex;changed();RefreshAdvice(true);
            };
            cards.Resize+=(sender,args)=>FitCards();
            Controls.Add(cards);Controls.Add(lane);Controls.Add(manual);Controls.Add(header);Controls.Add(context);
            RefreshAdvice(true);
        }

        public void ShowCategory(long account,int hero) {
            antiHealAccount=account;antiHealHero=hero;antiHealIdentity=advice.CurrentContext.Identity;
            if(account>0)expanded=true;
            RefreshAdvice(true);
        }

        public void RefreshAdvice(bool force=false) {
            if(IsDisposed)return;
            var live=advice.CurrentContext;
            if(antiHealAccount>0&&(live.Identity!=antiHealIdentity||!live.Enemies.Any(p=>p.AccountId==antiHealAccount&&p.Hero==antiHealHero)))antiHealAccount=0;
            var selectedMode=(CounterMode)settings.CounterMode;
            var picks=antiHealAccount>0?advice.GetHistoricalAntiHeal(antiHealAccount,antiHealHero):advice.GetCategory(selectedMode);
            string scope=antiHealAccount>0?T("Historical healing · conditional","История лечения · условный совет"):selectedMode==CounterMode.Auto
                ? live.LanePhase&&live.LaneEnemies.Length>0?T("Automatic · lane","Автоматически · линия"):T("Automatic · team","Автоматически · команда")
                : T("Manual selection","Ручной режим");
            string souls=live.Souls.HasValue?live.Souls.Value.ToString("N0"):T("unknown","неизвестно");
            string inventory=live.InventoryKnown?T("Live items observed","Есть текущие предметы"):T("Inventory unavailable","Инвентарь недоступен");
            string capacity=live.FreeItemSlots.HasValue?" · "+T("Free slots ","Свободные слоты ")+live.FreeItemSlots.Value:"";
            string summary=advice.Context+"\n"+scope+"   |   "+T("Souls ","Души ")+souls+"   |   "+inventory+capacity;
            if(context.Text!=summary)context.Text=summary;
            int currentRevision=advice.Revision,currentItems=ItemPresentation.Revision,currentArt=AssetLibrary.Revision;
            if(!force&&revision==currentRevision&&itemRevision==currentItems&&artRevision==currentArt&&language==L.Language)return;
            revision=currentRevision;itemRevision=currentItems;artRevision=currentArt;language=L.Language;
            more.Text=expanded?T("Top picks","Главные рекомендации"):T("All recommendations","Все рекомендации");
            more.Visible=picks.Length>4||expanded;
            options.Text=manualOpen?T("Hide manual options","Скрыть ручные настройки"):T("Manual options","Ручные настройки");
            manual.Visible=lane.Visible=manualOpen;
            clearLane.Text=T("Reset lane","Сбросить линию");undo.Text=T("Undo purchase mark","Снять отметку");clearMarks.Text=T("Clear marks","Сбросить отметки");
            if(manualOpen)RefreshManual(live);
            cards.SuspendLayout();
            try {
                tips.RemoveAll();
                while(cards.Controls.Count>0)cards.Controls[0].Dispose();
                foreach(var pick in picks.Take(expanded?32:4))cards.Controls.Add(CreateCard(pick,live.FreeItemSlots==0));
                if(picks.Length==0)cards.Controls.Add(new Label { AutoSize=true,Margin=new Padding(16),ForeColor=WorkspaceSkin.Muted,
                    Text=live.Focus==null||live.Enemies.Length==0?T("Suggestions appear when match and hero data are available.","Советы появятся, когда будут доступны данные матча и героев."):
                        T("No matching items for the available data.","По доступным данным подходящие предметы не найдены.") });
                FitCards();
            } finally { cards.ResumeLayout(true); }
        }

        void RefreshManual(CounterContext live) {
            updating=true;
            try {
                string nextMode=language+":"+settings.CounterMode;
                if(modeKey!=nextMode){modeKey=nextMode;mode.Fill(settings.CounterMode,new[]{T("Automatic","Автоматический"),T("Enemy team","Вражеская команда"),T("Lane opponents","Соперники линии"),T("Situational","Ситуационные")});}
                var selected=advice.ManualLanes;
                string next=live.Identity+":"+artRevision+":"+language+":"+string.Join(",",live.Enemies.Select(p=>CounterContext.Key(p)+"/"+p.Hero))+":"+string.Join(",",selected);
                if(laneKey!=next){
                    laneKey=next;lane.SuspendLayout();
                    try {
                        while(lane.Controls.Count>0)lane.Controls[0].Dispose();
                        foreach(var enemy in live.Enemies){
                            string id=CounterContext.Key(enemy);var button=Button(lane,()=>{advice.ToggleLane(id);RefreshAdvice(true);});
                            bool active=selected.Contains(id);button.Text=(active?"✓ ":"")+LocalSnapshot.HeroName(enemy.Hero);
                            button.Image=heroes.Get(enemy.Hero);button.TextImageRelation=TextImageRelation.ImageBeforeText;
                            if(active)button.BackColor=WorkspaceSkin.Elevated;
                        }
                    } finally { lane.ResumeLayout(true); }
                }
                var ids=advice.MarkedOwned;string nextMarks=ItemPresentation.Locale+":"+itemRevision+":"+string.Join(",",ids);
                if(markedKey!=nextMarks){markedKey=nextMarks;marked.Fill(0,ids.Select(advice.OwnedName).ToArray());}
                undo.Enabled=clearMarks.Enabled=ids.Length>0;clearLane.Enabled=selected.Length>0;
            } finally { updating=false; }
        }

        Control CreateCard(ItemSuggestion pick,bool full) {
            var card=new CounterCard(pick,full,images) { Margin=new Padding(5,5,6,8) };
            var mark=new Button { Text=T("Mark purchased","Отметить покупку"),Width=166,Height=30,Visible=manualOpen,Anchor=AnchorStyles.Bottom|AnchorStyles.Left,AutoEllipsis=true };
            WorkspaceSkin.ButtonStyle(mark);card.Controls.Add(mark);card.Resize+=(sender,args)=>mark.Location=new Point(12,card.ClientSize.Height-mark.Height-9);
            mark.Click+=(sender,args)=>{advice.SetOwned(pick.Id,true);RefreshAdvice(true);};
            tips.SetToolTip(card,string.Join("\n\n",new[]{pick.DisplayName,pick.Target,pick.Condition,pick.Why}.Where(s=>!string.IsNullOrEmpty(s))));
            return card;
        }

        void FitCards() {
            int available=Math.Max(190,cards.ClientSize.Width-cards.Padding.Horizontal-SystemInformation.VerticalScrollBarWidth);
            float dpi=DeviceDpi/96f;
            int columns=available>=1320*dpi?4:expanded&&available>=960*dpi?3:available>=540*dpi?2:1;
            int width=Math.Min((int)(460*dpi),available/columns-12);
            foreach(var card in cards.Controls.OfType<CounterCard>()) {
                int height=(int)((manualOpen?210:174)*dpi);
                if(card.Width!=width||card.Height!=height)card.Size=new Size(width,height);
            }
        }

        protected override void Dispose(bool disposing) { if(disposing){tips.Dispose();images.Dispose();heroes.Dispose();}base.Dispose(disposing); }

        sealed class CounterCard : Panel {
            readonly ItemSuggestion pick;
            readonly bool full;
            readonly ProfileImages images;
            public CounterCard(ItemSuggestion pick,bool full,ProfileImages images) {
                this.pick=pick;this.full=full;this.images=images;DoubleBuffered=true;ResizeRedraw=true;
                BackColor=WorkspaceSkin.Background;AccessibleName=pick.DisplayName+" · "+pick.Target;
            }
            protected override void OnPaint(PaintEventArgs e) {
                base.OnPaint(e);
                var g=e.Graphics;float unit=DeviceDpi/96f,w=Width/unit,h=Height/unit;
                g.ScaleTransform(unit,unit);g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Theme.Fill(g,WorkspaceSkin.Solid,new RectangleF(1,1,w-2,h-2),10);
                var icon=new RectangleF(12,13,44,44);Theme.Fill(g,WorkspaceSkin.Elevated,icon,7);
                var image=images.Get(Path.Combine(HudAdvice.IconFolder,pick.Id+".png"));
                if(image==null)Design.Text(g,"?",18,WorkspaceSkin.Muted,new RectangleF(27,20,23,30),true);else g.DrawImage(image,icon);
                Design.Text(g,pick.DisplayName,15,WorkspaceSkin.Text,new RectangleF(66,12,w-78,22),true);
                string price=pick.Cost.HasValue?pick.Cost.Value.ToString("N0")+T(" souls"," душ"):T("Price unknown","Цена неизвестна");
                Design.Text(g,price,12,WorkspaceSkin.Gold,new RectangleF(66,37,w-78,18),true);
                string timing=full?T("Slot needed","Нужен слот"):pick.Affordable==true?T("Now","Сейчас"):pick.Affordable==false?T("Next purchase","Следующая покупка"):T("Price check","Проверьте души");
                if(pick.EvidenceBacked)timing+=" · "+T("Observed threat","Замеченная угроза");
                else if(pick.Alternative)timing+=" · "+T("Alternative","Альтернатива");
                Design.Text(g,timing,11,WorkspaceSkin.Teal,new RectangleF(12,64,w-24,19),true);
                Design.Text(g,T("Against ","Против ")+pick.Target,12,WorkspaceSkin.Text,new RectangleF(12,86,w-24,20));
                string why=!string.IsNullOrWhiteSpace(pick.Condition)?pick.Condition:pick.Why;
                var reason=Rectangle.Round(new RectangleF(12,111,w-24,50));
                using(var font=new Font("Segoe UI",11*unit,GraphicsUnit.Pixel)) {
                    var graphicsState=g.Save();g.ResetTransform();
                    reason=new Rectangle((int)(reason.X*unit),(int)(reason.Y*unit),(int)(reason.Width*unit),(int)(reason.Height*unit));
                    TextRenderer.DrawText(g,why??"",font,reason,WorkspaceSkin.Muted,TextFormatFlags.WordBreak|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
                    g.Restore(graphicsState);
                }
            }
        }
    }
}
