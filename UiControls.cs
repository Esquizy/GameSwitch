using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Drawing.Drawing2D;

namespace GameSwitch {
    internal sealed class DarkRenderer : ToolStripProfessionalRenderer {
        public DarkRenderer():base(new Palette()){RoundedEdges=false;}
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
        public int DropDownWidth {get;set;}
        public event EventHandler SelectedIndexChanged;
        public int SelectedIndex {get{return index;}set{int n=value>=0&&value<Items.Count?value:-1;if(n==index)return;index=n;Invalidate();if(SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);}}
        public object SelectedItem {get{return index>=0&&index<Items.Count?Items[index]:null;}set{SelectedIndex=Items.IndexOf(value);}}
        public DarkCombo(){Items=new ItemList(this);Height=33;Width=250;Font=Theme.Font(10);BackColor=Theme.Panel;ForeColor=Theme.Ink;TabStop=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;
            if(Width<10||Height<10)return;
            using(var path=Theme.Rounded(new Rectangle(0,0,Width-1,Height-1),6))
            using(var b=new SolidBrush(Theme.Panel))using(var p=new Pen(Focused?Theme.Accent:Theme.Edge)){g.FillPath(b,path);g.DrawPath(p,path);}
            TextRenderer.DrawText(g,SelectedItem==null?"Выберите устройство":SelectedItem.ToString(),Font,new Rectangle(10,0,Width-38,Height),SelectedItem==null?Theme.Sub:Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
            using(var p=new Pen(Theme.Accent,2)){int x=Width-17,y=Height/2;g.DrawLines(p,new[]{new Point(x-4,y-2),new Point(x,y+2),new Point(x+4,y-2)});}
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();Open();}}
        protected override bool IsInputKey(Keys k){return k==Keys.Up||k==Keys.Down||base.IsInputKey(k);}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Enter||e.KeyCode==Keys.Space){Open();e.Handled=true;}else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){SelectedIndex=Math.Max(0,Math.Min(Items.Count-1,index+(e.KeyCode==Keys.Up?-1:1)));e.Handled=true;}}
        void Open(){
            if(Items.Count==0)return;
            var menu=new ContextMenuStrip{Renderer=new DarkRenderer(),ShowImageMargin=false,BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=Font};
            menu.AutoSize=false;menu.Width=Math.Min(Screen.FromControl(this).WorkingArea.Width-24,Math.Max(Width,DropDownWidth));menu.Height=Math.Min(Screen.FromControl(this).WorkingArea.Height-30,Items.Count*30+8);menu.MaximumSize=new Size(menu.Width,menu.Height);
            for(int i=0;i<Items.Count;i++){int j=i;var item=new ToolStripMenuItem(Items[i].ToString()){ForeColor=i==index?Theme.Accent:Theme.Ink,AutoSize=false,Height=30,Width=menu.Width-12};item.Click+=(s,e)=>SelectedIndex=j;menu.Items.Add(item);}
            menu.Closed+=(s,e)=>menu.Dispose();menu.Show(this,new Point(0,Height));
        }
    }
    internal sealed class DarkSlider : Control {
        int value; public int Minimum{get;set;} public int Maximum{get;set;} public int Step{get;set;} public double Scale{get;set;}
        public event EventHandler ValueChanged;
        public int Value{get{return value;}set{int n=Math.Max(Minimum,Math.Min(Maximum,value));if(n==this.value)return;this.value=n;Invalidate();if(ValueChanged!=null)ValueChanged(this,EventArgs.Empty);}}
        public DarkSlider(){Height=34;Width=300;Minimum=1;Maximum=15;Step=1;Scale=1;TabStop=true;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);}
        protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(Parent==null?Theme.Bg:Parent.BackColor);g.SmoothingMode=SmoothingMode.AntiAlias;int w=Math.Max(1,Width-90),x=12+(int)((double)(Value-Minimum)/Math.Max(1,Maximum-Minimum)*w),y=Height/2;using(var p=new Pen(Theme.Edge,5))g.DrawLine(p,12,y,12+w,y);using(var p=new Pen(Theme.Accent,5))g.DrawLine(p,12,y,x,y);using(var b=new SolidBrush(Theme.Accent))g.FillEllipse(b,x-7,y-7,14,14);TextRenderer.DrawText(g,(Value*Scale).ToString("0.#")+" с",Theme.Font(10,true),new Rectangle(Width-65,0,65,Height),Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.Right);}
        void Pick(int x){int n=Minimum+(int)Math.Round((double)(x-12)/Math.Max(1,Width-90)*(Maximum-Minimum)/Step)*Step;Value=n;}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(e.Button==MouseButtons.Left){Focus();Capture=true;Pick(e.X);}}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(Capture)Pick(e.X);}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);Capture=false;}
        protected override bool IsInputKey(Keys k){return k==Keys.Left||k==Keys.Right||base.IsInputKey(k);}
        protected override void OnKeyDown(KeyEventArgs e){base.OnKeyDown(e);if(e.KeyCode==Keys.Left)Value-=Step;if(e.KeyCode==Keys.Right)Value+=Step;}
    }
}
