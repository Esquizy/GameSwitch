using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GameSwitch {
    internal static class Theme {
        public static readonly Color Bg = Color.FromArgb(18,24,36), Panel = Color.FromArgb(28,38,55),
            Edge = Color.FromArgb(59,76,105), Ink = Color.FromArgb(239,242,250),
            Sub = Color.FromArgb(157,171,192), Accent = Color.FromArgb(137,155,255),
            Good = Color.FromArgb(111,220,170), Warn = Color.FromArgb(244,181,103);
        public static Font Font(float size, bool bold = false) { return new Font("Segoe UI",size,bold ? FontStyle.Bold : FontStyle.Regular); }
        public static Label Label(string value,float size=10,bool bold=false,Color? color=null) {
            return new Label { Text=value, ForeColor=color ?? Ink, Font=Font(size,bold), AutoSize=true, BackColor=Color.Transparent, Margin=new Padding(0,0,0,4) };
        }
        public static Button Button(string value, bool accent=false) {
            var b = new RoundedButton { Text=value, Height=37, FlatStyle=FlatStyle.Flat, Font=Font(10,true),
                BackColor=accent ? Accent : Panel, ForeColor=accent ? Bg : Ink, Cursor=Cursors.Hand, AutoSize=false,
                Margin=new Padding(0,0,8,6), UseVisualStyleBackColor=false };
            b.FlatAppearance.BorderColor = accent ? Accent : Edge;
            b.FlatAppearance.MouseOverBackColor = accent ? Color.FromArgb(164,178,255) : Color.FromArgb(39,46,60);
            return b;
        }
        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
        public static Icon MakeIcon() {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath)??(Icon)SystemIcons.Application.Clone(); }
            catch { return (Icon)SystemIcons.Application.Clone(); }
        }
        public static GraphicsPath Rounded(Rectangle bounds,int radius) {
            var p = new GraphicsPath(); radius=Math.Max(0,Math.Min(radius,Math.Min(bounds.Width,bounds.Height)/2));if(radius==0){p.AddRectangle(bounds);return p;}int d = radius * 2;
            p.AddArc(bounds.X,bounds.Y,d,d,180,90); p.AddArc(bounds.Right-d,bounds.Y,d,d,270,90);
            p.AddArc(bounds.Right-d,bounds.Bottom-d,d,d,0,90); p.AddArc(bounds.X,bounds.Bottom-d,d,d,90,90);
            p.CloseFigure(); return p;
        }
    }

    internal sealed class ModeCard : Button {
        public string Title, Caption, Hotkey, PadHotkey, Details, AudioText, MicText, Kind;
        public string StateText;
        public bool Active, Ready;
        bool hover;
        public ModeCard(string title,string caption,string kind) {
            Title=title; Caption=caption; Kind=kind; Text=title;
            AccessibleName=title; FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0;
            BackColor=Theme.Bg; ForeColor=Theme.Ink; Dock=DockStyle.Fill;
            Margin=new Padding(0,0,0,10); Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer, true);
            MouseEnter+=(s,e)=>{hover=true;Invalidate();}; MouseLeave+=(s,e)=>{hover=false;Invalidate();};
            GotFocus+=(s,e)=>Invalidate(); LostFocus+=(s,e)=>Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e) {
            Graphics g=e.Graphics; g.Clear(Theme.Bg); g.SmoothingMode=SmoothingMode.AntiAlias;
            int w=ClientSize.Width,h=ClientSize.Height;
            if(w<32||h<32)return;
            var bounds=new Rectangle(1,1,w-3,h-3);
            Color bg=Active?Color.FromArgb(30,48,48):hover?Color.FromArgb(35,42,55):Theme.Panel;
            if(!Enabled) bg=Theme.Panel;
            using(var path=Theme.Rounded(bounds,13))
            using(var brush=new SolidBrush(bg))
            using(var pen=new Pen(Active?Theme.Good:Focused?Theme.Accent:Theme.Edge,Active?1.7f:1f)) {
                g.FillPath(brush,path);g.DrawPath(pen,path);
            }
            int unit=36, ix=14,iy=12, titleX=ix+unit+10;
            using(var q=Theme.Rounded(new Rectangle(ix,iy,unit,unit),9))
            using(var b=new SolidBrush(Active?Color.FromArgb(42,72,65):Color.FromArgb(42,48,70))) g.FillPath(b,q);
            using(var pen=new Pen(Active?Theme.Good:Theme.Accent,2.1f)) {
                pen.StartCap=LineCap.Round;pen.EndCap=LineCap.Round;
                int x=ix+7,y=iy+9,sz=unit-14;
                if(Kind=="switch"){
                    g.DrawLine(pen,x,y+5,x+sz,y+5);g.DrawLine(pen,x+sz,y+5,x+sz-5,y);
                    g.DrawLine(pen,x+sz,y+16,x,y+16);g.DrawLine(pen,x,y+16,x+5,y+21);
                }else{
                    g.DrawRectangle(pen,x,y,sz,sz*2/3);
                    g.DrawLine(pen,x+sz/2,y+sz*2/3,x+sz/2,y+sz*2/3+5);
                    g.DrawLine(pen,x+sz/4,y+sz*2/3+5,x+sz*3/4,y+sz*2/3+5);
                }
            }
            var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine;
            using(var f=Theme.Font(13,true)) using(var sm=Theme.Font(9.5f)) using(var k=Theme.Font(9,true)) {
                int stateWidth=Math.Min(116,w/3);
                TextRenderer.DrawText(g,Title,f,new Rectangle(titleX,11,Math.Max(20,w-titleX-12),25),Theme.Ink,flags);
                TextRenderer.DrawText(g,StateText??(Active?"АКТИВЕН":Ready?"ГОТОВ":"ПРОВЕРИТЬ"),k,new Rectangle(w-stateWidth-12,36,stateWidth,20),Active?Theme.Good:Ready?Theme.Sub:Theme.Warn,flags|TextFormatFlags.Right);
                TextRenderer.DrawText(g,Caption,sm,new Rectangle(titleX,35,Math.Max(20,w-titleX-stateWidth-15),18),Theme.Sub,flags);
                int y=59, line=20;
                if(h>=185)line=Math.Min(38,Math.Max(24,(h-113)/3));
                string[] info={Details,AudioText,MicText};
                foreach(string value in info){if(!String.IsNullOrEmpty(value)){if(y+line>h-46)break;TextRenderer.DrawText(g,value,sm,new Rectangle(ix,y,w-ix-13,line),Theme.Ink,flags);y+=line;}}
                int bottom=Math.Max(y+2,h-48);
                if(bottom+20<=h)TextRenderer.DrawText(g,"Клавиатура  ·  "+(Hotkey??"—"),sm,new Rectangle(ix,bottom,w-ix-14,21),Theme.Accent,flags);
                if(bottom+41<=h)TextRenderer.DrawText(g,"Геймпад  ·  "+(PadHotkey??"Не назначено"),sm,new Rectangle(ix,bottom+20,w-ix-14,21),Theme.Accent,flags);
            }

        }
    }

    internal sealed class KeyField : RoundedButton {
        public int Value;
        public KeyField(int value) {
            BackColor=Theme.Panel; ForeColor=Theme.Ink; FlatStyle=FlatStyle.Flat; UseVisualStyleBackColor=false;
            FlatAppearance.BorderColor=Theme.Accent;FlatAppearance.MouseOverBackColor=Color.FromArgb(39,46,60);
            Font=Theme.Font(10,true); Width=430;Height=37;Margin=new Padding(0,0,8,6); Cursor=Cursors.Hand;Value=value; Text=Format(value); TabStop=true;
            GotFocus+=(s,e)=>{FlatAppearance.BorderColor=Theme.Accent;Text=Format(Value)+"  ·  нажмите клавиши";};
            LostFocus+=(s,e)=>{FlatAppearance.BorderColor=Theme.Accent;Text=Format(Value);};
        }
        public static string Format(int value) {
            if(value==0)return "Не назначено";
            int m=value>>16; var parts=new List<string>();
            if((m&2)!=0)parts.Add("Ctrl"); if((m&1)!=0)parts.Add("Alt"); if((m&4)!=0)parts.Add("Shift");
            if((m&8)!=0)parts.Add("Win"); parts.Add(((Keys)(value&0xFFFF)).ToString());
            return String.Join(" + ",parts);
        }
        protected override void OnKeyDown(KeyEventArgs e) {
            if(e.KeyCode==Keys.Tab){base.OnKeyDown(e);return;}
            e.Handled=true;e.SuppressKeyPress=true;
            if(e.KeyCode==Keys.Delete&& !e.Control&&!e.Alt&&!e.Shift){Value=0;Text=Format(Value);return;}
            if(e.KeyCode==Keys.ControlKey||e.KeyCode==Keys.ShiftKey||e.KeyCode==Keys.Menu)return;
            int mods=(e.Control?2:0)|(e.Alt?1:0)|(e.Shift?4:0);
            if(mods==0&&((int)e.KeyCode<(int)Keys.F13||(int)e.KeyCode>(int)Keys.F24))return;
            Value=(mods<<16)|(int)e.KeyCode; Text=Format(Value);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if ((keyData & Keys.KeyCode)==Keys.Tab) return base.ProcessCmdKey(ref msg,keyData);
            OnKeyDown(new KeyEventArgs(keyData)); return true;
        }
    }

    internal sealed class ToggleCheck : CheckBox {
        public ToggleCheck(string caption,bool value){
            Text=caption;Checked=value;AutoSize=false;Width=720;Height=34;Margin=new Padding(0,2,0,4);
            ForeColor=Theme.Ink;BackColor=Theme.Bg;Font=Theme.Font(10);Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            CheckedChanged+=(s,e)=>Invalidate();GotFocus+=(s,e)=>Invalidate();LostFocus+=(s,e)=>Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.Clear(Theme.Bg);g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var path=Theme.Rounded(new Rectangle(1,6,42,22),11))
            using(var brush=new SolidBrush(Checked?Theme.Accent:Theme.Panel))
            using(var edge=new Pen(Focused?Theme.Accent:Theme.Edge)){g.FillPath(brush,path);g.DrawPath(edge,path);}
            using(var b=new SolidBrush(Checked?Theme.Bg:Theme.Sub))g.FillEllipse(b,Checked?23:5,10,14,14);
            TextRenderer.DrawText(g,Text,Font,new Rectangle(53,0,Math.Max(10,Width-55),Height),Theme.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
    }

    internal sealed class ScrollTrack : Control {
        int value,maximum,page=1,grab=-1;
        public event Action<int> Scrolled;
        public int Value{get{return value;}}
        public ScrollTrack(){Width=15;Dock=DockStyle.Right;Cursor=Cursors.Hand;TabStop=false;SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.AllPaintingInWmPaint,true);}
        public void SetRange(int content,int viewport){page=Math.Max(1,viewport);maximum=Math.Max(0,content-page);SetValue(value);Invalidate();}
        public void SetValue(int v){int next=Math.Max(0,Math.Min(maximum,v));if(next!=value){value=next;if(Scrolled!=null)Scrolled(value);}Invalidate();}
        Rectangle Thumb(){int track=Math.Max(1,Height-6),h=Math.Max(28,(int)((long)track*page/(page+maximum)));h=Math.Min(h,track);int y=maximum==0?0:(int)((long)(track-h)*value/maximum);return new Rectangle(4,3+y,7,h);}
        protected override void OnPaint(PaintEventArgs e){var g=e.Graphics;g.Clear(Theme.Bg);g.SmoothingMode=SmoothingMode.AntiAlias;if(maximum==0||Height<16)return;using(var p=Theme.Rounded(new Rectangle(4,3,7,Height-6),3))using(var b=new SolidBrush(Theme.Panel))g.FillPath(b,p);using(var p=Theme.Rounded(Thumb(),3))using(var b=new SolidBrush(Capture?Theme.Accent:Theme.Edge))g.FillPath(b,p);}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);if(maximum==0||e.Button!=MouseButtons.Left)return;var t=Thumb();if(e.Y<t.Top||e.Y>=t.Bottom){SetValue(value+(e.Y<t.Top?-page:page));t=Thumb();}grab=Math.Max(0,Math.Min(t.Height-1,e.Y-t.Top));Capture=true;}
        protected override void OnMouseMove(MouseEventArgs e){base.OnMouseMove(e);if(grab<0||!Capture)return;var t=Thumb();int room=Math.Max(1,Height-6-t.Height);SetValue((int)((long)(e.Y-grab-3)*maximum/room));}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);grab=-1;Capture=false;Invalidate();}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)grab=-1;Invalidate();}
        protected override void OnMouseWheel(MouseEventArgs e){base.OnMouseWheel(e);SetValue(value-e.Delta/120*72);}
    }

    internal sealed class ConfirmDisplay : Form {
        int seconds=15; System.Windows.Forms.Timer timer; Label count;
        public ConfirmDisplay() {
            Text="Проверка GameSwitch"; FormBorderStyle=FormBorderStyle.FixedDialog; StartPosition=FormStartPosition.CenterScreen;
            Size=new Size(460,220); MaximizeBox=false; MinimizeBox=false; TopMost=true; BackColor=Theme.Bg; ForeColor=Theme.Ink;
            Font=Theme.Font(10); ShowInTaskbar=true;
            var body=new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, Padding=new Padding(24), WrapContents=false };
            body.Controls.Add(Theme.Label("Видите изображение?",17,true));
            count=Theme.Label("Автоматический возврат через 15 секунд",10,false,Theme.Sub); body.Controls.Add(count);
            var row=new FlowLayoutPanel { Width=400,Height=55,WrapContents=false,Margin=new Padding(0,14,0,0) };
            var yes=Theme.Button("Сохранить режим",true);yes.Width=190;yes.DialogResult=DialogResult.OK;
            var no=Theme.Button("Вернуть назад");no.Width=170;no.DialogResult=DialogResult.Cancel;
            row.Controls.Add(yes);row.Controls.Add(no);body.Controls.Add(row);Controls.Add(body);
            AcceptButton=yes;CancelButton=no;
            timer=new System.Windows.Forms.Timer { Interval=1000 };
            timer.Tick+=(s,e)=>{seconds--;count.Text="Автоматический возврат через "+seconds+" сек.";if(seconds<=0){DialogResult=DialogResult.Cancel;Close();}};
            Shown+=(s,e)=>timer.Start(); FormClosed+=(s,e)=>{timer.Stop();timer.Dispose();};
        }
    }

    internal sealed partial class MainForm : Form {
        
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        Config cfg; DisplayProfile pc,tv,combined;
        CheckBox bootPcCheck;
        ModeCard[] cards; Label status,current,sub,pcInfo,tvInfo; ToolTip cardTips;
        Panel pageHost; Panel home,settings; Button homeNav,settingsNav;
        DarkCombo headphones,tvAudio; DarkSlider padHold; DarkCombo[] microphones; KeyField[] fields; CheckBox startup,steam,trayCheck,updateCheck,showAudio,padEnabled; Label updateInfo; Button updateButton; DarkSlider delay;
        NotifyIcon tray; System.Windows.Forms.Timer refresh;
        bool busy,exit,session,emergencyQueued,startHidden,hotkeysReady;
        ConfirmDisplay confirm;
        ControllerInput controllers; System.Windows.Forms.Timer padTimer; Label padStatus; Button[] padButtons; int padLearn=-1; DateTime learnUntil;
        NavigationStrip navigation; Label lastUpdateLabel;
        bool checkingUpdate; ReleaseInfo availableUpdate; DateTime nextUpdate=DateTime.UtcNow.AddSeconds(5);
        string lastStatus="Сначала сохраните профили и выберите звук.";
        public MainForm(bool hidden,bool startupLaunch=false) {
            startHidden=hidden; cfg=Store.Load();
            if(cfg.Startup)try{RepairStartup(true);}catch(Exception ex){Store.Log("Startup path: "+ex.Message);}
            try { pc=DisplayProfile.Load(Store.Pc);tv=DisplayProfile.Load(Store.Tv);combined=DisplayProfile.Load(Store.Combined); } catch(Exception ex){Store.Log(ex.ToString());lastStatus="Ошибка чтения профиля: "+ex.Message;}
            Text=VersionInfo.IsDev?"GameSwitch · DEV":"GameSwitch"; Font=Theme.Font(10); BackColor=Theme.Bg; ForeColor=Theme.Ink;
            FormBorderStyle=FormBorderStyle.None; StartPosition=FormStartPosition.CenterScreen; ClientSize=new Size(1160,820); MinimumSize=new Size(720,500); Padding=new Padding(7);
            AutoScaleMode=AutoScaleMode.Font; Icon=Theme.MakeIcon();
            CreateLayout(); holiday=new HolidayPanel(this,()=>cfg.HolidayEffects); MakeTray();
            controllers=new ControllerInput(Handle);padTimer=new System.Windows.Forms.Timer{Interval=50};padTimer.Tick+=(s,e)=>PollPads();padTimer.Start();
            // Initialize on the UI message loop, even if the form has never been shown.
            Action initialize=async ()=>{
                try {
                    string error=BindHotkeys(cfg.Keys);hotkeysReady=String.IsNullOrEmpty(error);
                    if(!hotkeysReady)Report(error,true);
                    if(File.Exists(Store.Pending)){
                        Report("Обнаружено незавершённое переключение. Восстанавливаем дисплеи.");
                        busy=true; UpdateButtons();
                        try { var p=DisplayProfile.Load(Store.Pending);Dictionary<string,string> ids;var recovered=Discovery.Rebind(p,Discovery.Detect(),out ids);if(recovered==null)throw new InvalidOperationException("Экраны восстановления пока недоступны.");await Task.Run(()=>Displays.Apply(recovered));File.Delete(Store.Pending);Report("Предыдущая конфигурация восстановлена."); }
                        catch(Exception ex){Report("Не удалось восстановить: "+ex.Message,true);}
                        finally{busy=false;UpdateButtons();}
                    }
                    if(cfg.PreferPcAtBoot&&!File.Exists(Store.Pending))await PrepareBootLayout(startupLaunch);
                    RefreshState();
                    // A normal tray launch must never show and then hide the form.
                    // Only failures needing attention or an explicit user action can open it.
                    if(startHidden){if(!hotkeysReady||File.Exists(Store.Pending))ShowWindow();}
                    else if(pc==null||tv==null)BeginInvoke(new Action(()=>QuickSetup()));
                }catch(Exception ex){Report(ex.Message,true);}
            };
            FormClosing+=ClosingChoice;
            FormClosed+=(s,e)=>{if(holiday!=null)holiday.Dispose();refresh.Stop();refresh.Dispose();if(padTimer!=null){padTimer.Stop();padTimer.Dispose();}if(controllers!=null)controllers.Dispose();Unbind();tray.Visible=false;tray.Dispose();if(cardTips!=null)cardTips.Dispose();};
            Resize+=(s,e)=>{UpdateFramePadding();if(WindowState==FormWindowState.Minimized&&cfg.Tray){padLearn=-1;UpdatePadButtons();Hide();}};
            refresh=new System.Windows.Forms.Timer{Interval=3000};refresh.Tick+=(s,e)=>{if(!busy&&!testingController){if(Visible)RefreshState();else if(DateTime.UtcNow>=nextScreenScan){nextScreenScan=DateTime.UtcNow.AddSeconds(9);try{RefreshBindings(Discovery.Detect());}catch{}}}WatchGameWindows();if(cfg.AutoUpdate&&!busy&&!testingController&&!checkingUpdate&&DateTime.UtcNow>=nextUpdate){nextUpdate=DateTime.UtcNow.AddHours(1);CheckUpdates(false);}};refresh.Start();
            BeginInvoke(initialize);
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e);int val=1;try{DwmSetWindowAttribute(Handle,20,ref val,4);}catch{} }
        protected override void WndProc(ref Message m) {
            if(FrameMessage(ref m))return;
            if(controllers!=null){try{if(m.Msg==0x00ff)controllers.Raw(m.LParam);else if(m.Msg==0x00fe&&m.WParam.ToInt64()==2)controllers.Remove(m.LParam);}catch(Exception ex){Store.Log("Controller: "+ex.Message);}}
            if(m.Msg==0x0312 && !testingController) {
                int id=m.WParam.ToInt32(); if(VersionInfo.IsDev)Store.Log("Hotkey keyboard action #"+id);
                if(id==106) Emergency();
                else if(!busy && fields!=null && !fields.Any(f=>f.Focused)) {
                    if(id>=101&&id<=103)BeginInvoke(new Action(()=>RunMode(id-101,false)));
                    else if(id==104)BeginInvoke(new Action(()=>ToggleAudio()));
                    else if(id==105)BeginInvoke(new Action(()=>SmartSwitch()));
                    else if(id==107)BeginInvoke(new Action(ShowQuickMenu));else if(id==108)BeginInvoke(new Action(()=>RunMode(3,false)));
                    else if(id>=CustomKeyBase&&id<CustomKeyBase+cfg.CustomProfiles.Count){var p=cfg.CustomProfiles[id-CustomKeyBase];BeginInvoke(new Action(()=>RunMode(3,false,p)));}
                }
            }
            base.WndProc(ref m);ResizeHit(ref m);
        }
        string BindHotkeys(int[] values) {
            Unbind();
            var errors=new List<string>();
            for(int i=0;i<8;i++){
                int v=values[i]; if(v==0)continue; uint mods=(uint)(v>>16)|0x4000;
                if(!RegisterHotKey(Handle,101+i,mods,(uint)(v&0xffff)))errors.Add(KeyField.Format(v));
            }
            for(int i=0;i<cfg.CustomProfiles.Count;i++){int v=cfg.CustomProfiles[i].Key;if(v!=0&&!RegisterHotKey(Handle,CustomKeyBase+i,(uint)(v>>16)|0x4000,(uint)(v&0xffff)))errors.Add(KeyField.Format(v));}
            return errors.Count==0?null:"Хоткей занят: "+String.Join("; ",errors)+". Закройте другие программы или измените сочетания.";
        }
        void Unbind(){if(IsHandleCreated){for(int i=101;i<=108;i++)UnregisterHotKey(Handle,i);for(int i=0;i<CustomLimit;i++)UnregisterHotKey(Handle,CustomKeyBase+i);}}
        void PauseOrdinaryHotkeys(){Unbind();}
        void ResumeOrdinaryHotkeys(){
            if(!IsHandleCreated||fields.Any(f=>f.Focused))return;
            var error=BindHotkeys(cfg.Keys);if(error!=null)Report(error,true);
        }
        void MakeTray(){
            tray=new NotifyIcon{Icon=Icon,Text="GameSwitch",Visible=true};
            var menu=new ContextMenuStrip{BackColor=Theme.Panel,ForeColor=Theme.Ink};
            menu.Renderer=new DarkRenderer();menu.Items.Add("Открыть",null,(s,e)=>ShowWindow());menu.Items.Add("Быстрое меню",null,(s,e)=>ShowQuickMenu());menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Быстрое переключение",null,(s,e)=>SmartSwitch());menu.Items.Add("ПК",null,(s,e)=>RunMode(0,false));menu.Items.Add("ТВ + наушники",null,(s,e)=>RunMode(1,false));
            menu.Items.Add("ТВ + динамики",null,(s,e)=>RunMode(2,false));var trayCombined=menu.Items.Add("ПК + ТВ",null,(s,e)=>RunMode(3,false));menu.Opening+=(s,e)=>trayCombined.Visible=cfg.ExtraModes;menu.Items.Add("Сменить звук",null,(s,e)=>ToggleAudio());
            menu.Items.Add(new ToolStripSeparator());menu.Items.Add("Выход",null,(s,e)=>{if(!busy){exit=true;Close();}});
            menu.Items.Insert(menu.Items.Count-2,new ToolStripMenuItem("Обновления",null,(s,e)=>{ShowWindow();ShowPage(true);CheckUpdates(true);}));
            tray.BalloonTipClicked+=(s,e)=>{if(availableUpdate!=null){ShowWindow();ShowPage(true);CheckUpdates(true);}};
            tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>ShowWindow();
        }
        void ShowWindow(){if(IsDisposed)return;Show();WindowState=FormWindowState.Normal;Activate();UpdateUpdateUi();}
        void CreateLayout(){
            var shell=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,BackColor=Theme.Bg,Margin=new Padding(0)};
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute,40));shell.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            var root=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(17,0,17,9),Margin=new Padding(0),ColumnCount=1,RowCount=4,BackColor=Theme.Bg};
            root.RowStyles.Add(new RowStyle(SizeType.Absolute,83));root.RowStyles.Add(new RowStyle(SizeType.Absolute,46));
            root.RowStyles.Add(new RowStyle(SizeType.Percent,100));root.RowStyles.Add(new RowStyle(SizeType.Absolute,56));
            Controls.Add(shell);shell.Controls.Add(AddTitleBar(),0,0);shell.Controls.Add(root,0,1);
            var header=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.LeftToRight,WrapContents=false,Margin=new Padding(0),Padding=new Padding(0,9,0,0)};
            var brand=new PictureBox{Image=Icon.ToBitmap(),SizeMode=PictureBoxSizeMode.Zoom,Width=58,Height=58,Margin=new Padding(0,0,14,0)};header.Controls.Add(brand);
            var brandText=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,Width=440,Height=68,Margin=new Padding(0)};
            brandText.Controls.Add(Theme.Label(VersionInfo.IsDev?"GameSwitch  /  DEV":"GameSwitch",25,true));brandText.Controls.Add(Theme.Label("Играй там, где удобно",10,false,Theme.Sub));header.Controls.Add(brandText);root.Controls.Add(header,0,0);
            homeNav=Theme.Button("Режимы",true);settingsNav=Theme.Button("Настройки");changesNav=Theme.Button("Что нового");
            homeNav.Click+=(s,e)=>ShowPage(false);settingsNav.Click+=(s,e)=>ShowPage(true);changesNav.Click+=(s,e)=>ShowChanges();
            navigation=new NavigationStrip(homeNav,settingsNav,changesNav,()=>CheckUpdates(true));root.Controls.Add(navigation,0,1);
            pageHost=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0)};root.Controls.Add(pageHost,0,2);
            BuildHome(); BuildSettings(); ShowPage(false);
            var foot=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Padding=new Padding(0,4,0,0),Margin=new Padding(0)};
            foot.RowStyles.Add(new RowStyle(SizeType.Percent,50));foot.RowStyles.Add(new RowStyle(SizeType.Percent,50));
            status=Theme.Label(lastStatus,9,false,Theme.Sub);status.AutoEllipsis=true;status.AutoSize=false;status.Dock=DockStyle.Fill;status.Margin=new Padding(0);status.TextAlign=ContentAlignment.MiddleLeft;
            emergencyHint=Theme.Label("Аварийный возврат: "+KeyField.Format(cfg.Keys[5])+"  ·  v"+VersionInfo.Display,9,false,Theme.Sub);emergencyHint.AutoSize=false;emergencyHint.AutoEllipsis=true;emergencyHint.Dock=DockStyle.Fill;emergencyHint.Margin=new Padding(0);emergencyHint.TextAlign=ContentAlignment.MiddleLeft;
            foot.Controls.Add(status,0,0);foot.Controls.Add(emergencyHint,0,1);
            root.Controls.Add(foot,0,3);UpdateUpdateUi();
        }
        Button rebindScreensButton;TableLayoutPanel modeGrid;Control[] modeHolders;FlowLayoutPanel optionalModes; int modeColumns,modeCount;
        void BuildHome(){
            home=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Bg};
            var table=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=3,Margin=new Padding(0)};
            table.RowStyles.Add(new RowStyle(SizeType.Absolute,69));
            table.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var state=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=new Padding(0)};
            current=Theme.Label("Текущая конфигурация",17,true);sub=Theme.Label("Проверка устройств…",10,false,Theme.Sub);state.Controls.Add(current);sub.AutoSize=false;sub.Height=24;sub.AutoEllipsis=true;state.Controls.Add(sub);state.Resize+=(s,e)=>sub.Width=Math.Max(100,state.ClientSize.Width);
            var stateHeader=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
            stateHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));stateHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,200));
            rebindScreensButton=Theme.Button("Обновить экраны");rebindScreensButton.Dock=DockStyle.Top;rebindScreensButton.Height=36;rebindScreensButton.Margin=new Padding(4,4,4,0);rebindScreensButton.Click+=(s,e)=>RefreshScreens();
            stateHeader.Controls.Add(state,0,0);stateHeader.Controls.Add(rebindScreensButton,1,0);table.Controls.Add(stateHeader,0,0);
            modeGrid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=3,RowCount=1,Margin=new Padding(0)};
            cardTips=new ToolTip{AutoPopDelay=12000,InitialDelay=450,ReshowDelay=150};
            cards=new[]{new ModeCard("Режим ПК","Мониторы и наушники","pc"),new ModeCard("ТВ + наушники","Телевизор и гарнитура","tv"),new ModeCard("ТВ + динамики","Телевизор и HDMI-звук","tv"),new ModeCard("ПК + ТВ","Расширенный рабочий стол","pc"),new ModeCard("Быстрое переключение","ПК ↔ последний ТВ-режим","switch")};
            modeHolders=new Control[4];
            for(int i=0;i<4;i++){int index=i;var holder=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=new Padding(4,0,4,8)};
                holder.RowStyles.Add(new RowStyle(SizeType.Percent,100));holder.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
                cards[i].Margin=new Padding(0);cards[i].Dock=DockStyle.Fill;cards[i].Click+=(o,e)=>RunMode(index,false);holder.Controls.Add(cards[i],0,0);
                var edit=Theme.Button("⚙  Настроить режим");edit.Dock=DockStyle.Fill;edit.Margin=new Padding(0);edit.Click+=(o,e)=>EditProfileAudio(index);holder.Controls.Add(edit,0,1);
                modeHolders[i]=holder;
            }
            table.Controls.Add(modeGrid,0,1);
            optionalModes=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Margin=new Padding(4,0,4,0)};
            table.Controls.Add(optionalModes,0,2);home.Controls.Add(table);pageHost.Controls.Add(home);home.Resize+=(s,e)=>ArrangeModeCards();LayoutModes();
        }
        void ArrangeModeCards(){
            if(modeGrid==null||optionalModes==null||modeHolders==null||modeHolders.Any(x=>x==null))return;
            int count=cfg.ExtraModes?4:3,columns=cfg.ExtraModes?2:3;
            if(columns==modeColumns&&count==modeCount)return;
            modeColumns=columns;modeCount=count;
            modeGrid.SuspendLayout();modeGrid.Controls.Clear();modeGrid.ColumnStyles.Clear();modeGrid.RowStyles.Clear();
            modeGrid.ColumnCount=columns;modeGrid.RowCount=(count+columns-1)/columns;
            for(int i=0;i<columns;i++)modeGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/columns));
            for(int i=0;i<modeGrid.RowCount;i++)modeGrid.RowStyles.Add(new RowStyle(SizeType.Percent,100f/modeGrid.RowCount));
            for(int i=0;i<count;i++)modeGrid.Controls.Add(modeHolders[i],i%columns,i/columns);
            modeGrid.ResumeLayout(true);
        }
        void LayoutModes(){
            if(modeGrid==null)return;
            ArrangeModeCards();
            foreach(Control c in optionalModes.Controls.Cast<Control>().ToArray())c.Dispose();
            if(cfg.ExtraModes)foreach(var profile in cfg.CustomProfiles){var p=profile;var b=Theme.Button(p.Name);b.Width=200;b.Click+=(s,e)=>RunMode(3,false,p);optionalModes.Controls.Add(b);}
            optionalModes.Visible=cfg.ExtraModes&&optionalModes.Controls.Count>0;
        }
        Panel settingsViewport; ScrollTrack settingsScroll; bool resizingSettings;

        FlowLayoutPanel settingsFlow;
        void Section(string title,string description){
            var t=Theme.Label(title,15,true);AddSectionLink(title,t);t.Margin=new Padding(0,12,0,3);settingsFlow.Controls.Add(t);
            var d=Theme.Label(description,9,false,Theme.Sub);d.AutoSize=false;d.Height=36;d.Width=700;settingsFlow.Controls.Add(d);
        }
        FlowLayoutPanel Line(string name,Control control){
            var row=new FlowLayoutPanel{Width=700,Height=46,WrapContents=false,Margin=new Padding(0,0,0,5)};
            var label=Theme.Label(name,10);label.AutoSize=false;label.Width=230;label.Height=36;label.TextAlign=ContentAlignment.MiddleLeft;label.Margin=new Padding(0);
            control.Margin=new Padding(0,Math.Max(0,(36-control.Height)/2),0,0);row.Controls.Add(label);row.Controls.Add(control);settingsTips.SetToolTip(label,HelpFor(name));settingsTips.SetToolTip(control,HelpFor(name));settingsFlow.Controls.Add(row);return row;
        }
        DarkCombo AudioCombo(){return new DarkCombo{BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=Theme.Font(10),Width=435,DropDownWidth=600};}
        CheckBox Check(string text,bool value){return new ToggleCheck(text,value);}
        void BuildSettings(){
            settings=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Bg};
            settingsScroll=new ScrollTrack();settingsViewport=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Bg};
            settingsFlow=new FlowLayoutPanel{Location=new Point(0,0),AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(0,0,12,8)};
            settingsViewport.Controls.Add(settingsFlow);AddSettingsNav();pageHost.Controls.Add(settings);
            settingsViewport.Resize+=(s,e)=>ResizeSettings();settingsFlow.SizeChanged+=(s,e)=>UpdateScrollRange();
            settingsScroll.Scrolled+=v=>settingsFlow.Top=-v;
            settingsViewport.MouseWheel+=(s,e)=>ScrollWheel(e);settingsFlow.MouseWheel+=(s,e)=>ScrollWheel(e);
            Section("Экраны","Найдём телевизор и мониторы автоматически. Подтвердите выбор или создайте ручные профили.");
            var automatic=Theme.Button("Найти экраны и настроить",true);automatic.Width=330;automatic.Click+=(s,e)=>QuickSetup();settingsFlow.Controls.Add(automatic);
            extraModesCheck=Check("Показывать дополнительные режимы (ПК + ТВ и свои)",cfg.ExtraModes);settingsFlow.Controls.Add(extraModesCheck);extraModesCheck.CheckedChanged+=(s,e)=>{cfg.ExtraModes=extraModesCheck.Checked;Store.Save(cfg);LayoutModes();};
            bootPcCheck=Check("Приоритет мониторов при загрузке Windows",cfg.PreferPcAtBoot);settingsFlow.Controls.Add(bootPcCheck);
            settingsTips.SetToolTip(bootPcCheck,"Сохранять режим ПК в Windows, а режимы ТВ применять временно. При автозапуске возвращать проверенные мониторы, если Windows выбрала другую раскладку.");
            bootPcCheck.CheckedChanged+=(s,e)=>{cfg.PreferPcAtBoot=bootPcCheck.Checked;Store.Save(cfg);};
            Section("Ручная настройка","Только если автоматическое определение не подходит.");
            pcInfo=Theme.Label("ПК: не сохранён",10,false,Theme.Sub);settingsFlow.Controls.Add(pcInfo);
            var pcSave=Theme.Button("Запомнить текущие экраны как ПК",true);pcSave.Width=330;pcSave.Click+=(s,e)=>CaptureProfile(false);settingsFlow.Controls.Add(pcSave);
            tvInfo=Theme.Label("ТВ: не сохранён",10,false,Theme.Sub);settingsFlow.Controls.Add(tvInfo);
            var tvSave=Theme.Button("Запомнить текущий экран как ТВ",true);tvSave.Width=330;tvSave.Click+=(s,e)=>CaptureProfile(true);settingsFlow.Controls.Add(tvSave);
            AddDisplaySettings();var openWin=Theme.Button("Открыть настройки дисплеев");openWin.Width=290;openWin.Click+=(s,e)=>Launch("ms-settings:display");settingsFlow.Controls.Add(openWin);
            Section("Звук","Предлагаем подходящие устройства. Неактивные и виртуальные выходы скрыты по умолчанию.");
            headphones=AudioCombo();tvAudio=AudioCombo();Line("Наушники / ПК",headphones);Line("Динамики телевизора",tvAudio);
            Section("Микрофон","Выбирается независимо от воспроизведения. Авто предпочитает микрофон выбранной гарнитуры.");
            microphones=new[]{AudioCombo(),AudioCombo(),AudioCombo(),AudioCombo()};
            Line("ПК",microphones[0]);Line("ТВ + наушники",microphones[1]);Line("ТВ + динамики",microphones[2]);Line("ПК + ТВ",microphones[3]);
            showAudio=Check("Показать все аудиоустройства",false);showAudio.CheckedChanged+=(s,e)=>LoadAudio(false);settingsFlow.Controls.Add(showAudio);
            var reload=Theme.Button("Найти звук заново");reload.Width=230;reload.Click+=(s,e)=>{headphones.SelectedIndex=-1;tvAudio.SelectedIndex=-1;LoadAudio(true,true);};settingsFlow.Controls.Add(reload);
            Section("Клавиатура","Нажмите на поле и зажмите сочетание. Delete — отключить. Аварийный возврат обязателен.");
            fields=new KeyField[8];
            string[] names={"ПК","ТВ + наушники","ТВ + динамики","Смена звука","Быстрое переключение","Аварийный возврат","Быстрое меню","ПК + ТВ"};
            for(int i=0;i<8;i++){fields[i]=new KeyField(cfg.Keys[i]);fields[i].Enter+=(s,e)=>PauseOrdinaryHotkeys();fields[i].Leave+=(s,e)=>BeginInvoke(new Action(ResumeOrdinaryHotkeys));Line(names[i],fields[i]);}
            var minimal=Theme.Button("Оставить основные хоткеи");minimal.Width=300;minimal.Click+=(s,e)=>{for(int j=0;j<8;j++)if(j!=4&&j!=5&&j!=6){fields[j].Value=0;fields[j].Text=KeyField.Format(0);}Report("Нажмите «Сохранить настройки».");};settingsFlow.Controls.Add(minimal);
            Section("Геймпады","Xbox / XInput и PlayStation / HID. Нажмите и удерживайте сочетание; отпустите кнопки перед повтором.");
            padEnabled=Check("Разрешить хоткеи геймпада",cfg.PadEnabled);settingsFlow.Controls.Add(padEnabled);
            padEnabled.CheckedChanged+=(s,e)=>{cfg.PadEnabled=padEnabled.Checked;Store.Save(cfg);if(controllers!=null)controllers.Reset();};
            padStatus=Theme.Label("Подключите геймпад и нажмите любую кнопку.",10,false,Theme.Sub);padStatus.AutoSize=false;padStatus.Width=700;padStatus.Height=28;settingsFlow.Controls.Add(padStatus);
            padHold=new DarkSlider{Minimum=500,Maximum=5000,Step=500,Scale=0.001,Value=cfg.PadHoldMs};
            Line("Время удержания",padHold);
            padHold.ValueChanged+=(s,e)=>{cfg.PadHoldMs=padHold.Value;try{Store.Save(cfg);}catch(Exception ex){Report(ex.Message,true);}if(controllers!=null)controllers.Reset();UpdatePadButtons();};
            padButtons=new Button[8];
            for(int i=0;i<8;i++){int ix=i;var b=Theme.Button(PadCaption(i));b.Width=430;b.Click+=(s,e)=>BeginLearn(ix);padButtons[i]=b;var clear=new ContextMenuStrip();clear.Items.Add("Снять назначение",null,(s,e)=>{cfg.Pads[ix]=null;Store.Save(cfg);padLearn=-1;controllers.Reset();UpdatePadButtons();RefreshState();});b.ContextMenuStrip=clear;Line(names[i],b);}
            var minimalPads=Theme.Button("Оставить основные кнопки");minimalPads.Width=300;minimalPads.Click+=(s,e)=>{for(int j=0;j<8;j++)if(j!=4&&j!=5&&j!=6)cfg.Pads[j]=null;Store.Save(cfg);padLearn=-1;controllers.Reset();UpdatePadButtons();RefreshState();};settingsFlow.Controls.Add(minimalPads);
            var defaultPad=Theme.Button("Стандартное сочетание геймпада");defaultPad.Width=330;defaultPad.Click+=(s,e)=>{if(MessageBox.Show(this,"Оставить только стандартное быстрое переключение (Xbox / PlayStation)? Остальные назначения геймпада будут удалены.","GameSwitch",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;cfg.Pads=new PadBinding[8];cfg.Pads[4]=ControllerInput.DefaultQuickBinding();Store.Save(cfg);padLearn=-1;controllers.Reset();UpdatePadButtons();RefreshState();};settingsFlow.Controls.Add(defaultPad);
            var clearPads=Theme.Button("Очистить назначения геймпада");clearPads.Width=285;clearPads.Click+=(s,e)=>{if(MessageBox.Show(this,"Удалить все хоткеи геймпада?","GameSwitch",MessageBoxButtons.YesNo)==DialogResult.Yes){cfg.Pads=new PadBinding[8];Store.Save(cfg);padLearn=-1;UpdatePadButtons();if(controllers!=null)controllers.Reset();}};settingsFlow.Controls.Add(clearPads);
            Section("Программа","Настройки применяются после сохранения. Игры не закрываются.");
            steam=Check("Запускать Steam Big Picture на ТВ",cfg.Steam);settingsFlow.Controls.Add(steam);focusGameCheck=Check("Выводить новые игры Steam поверх Big Picture на ТВ",cfg.FocusGames);settingsFlow.Controls.Add(focusGameCheck);
            trayCheck=Check("Сворачивать в трей при минимизации",cfg.Tray);settingsFlow.Controls.Add(trayCheck);
            startup=Check("Запускаться вместе с Windows",cfg.Startup);settingsFlow.Controls.Add(startup);
            holidayCheck=Check("Новогоднее оформление (в праздники)",cfg.HolidayEffects);settingsFlow.Controls.Add(holidayCheck);holidayCheck.CheckedChanged+=(s,e)=>{cfg.HolidayEffects=holidayCheck.Checked;if(holiday!=null)holiday.RefreshEnabled();Store.Save(cfg);};
            Section("Расширенные параметры","Задержки и поведение окна.");
            delay=new DarkSlider{Minimum=1,Maximum=15,Step=1,Value=cfg.Delay};
            Line("Задержка запуска Steam",delay);
            startupDelayChoice=new DarkSlider{Minimum=0,Maximum=30,Step=1,Value=cfg.StartupDelay};Line("Задержка автозапуска",startupDelayChoice);
            startupDelayChoice.ValueChanged+=(s,e)=>{cfg.StartupDelay=startupDelayChoice.Value;try{Store.Save(cfg);}catch(Exception ex){Report(ex.Message,true);}};
            AddCloseSetting();AddToastSettings();
            updateCheck=Check("Автоматически проверять обновления",cfg.AutoUpdate);settingsFlow.Controls.Add(updateCheck);updateCheck.CheckedChanged+=(s,e)=>{try{cfg.AutoUpdate=updateCheck.Checked;Store.Save(cfg);if(cfg.AutoUpdate)nextUpdate=DateTime.UtcNow;}catch(Exception ex){Report(ex.Message,true);}};
            var save=Theme.Button("Сохранить настройки",true);save.Width=260;save.Click+=(s,e)=>SaveSettings();/* save button pinned below settings */ AddSaveBar(save);
            Section(VersionInfo.IsDev?"Обновления DEV":"Обновления","Новый EXE загружается из GitHub Releases после проверки SHA-256. Установка только с подтверждения.");
            updateInfo=Theme.Label("Установлена версия "+VersionInfo.Display,10,false,Theme.Sub);settingsFlow.Controls.Add(updateInfo);lastUpdateLabel=Theme.Label("",9,false,Theme.Sub);settingsFlow.Controls.Add(lastUpdateLabel);
            updateButton=Theme.Button("Проверить обновления");updateButton.Width=270;updateButton.Click+=(s,e)=>CheckUpdates(true);settingsFlow.Controls.Add(updateButton);
            var log=Theme.Button("Открыть папку настроек и логов");log.Width=300;log.Click+=(s,e)=>{Directory.CreateDirectory(Store.Root);Launch(Store.Root);};settingsFlow.Controls.Add(log);
            AddProfileTools();LoadAudio(false);UpdateProfileLabels();FinalizeSettingsPages();ResizeSettings();
        }
        void ScrollWheel(MouseEventArgs e){settingsScroll.SetValue(settingsScroll.Value-e.Delta/120*72);if(e is HandledMouseEventArgs)((HandledMouseEventArgs)e).Handled=true;}
        void BindScrollEvents(Control parent){
            foreach(Control c in parent.Controls){
                if(!(c is DarkCombo)&&!(c is DarkSlider))c.MouseWheel+=(s,e)=>ScrollWheel(e);
                if(c.TabStop)c.Enter+=(s,e)=>{if(!settings.Visible)return;var pt=settingsFlow.PointToClient(c.PointToScreen(Point.Empty));if(pt.Y<settingsScroll.Value)settingsScroll.SetValue(pt.Y-8);else if(pt.Y+c.Height>settingsScroll.Value+settingsViewport.Height)settingsScroll.SetValue(pt.Y+c.Height-settingsViewport.Height+8);};
                BindScrollEvents(c);
            }
        }
        void UpdateScrollRange(){if(settingsScroll==null||settingsViewport==null||settingsFlow==null)return;settingsScroll.SetRange(settingsFlow.Height,settingsViewport.Height);settingsFlow.Top=-settingsScroll.Value;}
        void ResizeSettings(){
            if(resizingSettings||settingsFlow==null||settingsViewport==null)return;
            resizingSettings=true;
            try{
                int width=Math.Max(100,settingsViewport.ClientSize.Width-12);
                settingsFlow.SuspendLayout();
                try{
                    settingsFlow.MaximumSize=new Size(width+12,0);settingsFlow.Width=width+12;
                    foreach(Control c in settingsFlow.Controls){
                        var row=c as FlowLayoutPanel;
                        if(row!=null&&row.Controls.Count==2){
                            var caption=row.Controls[0];var input=row.Controls[1];
                            bool narrow=width<470;
                            row.Width=width;row.FlowDirection=narrow?FlowDirection.TopDown:FlowDirection.LeftToRight;
                            caption.Width=narrow?width:Math.Min(260,width/2);caption.Height=narrow?Math.Max(23,TextRenderer.MeasureText(caption.Text,caption.Font,new Size(width,0),TextFormatFlags.WordBreak).Height+4):36;
                            input.Width=narrow?width:Math.Max(80,Math.Min(610,width-caption.Width-10));
                            input.Margin=new Padding(0,narrow?0:Math.Max(0,(36-input.Height)/2),0,0);
                            row.Height=narrow?caption.Height+input.Height+5:Math.Max(46,input.Height+8);
                        }
                        var l=c as Label;
                        if(l!=null){l.MaximumSize=new Size(width,0);if(!l.AutoSize){l.Width=width;l.Height=Math.Max(26,TextRenderer.MeasureText(l.Text,l.Font,new Size(width,0),TextFormatFlags.WordBreak).Height+8);}}
                        if(c is ToggleCheck)c.Width=width;
                        else if(c is Button){if(c.Tag==null)c.Tag=c.Width;if(c.Tag is int)c.Width=Math.Min(width,(int)c.Tag);}
                        if(row==null)c.Margin=new Padding(0,c.Margin.Top,0,Math.Max(5,c.Margin.Bottom));
                    }
                }finally{settingsFlow.ResumeLayout(true);}
            }finally{resizingSettings=false;UpdateScrollRange();}
        }

        void ShowPage(bool showSettings){
            if(changesPage!=null)changesPage.Visible=false;if(changesNav!=null){changesNav.BackColor=Theme.Panel;changesNav.ForeColor=Theme.Ink;}
            if(showSettings){settings.BringToFront();settings.Visible=true;home.Visible=false;LayoutSideNav();ResizeSettings();UpdateProfileLabels();}
            else{padLearn=-1;home.BringToFront();home.Visible=true;settings.Visible=false;UpdatePadButtons();}
            homeNav.BackColor=showSettings?Theme.Panel:Theme.Accent;homeNav.ForeColor=showSettings?Theme.Ink:Theme.Bg;
            settingsNav.BackColor=showSettings?Theme.Accent:Theme.Panel;settingsNav.ForeColor=showSettings?Theme.Bg:Theme.Ink;
            UpdateUpdateUi();if(!showSettings)LayoutModes();if(status!=null&&!busy)RefreshState();
        }
        static string Selected(DarkCombo c){var d=c.SelectedItem as AudioDevice;return d==null?null:d.Id;}
        static void FillAudio(DarkCombo c,List<AudioDevice> list,string id){
            c.Items.Clear();foreach(var d in list)c.Items.Add(d);
            for(int i=0;i<c.Items.Count;i++)if(((AudioDevice)c.Items[i]).Id==id){c.SelectedIndex=i;return;}
            if(!String.IsNullOrEmpty(id)){c.Items.Add(new AudioDevice {Id=id,Name="Сохранённое устройство (не найдено)",State=0});c.SelectedIndex=c.Items.Count-1;}
        }
        void LoadAudio(bool report,bool guess=false){
            try{
                string hp=guess?null:Selected(headphones)??cfg.Headphones,ta=guess?null:Selected(tvAudio)??cfg.TvAudio;
                var list=Audio.List();string currentAudio=null;try{currentAudio=Audio.Default().Id;}catch{}
                AudioHints.Fill(headphones,list,"hp",cfg.TvName,hp,currentAudio,showAudio!=null&&showAudio.Checked);
                AudioHints.Fill(tvAudio,list,"tv",cfg.TvName,ta,currentAudio,showAudio!=null&&showAudio.Checked);
                var sources=Audio.List(1);string defaultMic=null;try{defaultMic=Audio.Default(1).Id;}catch{}
                var headset=headphones.SelectedItem as AudioDevice;var suggested=AudioHints.GuessMic(sources,headset,defaultMic);
                if(microphones!=null)for(int i=0;i<4;i++){string selected=Selected(microphones[i])??cfg.Microphones[i];AudioHints.FillMic(microphones[i],sources,selected,suggested,showAudio!=null&&showAudio.Checked);}
                if(report)Report("Звук и микрофоны найдены. Проверьте устройства и сохраните настройки.");
            }catch(Exception ex){Store.Log("Audio list: "+ex.Message);if(report)Report(ex.Message,true);}
        }
        async void RefreshScreens(){
            if(busy||testingController)return;
            busy=true;padLearn=-1;if(controllers!=null)controllers.Reset();UpdatePadButtons();UpdateButtons();
            rebindScreensButton.Text="Поиск экранов…";
            Report("Повторный поиск экранов Windows…");
            try{
                var screens=await Task.Run(()=>Discovery.Detect());
                if(IsDisposed)return;
                // Exactly the same identity-based reconciliation used at startup.
                // Never create a new profile, guess a new role or apply a display mode here.
                RefreshBindings(screens);
                nextScreenScan=DateTime.UtcNow.AddSeconds(9);
                RefreshState(screens);
                UpdateProfileLabels();
                string pcState=pc==null?"не настроен":ProfileAvailable(pc,screens)?"найден":"недоступен";
                string tvState=tv==null?"не настроен":ProfileAvailable(tv,screens)?"найден":"недоступен";
                Report("Экраны обновлены: найдено "+screens.Count+". ПК: "+pcState+" · ТВ: "+tvState+". Привязки сохранены.");
            }catch(Exception ex){if(!IsDisposed)Report("Не удалось обновить экраны: "+ex.Message,true);}
            finally{
                if(!IsDisposed){
                    busy=false;rebindScreensButton.Text="Обновить экраны";UpdateButtons();
                    if(emergencyQueued){emergencyQueued=false;RunMode(0,true);}
                }
            }
        }
        void QuickSetup(){
            if(busy)return;
            busy=true;UpdateButtons();if(controllers!=null)controllers.Reset();
            try{
                var screens=Discovery.Detect();RefreshBindings(screens);
                if(screens.Count<2){Report("Нужно минимум два обнаруженных экрана. Включите ТВ и проверьте кабель.",true);ShowPage(true);return;}
                var audio=new List<AudioDevice>();string currentAudio=null;try{audio=Audio.List();currentAudio=Audio.Default().Id;}catch{}
                using(var dialog=new SetupDialog(screens,audio,cfg,currentAudio)){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    var now=Displays.Capture();
                    var newPc=Discovery.Profile(dialog.Monitors,now);var newTv=Discovery.Profile(new List<ScreenTarget>{dialog.Tv},now);
                    // Preserve already tested configurations if the same physical screens were selected.
                    if(pc!=null&&pc.Modes.Length>0&&pc.SameTargets(newPc)&&ProfileAvailable(pc,screens))newPc=pc;
                    if(tv!=null&&tv.Modes.Length>0&&tv.SameTargets(newTv)&&ProfileAvailable(tv,screens))newTv=tv;
                    newPc.Save(Store.Pc);newTv.Save(Store.Tv);
                    cfg.PcTrusted=Object.ReferenceEquals(newPc,pc)&&cfg.PcTrusted;
                    cfg.TvTrusted=Object.ReferenceEquals(newTv,tv)&&cfg.TvTrusted;
                    pc=newPc;tv=newTv;cfg.TvName=dialog.Tv.Name;cfg.TvIdentity=Discovery.IdentityMap(new[]{dialog.Tv}).Values.FirstOrDefault();InvalidateCombinedIfNeeded();
                    cfg.Headphones=dialog.Headphones;cfg.TvAudio=dialog.TvAudio;Store.Save(cfg);
                    headphones.SelectedIndex=-1;tvAudio.SelectedIndex=-1;LoadAudio(false);UpdateProfileLabels();ShowPage(false);
                    Report("Готово! Выберите режим. Первое переключение нужно подтвердить.");
                }
            }catch(Exception ex){Report("Автонастройка: "+ex.Message,true);ShowPage(true);}
            finally{busy=false;RefreshState();if(emergencyQueued){emergencyQueued=false;RunMode(0,true);}}
        }
        string PadCaption(int i){return cfg.Pads!=null&&cfg.Pads[i]!=null?ControllerInput.Caption(cfg.Pads[i]):"Назначить кнопку / сочетание";}
        void UpdatePadButtons(){if(padButtons==null)return;for(int i=0;i<padButtons.Length;i++)if(padButtons[i]!=null)padButtons[i].Text=i==padLearn?"Удерживайте "+(cfg.PadHoldMs/1000.0).ToString("0.#")+" с…":PadCaption(i);}
        void BeginLearn(int i){
            if(controllers==null||busy)return;
            if(padLearn==i){padLearn=-1;UpdatePadButtons();controllers.Reset();return;}
            padLearn=i;learnUntil=DateTime.UtcNow.AddSeconds(15);controllers.Reset();UpdatePadButtons();Report("Удерживайте нужные кнопки геймпада одновременно; нажмите поле снова для отмены.");
        }
        void PollPads(){
            if(controllers==null||IsDisposed)return;
            try{
                controllers.Poll();if(testingController)return;
                if(padStatus!=null&&settings.Visible)padStatus.Text=String.IsNullOrEmpty(controllers.LiveButtons)?(padLearn>=0?"Ожидаем комбинацию…":controllers.Status):controllers.LiveButtons;
                if(padLearn>=0){
                    if(DateTime.UtcNow>learnUntil){padLearn=-1;UpdatePadButtons();Report("Назначение отменено.");return;}
                    var bind=controllers.Learn(cfg.PadHoldMs);if(bind==null)return;
                    int i=padLearn;padLearn=-1;
                    if(cfg.Pads.Where((p,j)=>j!=i&&ControllerInput.Matches(p,bind.Device,bind.Buttons)).Any()){Report("Это сочетание уже назначено другому действию.",true);}
                    else{cfg.Pads[i]=bind;Store.Save(cfg);Report("Назначено: "+bind.Label);}
                    controllers.Reset();UpdatePadButtons();RefreshState();return;
                }
                if(!cfg.PadEnabled){controllers.Reset();return;}
                if(busy){var safe=new PadBinding[8];safe[5]=cfg.Pads[5];if(controllers.Action(safe,cfg.PadHoldMs)==5)Emergency();return;}
                if(quickMenu!=null&&!quickMenu.IsDisposed){var safe=new PadBinding[8];safe[5]=cfg.Pads[5];if(controllers.Action(safe,cfg.PadHoldMs)==5){Emergency();return;}int nav=controllers.MenuAction();if(nav!=0)quickMenu.Navigate(nav);return;}
                if(fields.Any(f=>f.Focused)){controllers.Reset();return;}
                int action=controllers.Action(cfg.Pads,cfg.PadHoldMs);
                if(action>=0){DispatchPadAction(action);return;}
                var remap=controllers.TakeRemap(cfg.Remaps,cfg.Pads,cfg.PadHoldMs);
                if(remap!=null){Store.Log("DEV controller mapping: "+remap);if(remap.Action>=0)DispatchPadAction(remap.Action);else try{PadRemap.SendKey(remap.Key);}catch(Exception ex){Report(ex.Message,true);}}
            }catch(Exception ex){Store.Log("Controller poll: "+ex.Message);}
        }
        void DispatchPadAction(int action){
            if(VersionInfo.IsDev)Store.Log("Hotkey gamepad action #"+action);
            controllers.Reset();if(action<3)RunMode(action,false);else if(action==3)ToggleAudio();else if(action==4)SmartSwitch();else if(action==5)Emergency();else if(action==6)ShowQuickMenu();else if(action==7)RunMode(3,false);
        }
        void SmartSwitch(){
            if(busy)return;
            try{if(pc==null||tv==null){QuickSetup();return;}RefreshBindings(Discovery.Detect());var now=Displays.Capture();RunMode(now.SameTargets(tv)?0:cfg.LastTvMode,false);}
            catch(Exception ex){Report(ex.Message,true);}
        }
        void UpdateProfileLabels(){
            pcInfo.Text=pc==null?"ПК: не сохранён":"ПК: "+pc.Count+" диспл. · "+(cfg.PcTrusted?"проверен":"ожидает проверки");
            tvInfo.Text=tv==null?"ТВ: не сохранён":"ТВ: "+tv.Count+" диспл. · "+(cfg.TvTrusted?"проверен":"ожидает проверки");UpdateCombinedLabel();
        }
        void CaptureProfile(bool television){
            if(busy)return;
            try{
                var screens=Discovery.Detect();RefreshBindings(screens);var snapshot=Displays.Capture();
                var known=Discovery.KnownTv(cfg,screens);
                var tvCandidates=screens.Where(x=>snapshot.Targets.Contains(x.Id)&&(x==known||x.Score>=40||(tv!=null&&tv.Targets.Contains(x.Id)))).ToList();
                if(!television&&tvCandidates.Count>0&&MessageBox.Show(this,"В текущем наборе экранов есть телевизор или похожий на него дисплей:\n"+String.Join("\n",tvCandidates.Select(x=>x.Name))+"\n\nWindows может видеть ТВ даже в режиме ожидания. Сохранить его в ПК-профиль? Для расширенного рабочего стола лучше использовать ПК + ТВ.","Проверьте состав ПК",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                if(television&&snapshot.Count!=1)throw new InvalidOperationException("Для ТВ-профиля оставьте только телевизор и отключите мониторы в Windows.");
                if(snapshot.SharesTarget(television?pc:tv))throw new InvalidOperationException("Профили используют один и тот же дисплей. ПК должен содержать только мониторы, ТВ — только телевизор.");
                if(MessageBox.Show(this,"Сохранить текущие активные дисплеи ("+snapshot.Count+") как "+(television?"ТВ":"ПК")+"?\n"+ScreenDetails(snapshot,screens),"Профиль GameSwitch",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
                Discovery.Remember(snapshot,screens);snapshot.Save(television?Store.Tv:Store.Pc);
                if(television){tv=snapshot;cfg.TvTrusted=false;var picked=screens.FirstOrDefault(x=>snapshot.Targets.Contains(x.Id));if(picked!=null){cfg.TvName=picked.Name;cfg.TvIdentity=Discovery.IdentityMap(new[]{picked}).Values.FirstOrDefault();}}else{pc=snapshot;cfg.PcTrusted=false;}InvalidateCombinedIfNeeded();
                Store.Save(cfg);UpdateProfileLabels();Report("Профиль сохранён. При первом переключении будет проверка изображения.");RefreshState();
            }catch(Exception ex){Report(ex.Message,true);}
        }
        void SaveSettings(){
            if(busy)return;
            int[] proposed=fields.Select(f=>f.Value).ToArray();
            if(proposed[5]==0){Report("Назначьте аварийный возврат.",true);return;}
            if(proposed.Where(k=>k!=0).Distinct().Count()!=proposed.Count(k=>k!=0)||cfg.CustomProfiles.Any(p=>p.Key!=0&&proposed.Contains(p.Key))){Report("Хоткеи должны отличаться.",true);return;}
            string hp=Selected(headphones),ta=Selected(tvAudio);
            if(hp!=null&&hp==ta){Report("Выберите два разных аудиоустройства.",true);return;}
            var error=BindHotkeys(proposed);
            if(!String.IsNullOrEmpty(error)){BindHotkeys(cfg.Keys);Report(error,true);return;}
            try{
                RepairStartup(startup.Checked);
                cfg.Keys=proposed;cfg.Headphones=hp;cfg.TvAudio=ta;cfg.Microphones=microphones.Select(x=>Selected(x)??"auto").ToArray();cfg.PadEnabled=padEnabled.Checked;cfg.Startup=startup.Checked;cfg.AutoUpdate=updateCheck.Checked;cfg.Tray=trayCheck.Checked;cfg.Steam=steam.Checked;cfg.Delay=(int)delay.Value;
                cfg.CloseAction=closeChoice.SelectedIndex;ReadDev4Settings();Store.Save(cfg);emergencyHint.Text="Аварийный возврат: "+KeyField.Format(cfg.Keys[5])+"  ·  v"+VersionInfo.Display;hotkeysReady=true;Report("Настройки сохранены.");RefreshState();
            }catch(Exception ex){Report(ex.Message,true);}
        }
        static void RepairStartup(bool enabled){
            using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
                string name=VersionInfo.IsDev?"GameSwitch-dev":"GameSwitch";
                if(enabled)key.SetValue(name,"\""+Updates.RunningExe()+"\" --startup");else key.DeleteValue(name,false);
                if(VersionInfo.IsDev){string old=key.GetValue("GameSwitch") as string;
                    if(old!=null&&old.StartsWith("\""+Application.ExecutablePath+"\"",StringComparison.OrdinalIgnoreCase))key.DeleteValue("GameSwitch",false);}
            }
        }
        void UpdateUpdateUi(){
            if(lastUpdateLabel!=null){DateTime t;lastUpdateLabel.Text="Последняя проверка: "+(DateTime.TryParse(cfg.LastUpdateCheckUtc,null,System.Globalization.DateTimeStyles.RoundtripKind,out t)?t.ToLocalTime().ToString("dd.MM.yyyy HH:mm"):"ещё не была")+"  ·  "+(cfg.LastUpdateResult??"");}
            UpdateNavigationNotice();
        }
        void UpdateNavigationNotice(){
            if(navigation==null)return;
            // Keep the action on the top row even when switching tabs or resizing.
            navigation.SetNotice(availableUpdate==null?null:availableUpdate.Tag.TrimStart('v'),availableUpdate!=null,!checkingUpdate&&!busy);
        }
        async void CheckUpdates(bool manual){
            if(busy||testingController||checkingUpdate||IsDisposed){if(manual)Report("Дождитесь завершения текущего действия.");return;}
            bool ownsBusy=false;checkingUpdate=true;nextUpdate=DateTime.UtcNow.AddHours(1);updateButton.Enabled=false;UpdateUpdateUi();updateInfo.Text="Проверяем GitHub…";
            try{
                var found=await Task.Run(()=>Updates.Check());
                if(IsDisposed)return;
                availableUpdate=found;cfg.LastUpdateCheckUtc=DateTime.UtcNow.ToString("o");cfg.LastUpdateResult=found==null?"Актуальная версия":"Доступно "+found.Tag.TrimStart('v');Store.Save(cfg);UpdateUpdateUi();
                if(availableUpdate==null){updateButton.Text="Проверить обновления";updateInfo.Text="Установлена актуальная доступная версия "+VersionInfo.Display; if(manual)Report("Нового проверяемого релиза нет.");return;}
                updateInfo.Text="Доступно обновление "+availableUpdate.Tag.TrimStart('v');
                updateButton.Text="Установить "+availableUpdate.Tag.TrimStart('v');
                if(!manual){if(cfg.LastNotifiedTag!=availableUpdate.Tag){cfg.LastNotifiedTag=availableUpdate.Tag;Store.Save(cfg);tray.ShowBalloonTip(5000,"GameSwitch","Доступна версия "+availableUpdate.Tag.TrimStart('v')+". Нажмите «Обновить».",ToolTipIcon.Info);}return;}
                if(busy){Report("Обновление найдено. Завершите переключение дисплеев.");return;}
                if(MessageBox.Show(this,"Загрузить GameSwitch "+availableUpdate.Tag.TrimStart('v')+" с GitHub и перезапустить только GameSwitch? Настройки и игры сохранятся.","GameSwitch — обновление",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                if(busy){Report("Дождитесь завершения переключения дисплеев.");return;}
                ownsBusy=true;busy=true;UpdateButtons();updateInfo.Text="Загрузка и проверка SHA-256…";
                string target=Updates.RunningExe();string stage=await Task.Run(()=>Updates.Prepare(availableUpdate,target));
                if(IsDisposed)return;
                if(emergencyQueued)throw new OperationCanceledException("Обновление отложено для аварийного возврата.");
                Updates.StartApply(stage,availableUpdate,!Visible,target);
                busy=false;exit=true;Close();
            }catch(Exception ex){if(!IsDisposed){if(!ownsBusy){cfg.LastUpdateCheckUtc=DateTime.UtcNow.ToString("o");cfg.LastUpdateResult="Ошибка проверки";try{Store.Save(cfg);}catch{}}updateInfo.Text=ownsBusy?"Обновление не установлено":"Не удалось проверить обновления";Report(ex.Message,manual);}}
            finally{
                if(!IsDisposed){checkingUpdate=false;if(ownsBusy)busy=false;updateButton.Enabled=true;UpdateUpdateUi();UpdateButtons();if(ownsBusy&&emergencyQueued){emergencyQueued=false;RunMode(0,true);}}
            }
        }
        void Report(string message,bool error=false){
            lastStatus=message;Store.Log((error?"ERROR ":"")+message);
            if(status!=null){status.Text=message;status.ForeColor=error?Theme.Warn:Theme.Sub;}
            if(error&&tray!=null)tray.ShowBalloonTip(4500,"GameSwitch",message,ToolTipIcon.Warning);
        }
        static string DeviceName(List<AudioDevice> list,string id){
            if(String.IsNullOrEmpty(id))return "будет найден автоматически";
            var a=list.FirstOrDefault(x=>x.Id==id);return a==null?"устройство не найдено":a.Name+(a.State==1?"":" (недоступно)");
        }
        static string ScreenDetails(DisplayProfile profile, List<ScreenTarget> screens){
            if(profile==null)return "Экраны: ещё не настроены";
            var names=new List<string>();
            for(int i=0;i<profile.Count;i++){
                int off=i*DisplayProfile.PathSize;string id=BitConverter.ToString(profile.Paths,off+20,12);
                var screen=screens.FirstOrDefault(x=>x.Id==id);string name=screen==null?"Экран недоступен":screen.Name;DisplayIdentity remembered;if(screen==null&&profile.Identities!=null&&profile.Identities.TryGetValue(id,out remembered))name=remembered.Name+" (ожидание)";
                uint index=BitConverter.ToUInt32(profile.Paths,off+12);
                if(index<(uint)(profile.Modes.Length/DisplayProfile.ModeSize)){
                    int m=(int)index*DisplayProfile.ModeSize;
                    if(BitConverter.ToUInt32(profile.Modes,m)==1){
                        uint w=BitConverter.ToUInt32(profile.Modes,m+16),h=BitConverter.ToUInt32(profile.Modes,m+20);
                        if(w>0&&h>0)name+=" "+w+"×"+h;
                    }
                }
                uint num=BitConverter.ToUInt32(profile.Paths,off+48),den=BitConverter.ToUInt32(profile.Paths,off+52);
                if(num>0&&den>0)name+=" · "+Math.Round((double)num/den,1)+" Гц";
                names.Add(name);
            }
            return String.Join(" / ",names.ToArray());
        }
        DateTime nextScreenScan=DateTime.MinValue;
        bool ProfileAvailable(DisplayProfile p,List<ScreenTarget> screens){
            try{Dictionary<string,string> ids;return p!=null&&Object.ReferenceEquals(Discovery.Rebind(p,screens,out ids),p);}catch{return false;}
        }
        bool RefreshBinding(ref DisplayProfile profile,string file,List<ScreenTarget> screens,ref string primary){
            if(profile==null)return false;
            Dictionary<string,string> ids;var rebound=Discovery.Rebind(profile,screens,out ids);
            if(rebound==null)return false;
            bool upgraded=Discovery.Remember(rebound,screens);
            if(Object.ReferenceEquals(profile,rebound)){if(upgraded)rebound.Save(file);return false;}
            Displays.ValidateProfile(rebound);
            rebound.Save(file);profile=rebound;
            string mapped;if(primary!=null&&ids.TryGetValue(primary,out mapped))primary=mapped;
            Store.Log("Display profile re-linked: "+System.IO.Path.GetFileName(file));
            return true;
        }
        void RefreshBindings(List<ScreenTarget> screens){
            if(screens.Count==0)return;
            bool changed=false;string unused=null,main=cfg.CombinedPrimary;
            try{if(RefreshBinding(ref pc,Store.Pc,screens,ref unused)){cfg.PcTrusted=false;changed=true;}}catch(Exception ex){Store.Log("PC re-link: "+ex.Message);}
            try{if(RefreshBinding(ref tv,Store.Tv,screens,ref unused)){cfg.TvTrusted=false;changed=true;}}catch(Exception ex){Store.Log("TV re-link: "+ex.Message);}
            try{if(RefreshBinding(ref combined,Store.Combined,screens,ref main)){cfg.CombinedTrusted=false;cfg.CombinedPrimary=main;changed=true;}}catch(Exception ex){Store.Log("Combined re-link: "+ex.Message);}
            if(cfg.TvIdentity==null&&tv!=null&&tv.Count==1&&tv.Identities!=null){
                DisplayIdentity identity;if(tv.Identities.TryGetValue(tv.Targets[0],out identity)&&(String.IsNullOrEmpty(cfg.TvName)||String.Equals(cfg.TvName,identity.Name,StringComparison.OrdinalIgnoreCase))){cfg.TvIdentity=identity;cfg.TvName=identity.Name;changed=true;}
            }
            foreach(var custom in cfg.CustomProfiles){
                try{var old=custom.Snapshot();Dictionary<string,string> ids;var next=Discovery.Rebind(old,screens,out ids);
                    if(next==null)continue;bool remembered=Discovery.Remember(next,screens);
                    if(!Object.ReferenceEquals(old,next)){Displays.ValidateProfile(next);string mapped;if(custom.Primary!=null&&ids.TryGetValue(custom.Primary,out mapped))custom.Primary=mapped;custom.Paths=next.Paths;custom.Modes=next.Modes;remembered=true;}
                    if(remembered){custom.Identities=next.Identities;changed=true;}
                }catch(Exception ex){Store.Log("Custom re-link: "+ex.Message);}
            }
            if(changed){Store.Save(cfg);UpdateProfileLabels();}
        }
        void RefreshState(){RefreshState(null);}
        void RefreshState(List<ScreenTarget> scanned){
            if(cards==null)return;
            try{
                var p=Displays.Capture();AudioDevice a=null,mic=null;try{a=Audio.Default();}catch{}try{mic=Audio.Default(1);}catch{}
                var screens=scanned??new List<ScreenTarget>();if(scanned==null)try{screens=Discovery.Detect();RefreshBindings(screens);}catch(Exception ex){Store.Log("Discovery: "+ex.Message);}
                var outputs=new List<AudioDevice>();var inputs=new List<AudioDevice>();try{outputs=Audio.List();inputs=Audio.List(1);}catch{}
                LogInventory(screens,outputs,inputs);
                var headset=outputs.FirstOrDefault(x=>x.Id==cfg.Headphones)??AudioHints.Guess(outputs,"hp",cfg.TvName,a==null?null:a.Id);
                var autoMic=AudioHints.GuessMic(inputs,headset,mic==null?null:mic.Id);
                bool isPc=p.SameTargets(pc)&&ProfileAvailable(pc,screens),isTv=p.SameTargets(tv)&&ProfileAvailable(tv,screens),isCombined=p.SameTargets(combined)&&ProfileAvailable(combined,screens);
                var activeCustom=cfg.CustomProfiles.FirstOrDefault(x=>{try{return p.SameDesktop(x.Snapshot());}catch{return false;}});
                current.Text=activeCustom!=null?activeCustom.Name:isPc?"Рабочий стол":isTv?"Игра на телевизоре":isCombined?"ПК + ТВ":"Текущие дисплеи";
                sub.Text=p.Count+" активных диспл.  •  "+(a==null?"звук недоступен":a.Name)+"  •  "+(mic==null?"микрофон не найден":mic.Name);
                for(int i=0;i<5;i++){
                    var c=cards[i];int index=i==4?4:i==3?7:i;
                    c.Hotkey=KeyField.Format(cfg.Keys[index]);c.PadHotkey=cfg.PadEnabled?ControllerInput.Caption(cfg.Pads[index]):"Хоткеи отключены";
                    if(i==4){
                        c.Ready=ProfileAvailable(pc,screens)&&ProfileAvailable(tv,screens);c.Active=false;
                        int next=isTv?0:cfg.LastTvMode;
                        c.Details="Следующий режим: "+cards[next].Title;
                        c.AudioText="Геймпад: "+(controllers==null?"Поиск…":controllers.Status);
                        c.MicText="Удержание: "+(cfg.PadHoldMs/1000.0).ToString("0.#")+" с";
                    }else{
                        var profile=ProfileFor(i);string outputId=OutputFor(i);
                        bool found=ProfileAvailable(profile,screens);
                        var output=outputs.FirstOrDefault(x=>x.Id==outputId);
                        string choice=cfg.Microphones[i];
                        c.Ready=pc!=null&&tv!=null&&found&&(output==null?String.IsNullOrEmpty(outputId):output.State==1||i==2);
                        c.Active=i==0?isPc:i==3?isCombined:isTv&&cfg.LastTvMode==i;
                        c.Details="Экраны: "+ScreenDetails(c.Active?p:profile,screens);if(i==1||i==2||i==3)if(cfg.TvHz!=0)c.Details+=" · ТВ "+(cfg.TvHz<0?"макс. Гц":cfg.TvHz+" Гц");
                        c.AudioText="Звук: "+DeviceName(outputs,outputId);
                        c.MicText="Микрофон: "+(choice=="keep"?"не менять":choice=="auto"?(autoMic==null?"авто (нет уверенного выбора)":"авто — "+autoMic.Name):DeviceName(inputs,choice));
                        c.StateText=c.Active?"АКТИВЕН":profile==null?"НЕ НАСТРОЕН":!found?"ЭКРАН НЕ НАЙДЕН":c.Ready?"ГОТОВ":"ПРОВЕРИТЬ ЗВУК";
                    }
                    c.AccessibleDescription=c.Details+"; "+c.AudioText+"; "+c.MicText+"; "+c.Hotkey+"; "+c.PadHotkey;
                    string help=String.Join(Environment.NewLine,new[]{c.Details,c.AudioText,c.MicText,"Клавиатура: "+c.Hotkey,"Геймпад: "+c.PadHotkey});
                    if(cardTips.GetToolTip(c)!=help)cardTips.SetToolTip(c,help);
                    c.Invalidate();
                }
            }catch(Exception ex){current.Text="Не удалось прочитать дисплеи";sub.Text=ex.Message;}
            UpdateButtons();
        }
        void UpdateButtons(){if(cards!=null)foreach(var c in cards)c.Enabled=!busy;if(rebindScreensButton!=null)rebindScreensButton.Enabled=!busy;UpdateNavigationNotice();}
        static void Launch(string uri){Process.Start(new ProcessStartInfo(uri){UseShellExecute=true});}
        string TrySteam(bool open){
            try{Launch(open?"steam://open/bigpicture":"steam://close/bigpicture");Store.Log("Steam protocol: "+(open?"open":"close"));return null;}
            catch(Exception ex){return "Steam: "+ex.Message;}
        }
        // Only a known PC layout may be made persistent; never persist TV or a partial inventory.
        async Task PrepareBootLayout(bool startupLaunch){
            if(busy||pc==null)return;
            busy=true;UpdateButtons();DisplayProfile before=null;bool pending=false;Exception failure=null;
            try{
              try{
                var screens=await Task.Run(()=>Discovery.Detect());RefreshBindings(screens);
                if(!ProfileAvailable(pc,screens)||pc.SharesTarget(tv)){Store.Log("Boot PC: unresolved or overlapping profile; skipped.");return;}
                before=await Task.Run(()=>Displays.Capture());
                // Only real Windows autostart may change the display. Manual opening and updates never switch.
                if(startupLaunch&&cfg.PcTrusted&&pc.Modes.Length>0&&!before.SameDesktop(pc)){
                    var target=pc;Report("Восстановление мониторов при входе в Windows…");
                    await Task.Run(()=>Displays.ValidateProfile(target));
                    before.Save(Store.Pending);pending=true;
                    await Task.Run(()=>Displays.Apply(target));
                    var actual=await Task.Run(()=>Displays.Capture());
                    if(!actual.SameDesktop(target))throw new InvalidOperationException("Windows не восстановила сохранённую раскладку ПК.");
                    File.Delete(Store.Pending);pending=false;
                    Report("Мониторы ПК восстановлены при входе в Windows.");
                }
                var pcProfile=pc;var tvProfile=tv;
                var active=await Task.Run(()=>Displays.Capture());
                if(Displays.CanPersistPc(active,pcProfile,tvProfile)){
                    await Task.Run(()=>Displays.SaveActivePc(pcProfile,tvProfile));
                    if(!cfg.PcTrusted)SaveActualProfile(0,active);
                }
              }catch(Exception ex){failure=ex;}
              if(failure!=null){var ex=failure;
                Store.Log("Boot PC: "+ex);
                if(pending&&before!=null)try{await Task.Run(()=>Displays.Apply(before));File.Delete(Store.Pending);}catch(Exception rollback){Store.Log("Boot PC rollback: "+rollback);ShowWindow();}
                Report("Приоритет ПК: "+ex.Message,true);
              }
            }finally{busy=false;UpdateButtons();if(emergencyQueued){emergencyQueued=false;RunMode(0,true);}}
        }
        bool ReadyForSwitch(bool emergency){
            if(busy)return false;
            if(pc==null){Report("Сначала настройте экраны.",true);ShowWindow();if(!emergency)QuickSetup();else ShowPage(true);return false;}
            if(!emergency&&tv==null){Report("Сначала настройте экраны.",true);ShowWindow();QuickSetup();return false;}
            return true;
        }
        async void RunMode(int mode,bool emergency,CustomScreenProfile custom=null){
            if(!ReadyForSwitch(emergency))return;
            try{RefreshBindings(Discovery.Detect());}catch(Exception ex){Report("Не удалось обновить экраны: "+ex.Message,true);return;}
            if(custom==null&&mode==3&&combined==null){ShowWindow();if(!ConfigureCombined())return;}
            busy=true;UpdateButtons();var switchWatch=System.Diagnostics.Stopwatch.StartNew();Store.Log("Mode start: "+mode+" emergency="+emergency+(custom==null?"":" custom="+custom.Name));
            DisplayProfile before=null;string beforeAudio=null;
            bool attempted=false, hasPending=false;
            Exception failure=null;
            try{
              try{
                var target=custom==null?ProfileFor(mode):custom.Snapshot();
                if(!ProfileAvailable(target,Discovery.Detect()))throw new InvalidOperationException("Сохранённые экраны пока не найдены однозначно. Включите нужные дисплеи и повторите. Профиль не удалён.");
                before=await Task.Run(()=>Displays.Capture());try{beforeAudio=Audio.Default().Id;}catch{}
                bool wasTv=before.SameTargets(tv);
                if((mode==1||mode==2)&&!wasTv&&cfg.Steam)CaptureSteamWindow();
                bool same=custom==null&&before.SameDesktop(target)&&!emergency;
                bool television=custom==null&&mode!=0&&tv!=null;
                string tvTarget=television?tv.Targets[0]:null;
                bool preference=television&&(cfg.TvHz!=0||cfg.TvWidth!=0);
                bool needsPreference=preference&&(!same||await Task.Run(()=>DisplayModes.NeedsChange(tvTarget,cfg.TvWidth,cfg.TvHeight,cfg.TvHz)));
                string primary=custom==null?cfg.CombinedPrimary:custom.Primary;
                bool primaryChange=mode==3&&!String.IsNullOrEmpty(primary)&&(!same||!PrimaryMatches(before,primary));
                string displayWarning=null;
                string bootWarning=null;
                if(cfg.PreferPcAtBoot&&mode!=0&&Displays.CanPersistPc(before,pc,tv)){
                    var pcProfile=pc;var tvProfile=tv;
                    try{await Task.Run(()=>Displays.SaveActivePc(pcProfile,tvProfile));}catch(Exception ex){Store.Log("PC persistence before TV: "+ex);bootWarning="Приоритет ПК: "+ex.Message;}
                }
                if(!same||needsPreference||primaryChange){
                    before.Save(Store.Pending);hasPending=true;attempted=true;Report("Переключение дисплеев…");
                    if(!same)await Task.Run(()=>Displays.Apply(target));
                    if(mode==3&&target.Count>1&&!DisplayModes.IsExtended(Displays.Capture()))throw new InvalidOperationException("Windows не создала расширенный рабочий стол.");
                    if(needsPreference)displayWarning=await Task.Run(()=>DisplayModes.Apply(tvTarget,cfg.TvWidth,cfg.TvHeight,cfg.TvHz));
                    if(primaryChange){var active=Displays.Capture();if(!PrimaryMatches(active,primary))await Task.Run(()=>Displays.Apply(DisplayModes.Primary(active,primary)));}
                    if(emergencyQueued&&!emergency)throw new OperationCanceledException("Аварийный возврат");
                    bool test=custom!=null|| (!same&&before.SameTargets(target))|| (mode==0?!cfg.PcTrusted:mode==3?!cfg.CombinedTrusted:!cfg.TvTrusted);
                    if((test||needsPreference||primaryChange)&&!emergency){
                        confirm=new ConfirmDisplay();confirm.StartPosition=FormStartPosition.Manual;var area=Screen.PrimaryScreen.WorkingArea;confirm.Location=new Point(area.Left+(area.Width-confirm.Width)/2,area.Top+(area.Height-confirm.Height)/2);
                        if(confirm.ShowDialog()!=DialogResult.OK){confirm.Dispose();confirm=null;throw new OperationCanceledException("Проверка отменена. Возвращаем дисплеи.");}
                        confirm.Dispose();confirm=null;
                    }
                    if(!emergency){var actual=Displays.Capture();if(custom==null)SaveActualProfile(mode,actual);else{Discovery.Remember(actual,Discovery.Detect());custom.Paths=actual.Paths;custom.Modes=actual.Modes;custom.Identities=actual.Identities;Store.Save(cfg);}}
                }
                if(same&&target.Modes.Length==0)SaveActualProfile(mode,Displays.Capture());
                if(hasPending){File.Delete(Store.Pending);hasPending=false;}
                if(cfg.PreferPcAtBoot&&mode==0&&custom==null){
                    try{var pcProfile=pc;var tvProfile=tv;await Task.Run(()=>Displays.SaveActivePc(pcProfile,tvProfile));if(!cfg.PcTrusted)SaveActualProfile(0,Displays.Capture());}
                    catch(Exception ex){Store.Log("PC persistence: "+ex);bootWarning="Приоритет ПК: "+ex.Message;}
                }
                // Display commit precedes audio: an unavailable sound device never changes displays again.
                Report("Переключение звука…");
                var warnings=new List<string>();if(displayWarning!=null)warnings.Add(displayWarning);if(bootWarning!=null)warnings.Add(bootWarning);
                try{
                    string id=custom==null?OutputFor(mode):custom.Output;
                    if(String.IsNullOrEmpty(id)){
                        var found=await Task.Run(()=>AudioHints.Guess(Audio.List(),mode==2?"tv":"hp",cfg.TvName,beforeAudio));
                        if(found!=null){id=found.Id;if(mode==2)cfg.TvAudio=id;else cfg.Headphones=id;Store.Save(cfg);LoadAudio(false);}
                    }
                    if(id=="keep"){}else if(!String.IsNullOrEmpty(id))await Task.Run(()=>Audio.Set(id));else warnings.Add("Выберите устройство звука в настройках.");
                }catch(Exception audioError){Store.Log(audioError.ToString());warnings.Add("Звук: "+audioError.Message);}
                if(!emergency)try{
                    string choice=custom==null?cfg.Microphones[mode]:custom.Mic;
                    if(choice!="keep"){
                        string inputId=choice;
                        if(choice=="auto"){
                            var selected=await Task.Run(()=>{
                                var outputs=Audio.List();var headset=outputs.FirstOrDefault(x=>x.Id==cfg.Headphones);
                                var inputs=Audio.List(1);string currentMic=null;try{currentMic=Audio.Default(1).Id;}catch{}
                                return AudioHints.GuessMic(inputs,headset,currentMic);
                            });
                            inputId=selected==null?null:selected.Id;
                        }
                        if(!String.IsNullOrEmpty(inputId))await Task.Run(()=>Audio.SetInput(inputId));
                        else warnings.Add("Микрофон: нет уверенного выбора, текущий оставлен.");
                    }
                }catch(Exception micError){Store.Log(micError.ToString());warnings.Add("Микрофон: "+micError.Message);}
                if(custom==null&&cfg.Steam&&!emergency){
                    if((mode==0||mode==3)&&(session||wasTv)){
                        if(Process.GetProcessesByName("steam").Length>0){string err=TrySteam(false);if(err!=null)warnings.Add(err);}
                        session=false;await RestoreSteamWindow();
                    }else if((mode==1||mode==2)&&(!wasTv||!session)){
                        Report("Запуск Steam…");await Task.Delay(cfg.Delay*1000);if(emergencyQueued)throw new OperationCanceledException("Аварийный возврат");string err=TrySteam(true);if(err!=null)warnings.Add(err);else session=true;
                    }
                }
                if(mode==1||mode==2){cfg.LastTvMode=mode;Store.Save(cfg);}
                if(warnings.Count>0)Report("Дисплеи готовы. "+String.Join(" | ",warnings),true);
                else Report((custom==null?cards[mode].Title:custom.Name)+" активирован.");ShowSwitchToast(custom==null?cards[mode].Title:custom.Name,warnings);
            }catch(Exception ex){ failure=ex; }
              if(failure!=null){
                Exception ex=failure;
                Store.Log(ex.ToString());
                if(confirm!=null){confirm.Dispose();confirm=null;}
                if(attempted && hasPending && before!=null){
                    try{
                        Report("Возврат предыдущих дисплеев…");
                        await Task.Run(()=>Displays.Apply(before));
                        File.Delete(Store.Pending);
                        if(!String.IsNullOrEmpty(beforeAudio))try{await Task.Run(()=>Audio.Set(beforeAudio));}catch(Exception ae){Store.Log(ae.Message);}
                        Report("Предыдущая конфигурация восстановлена. "+(ex is OperationCanceledException?"":ex.Message),!(ex is OperationCanceledException));
                    }catch(Exception rollback){Report("Возврат не удался: "+rollback.Message+". Ctrl + Alt + F8 или GameSwitch.exe --restore-pc.",true);}
                }else{Report(ex.Message,true);}
              }
            }finally{
                Store.Log("Mode finish: "+mode+" elapsed="+switchWatch.ElapsedMilliseconds+"ms");busy=false;RefreshState();
                if(emergencyQueued){emergencyQueued=false;RunMode(0,true);}
            }
        }
        async void ToggleAudio(){
            if(busy)return;
            busy=true;UpdateButtons();Report("Поиск доступных устройств звука…");
            List<AudioDevice> available=null;string currentId=null;
            try{
                available=await Task.Run(()=>Audio.List().Where(x=>x.State==1).ToList());
                currentId=await Task.Run(()=>{try{return Audio.Default().Id;}catch{return null;}});
            }catch(Exception ex){Store.Log(ex.ToString());Report("Не удалось получить устройства: "+ex.Message,true);}
            finally{busy=false;UpdateButtons();}
            if(emergencyQueued){emergencyQueued=false;RunMode(0,true);return;}
            if(available==null||available.Count==0){Report("Нет доступных устройств вывода.",true);return;}
            var list=available;var names=list.Select(x=>(x.Id==currentId?"✓  ":"")+x.Name).ToArray();
            if(quickMenu!=null&&!quickMenu.IsDisposed)quickMenu.Close();
            quickMenu=new QuickMenu(names,i=>SelectManualAudio(list[i]),"Вывод звука");
            if(controllers!=null)controllers.ResetMenu();quickMenu.FormClosed+=(s,e)=>{quickMenu=null;if(controllers!=null)controllers.Reset();};quickMenu.Show();quickMenu.Activate();
        }
        async void SelectManualAudio(AudioDevice target){
            if(busy)return;busy=true;UpdateButtons();var watch=System.Diagnostics.Stopwatch.StartNew();
            try{
                Report("Переключение звука: "+target.Name);
                await Task.Run(()=>Audio.SetAvailable(target.Id));
                Report("Звук: "+target.Name);
            }catch(Exception ex){Store.Log(ex.ToString());Report("Звук не изменён: "+ex.Message,true);}
            finally{Store.Log("Manual audio elapsed="+watch.ElapsedMilliseconds+"ms");busy=false;UpdateButtons();if(emergencyQueued){emergencyQueued=false;RunMode(0,true);}}
        }
    }
}



