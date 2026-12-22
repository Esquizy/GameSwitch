using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;

namespace GameSwitch {
    // A single, bounded row: no auto-sized footer or nested flow layout can move
    // the update action outside the window. All positions are relative to its client size.
    internal sealed class NavigationStrip : Panel {
        readonly Button[] tabs;
        readonly Button update;
        readonly ToolTip updateTip=new ToolTip();
        string release;
        bool layingOut,showUpdate;
        public NavigationStrip(Button home,Button settings,Button changes,Action install){
            Dock=DockStyle.Fill;Margin=new Padding(0);BackColor=Theme.Bg;
            tabs=new[]{home,settings,changes};
            update=Theme.Button("Обновить");update.ForeColor=Theme.Accent;
            update.FlatAppearance.BorderColor=Theme.Edge;update.Visible=false;
            update.Click+=(s,e)=>install();
            foreach(var tab in tabs){tab.Dock=DockStyle.None;Controls.Add(tab);}
            Controls.Add(update);
        }
        internal Button UpdateButton {get{return update;}}
        internal void SetNotice(string version,bool available,bool enabled){
            release=version;showUpdate=available&&!String.IsNullOrEmpty(version);
            update.Enabled=enabled;update.Visible=showUpdate;
            updateTip.SetToolTip(update,showUpdate?"Доступна новая версия "+version+". Нажмите для обновления.":"");
            PerformLayout();
        }
        protected override void OnLayout(LayoutEventArgs e){
            base.OnLayout(e);if(layingOut||tabs==null||update==null)return;
            layingOut=true;
            try{
                int width=ClientSize.Width,height=Math.Max(0,Math.Min(ClientSize.Height-3,Math.Max(37,TextRenderer.MeasureText("Ag",tabs[0].Font).Height+16)));
                int gap=8,usable=Math.Max(0,width-2*gap);
                int[] pref={120,134,135};
                for(int i=0;i<tabs.Length;i++)pref[i]=Math.Max(pref[i],TextRenderer.MeasureText(tabs[i].Text,tabs[i].Font).Width+22);
                int maxNotice=showUpdate?Math.Min(260,Math.Max(0,width-3*gap-TextRenderer.MeasureText(tabs[0].Text,tabs[0].Font).Width-TextRenderer.MeasureText(tabs[1].Text,tabs[1].Font).Width-TextRenderer.MeasureText(tabs[2].Text,tabs[2].Font).Width-66)):0;
                int wanted=showUpdate?Math.Min(maxNotice,TextRenderer.MeasureText("Обновить  ·  "+release,update.Font).Width+26):0;
                int tabSpace=Math.Max(0,usable-(showUpdate?wanted+gap:0));
                int total=pref[0]+pref[1]+pref[2],x=0;
                for(int i=0;i<tabs.Length;i++){
                    int w=total>tabSpace?(int)((long)pref[i]*tabSpace/total):pref[i];
                    tabs[i].SetBounds(x,0,w,height);x+=w+gap;
                }
                if(showUpdate){
                    int w=Math.Min(wanted,Math.Max(0,width-x));
                    string full="Обновить  ·  "+release;
                    update.Text=TextRenderer.MeasureText(full,update.Font).Width+16<=w?full:"Обновить";
                    update.SetBounds(width-w,0,w,height);
                }
            }finally{layingOut=false;}
        }
        protected override void Dispose(bool disposing){if(disposing)updateTip.Dispose();base.Dispose(disposing);}
    }
    internal class RoundedButton : Button {
        bool hover,pressed;
        public bool WrapText {get;set;}
        public RoundedButton(){
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
            MouseEnter+=(s,e)=>{hover=true;Invalidate();};MouseLeave+=(s,e)=>{hover=false;pressed=false;Invalidate();};
            MouseDown+=(s,e)=>{pressed=e.Button==MouseButtons.Left;Invalidate();};MouseUp+=(s,e)=>{pressed=false;Invalidate();};
            GotFocus+=(s,e)=>Invalidate();LostFocus+=(s,e)=>{pressed=false;Invalidate();};
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Width<4||Height<4)return;
            var bg=BackColor;
            if(Enabled&&hover)bg=FlatAppearance.MouseOverBackColor.IsEmpty?ControlPaint.Light(bg,.12f):FlatAppearance.MouseOverBackColor;
            if(Enabled&&pressed)bg=ControlPaint.Dark(bg,.08f);
            using(var path=Theme.Rounded(new Rectangle(1,1,Width-3,Height-3),10))
            using(var brush=new SolidBrush(bg))
            using(var pen=new Pen(Focused?Theme.Accent:FlatAppearance.BorderColor.IsEmpty?Theme.Edge:FlatAppearance.BorderColor)){
                g.FillPath(brush,path);if(FlatAppearance.BorderSize>0||Focused)g.DrawPath(pen,path);
            }
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|(WrapText?TextFormatFlags.WordBreak:TextFormatFlags.SingleLine);
            flags|=TextAlign==ContentAlignment.MiddleLeft||TextAlign==ContentAlignment.TopLeft||TextAlign==ContentAlignment.BottomLeft?TextFormatFlags.Left:TextAlign==ContentAlignment.MiddleRight?TextFormatFlags.Right:TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(8,0,Math.Max(1,Width-16),Height),Enabled?ForeColor:Theme.Sub,flags);
        }
    }
    internal sealed class RemapKeyButton : RoundedButton {
        public event Action<int> Captured;
        protected override bool ProcessCmdKey(ref Message msg,Keys data){
            Keys key=data&Keys.KeyCode;
            if(key==Keys.Tab)return base.ProcessCmdKey(ref msg,data);
            if(Captured!=null)Captured((int)key);
            return true;
        }
    }
    internal sealed class DarkRenderer : ToolStripProfessionalRenderer {
        public DarkRenderer():base(new Palette()){RoundedEdges=true;}
        sealed class Palette:ProfessionalColorTable {
            public override Color ToolStripDropDownBackground {get{return Theme.Panel;}}
            public override Color ImageMarginGradientBegin {get{return Theme.Panel;}}
            public override Color ImageMarginGradientMiddle {get{return Theme.Panel;}}
            public override Color ImageMarginGradientEnd {get{return Theme.Panel;}}
            public override Color MenuBorder {get{return Theme.Edge;}}
            public override Color MenuItemBorder {get{return Theme.Accent;}}
            public override Color MenuItemSelected {get{return Theme.Edge;}}
        }
    }
    internal sealed class DarkCombo : Control {
        public sealed class ItemList : List<object> {
            readonly DarkCombo owner;
            public ItemList(DarkCombo c){owner=c;}
            public new void Clear(){base.Clear();owner.SelectedIndex=-1;}
        }
        public ItemList Items {get;private set;}
        int index=-1;
        ContextMenuStrip dropDown;
        int menuGeneration;
        public int DropDownWidth {get;set;}
        public event EventHandler SelectedIndexChanged;
        public int SelectedIndex {get{return index;}set{int n=value>=0&&value<Items.Count?value:-1;if(n==index)return;index=n;Invalidate();if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);}}
        public object SelectedItem {get{return index>=0&&index<Items.Count?Items[index]:null;}set{SelectedIndex=Items.IndexOf(value);}}
        public DarkCombo(){Items=new ItemList(this);Height=33;Width=250;Font=Theme.Font(10);BackColor=Theme.Panel;ForeColor=Theme.Ink;TabStop=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Width<10||Height<10)return;
            using(var path=Theme.Rounded(new Rectangle(0,0,Width-1,Height-1),9))
            using(var b=new SolidBrush(Theme.Panel))using(var p=new Pen(Focused?Theme.Accent:Theme.Edge)){g.FillPath(b,path);g.DrawPath(p,path);}
            TextRenderer.DrawText(g,SelectedItem==null?"Выберите устройство":SelectedItem.ToString(),Font,new Rectangle(10,0,Width-38,Height),SelectedItem==null?Theme.Sub:Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            using(var p=new Pen(Theme.Accent,2)){int x=Width-17,y=Height/2;g.DrawLines(p,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});}
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();Open();}}
        protected override bool IsInputKey(Keys k){return k==Keys.Up||k==Keys.Down||base.IsInputKey(k);}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){Open();e.Handled=true;}else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){SelectedIndex=Math.Max(0,Math.Min(Items.Count-1,index+(e.KeyCode==Keys.Up?-1:1)));e.Handled=true;}}
        // Keep the popup alive until the owning control is disposed. WinForms
        // continues to use its handle after Closed, during OnItemClicked.
        internal ContextMenuStrip Open(){
            if(Items.Count==0||IsDisposed||Disposing)return null;
            if(dropDown!=null&&dropDown.Visible)return dropDown;
            if(dropDown==null||dropDown.IsDisposed)
                dropDown=new ContextMenuStrip{Renderer=new DarkRenderer(),ShowImageMargin=false,BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=Font};
            var menu=dropDown;
            // Do not rebuild a menu while it is handling a click.
            while(menu.Items.Count>0){var old=menu.Items[0];menu.Items.RemoveAt(0);old.Dispose();}
            int generation=++menuGeneration;
            menu.AutoSize=false;menu.Width=Math.Min(Screen.FromControl(this).WorkingArea.Width-24,Math.Max(Width,DropDownWidth));menu.Height=Math.Min(Screen.FromControl(this).WorkingArea.Height-30,Items.Count*30+8);menu.MaximumSize=new Size(menu.Width,menu.Height);
            for(int i=0;i<Items.Count;i++){
                int j=i;object original=Items[i];
                var item=new ToolStripMenuItem(original.ToString()){ForeColor=i==index?Theme.Accent:Theme.Ink,AutoSize=false,Height=30,Width=menu.Width-12};
                item.Click+=(sender,args)=>{
                    if(IsDisposed||Disposing||!IsHandleCreated)return;
                    // Selection handlers can open dialogs, rebuild lists or dispose this
                    // control. Run them after the native popup finishes dispatching.
                    try{BeginInvoke(new Action(()=>{
                        if(IsDisposed||Disposing||generation!=menuGeneration)return;
                        if(j<Items.Count&&Object.Equals(Items[j],original))SelectedIndex=j;
                    }));}catch(InvalidOperationException){/* owner is closing */}
                };
                menu.Items.Add(item);
            }
            menu.Show(this,new Point(0,Height));
            return menu;
        }
        protected override void Dispose(bool disposing){
            if(disposing&&dropDown!=null){
                ++menuGeneration;
                var menu=dropDown;dropDown=null;
                // Normal owner teardown is outside the item click (selection is deferred).
                menu.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    internal sealed class DarkSlider : Control {
        int value; public int Minimum{get;set;} public int Maximum{get;set;} public int Step{get;set;} public double Scale{get;set;}
        public event EventHandler ValueChanged;
        public int Value{get{return value;}set{int n=Math.Max(Minimum,Math.Min(Maximum,value));if(n==this.value)return;this.value=n;Invalidate();if(ValueChanged!=null)ValueChanged(this,EventArgs.Empty);}}
        public DarkSlider(){Height=34;Width=300;Minimum=1;Maximum=15;Step=1;Scale=1;TabStop=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);}
        protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;int w=Math.Max(1,Width-90),x=12+(int)((double)(Value-Minimum)/Math.Max(1,Maximum-Minimum)*w),y=Height/2;using(var p=new Pen(Theme.Edge,5)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,12,y,12+w,y);}using(var p=new Pen(Theme.Accent,5)){p.StartCap=p.EndCap=LineCap.Round;g.DrawLine(p,12,y,x,y);}using(var b=new SolidBrush(Theme.Accent))g.FillEllipse(b,x-7,y-7,14,14);TextRenderer.DrawText(g,(Value*Scale).ToString("0.#")+" с",Theme.Font(10,true),new Rectangle(Width-65,0,65,Height),Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Right);}
        void Pick(int x){int n=Minimum+(int)Math.Round((double)(x-12)/Math.Max(1,Width-90)*(Maximum-Minimum)/Step)*Step;Value=n;}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();Capture=true;Pick(e.X);}}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture)Pick(e.X);}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Capture=false;}
        protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Right||base.IsInputKey(k);}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Left)Value-=Step;if(e.KeyCode==Keys.Right)Value+=Step;}
    }
}

