using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GameSwitch {
    internal sealed class QuickMenu : Form {
        readonly List<Button> buttons=new List<Button>();readonly Action<int> chooseAction;int selected;bool choosing;readonly bool passive;
        protected override bool ShowWithoutActivation {get{return passive;}}
        public QuickMenu(string[] labels,Action<int> action,string heading="Быстрое меню",bool passive=false){
            chooseAction=action;this.passive=passive;
            Text="GameSwitch · Быстрое меню";BackColor=Theme.Bg;ForeColor=Theme.Ink;Font=Theme.Font(12);FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;KeyPreview=true;
            var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(23),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
            flow.Controls.Add(Theme.Label(heading,22,true));flow.Controls.Add(Theme.Label("↑ ↓  Выбор   ·   A / ×  ОК   ·   B / ○  Назад",10,false,Theme.Sub));
            for(int i=0;i<labels.Length;i++){int j=i;var b=Theme.Button(labels[i]);b.Width=365;b.Height=36;b.Click+=(s,e)=>Choose(j);buttons.Add(b);flow.Controls.Add(b);}
            Controls.Add(flow);ClientSize=new Size(420,Math.Min(620,100+labels.Length*43));StartPosition=FormStartPosition.Manual;var area=Screen.PrimaryScreen.WorkingArea;Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            Shown+=(s,e)=>Highlight();KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape){Close();e.Handled=true;}else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){Navigate(e.KeyCode==Keys.Up?1:2);e.Handled=true;}else if(e.KeyCode==Keys.Enter){Navigate(3);e.Handled=true;}};
        }
        // Controller commands must work even when Windows denies keyboard focus.
        void Choose(int index){if(choosing||IsDisposed||Disposing)return;choosing=true;chooseAction(index);Close();}
        void Highlight(){for(int i=0;i<buttons.Count;i++){buttons[i].BackColor=i==selected?Theme.Accent:Theme.Panel;buttons[i].ForeColor=i==selected?Theme.Bg:Theme.Ink;}if(!passive)buttons[selected].Focus();}
        public void Navigate(int n){if(IsDisposed)return;if(n==4){Close();return;}if(n==3){Choose(selected);return;}selected=(selected+(n==1?-1:1)+buttons.Count)%buttons.Count;Highlight();}
    }
    internal sealed class ProfileBackup {
        public Config Settings {get;set;}
        public string[] PcScreens {get;set;}
        public string[] TvScreens {get;set;}
        public string[] CombinedScreens {get;set;}
        public string CombinedPrimaryName {get;set;}
        public Dictionary<string,string> AudioNames {get;set;}
        public int Format {get;set;}
    }
    internal sealed partial class MainForm {
        Label emergencyHint;DarkCombo closeChoice;
        Panel sideNav,sideViewport;ScrollTrack sideScroll;bool arrangingNav;ToolTip settingsTips;QuickMenu quickMenu;bool menuTransition;
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
        Button maximizeButton;
        const int ThickFrame=0x00040000, CaptionStyle=0x00C00000, SystemMenu=0x00080000, MinBox=0x00020000, MaxBox=0x00010000;
        protected override CreateParams CreateParams{
            get{var p=base.CreateParams;p.Style&=~unchecked((int)0x80000000);p.Style|=ThickFrame|CaptionStyle|SystemMenu|MinBox|MaxBox;return p;}
        }
        [StructLayout(LayoutKind.Sequential)] struct FrameRect {public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)] struct FramePoint {public int X,Y;}
        [StructLayout(LayoutKind.Sequential)] struct FrameMinMax {public FramePoint Reserved,MaxSize,MaxPosition,MinTrackSize,MaxTrackSize;}
        [StructLayout(LayoutKind.Sequential)] struct FrameMonitorInfo {public int Size;public FrameRect Monitor,Work;public uint Flags;}
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd,uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref FrameRect r,uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Auto)] static extern bool GetMonitorInfo(IntPtr monitor,ref FrameMonitorInfo info);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr hwnd);
        bool FrameMessage(ref Message m){
            if(m.Msg!=0x83)return false; // WM_NCCALCSIZE: our client area includes the caption.
            if(m.LParam!=IntPtr.Zero&&IsZoomed(m.HWnd)){
                var rect=(FrameRect)Marshal.PtrToStructure(m.LParam,typeof(FrameRect));var info=new FrameMonitorInfo{Size=Marshal.SizeOf(typeof(FrameMonitorInfo))};
                if(GetMonitorInfo(MonitorFromRect(ref rect,2),ref info)){
                    rect.Left=Math.Max(rect.Left,info.Work.Left);rect.Top=Math.Max(rect.Top,info.Work.Top);
                    rect.Right=Math.Min(rect.Right,info.Work.Right);rect.Bottom=Math.Min(rect.Bottom,info.Work.Bottom);
                    Marshal.StructureToPtr(rect,m.LParam,false);
                }
            }
            m.Result=IntPtr.Zero;return true;
        }
        void UpdateFramePadding(){
            var wanted=new Padding(WindowState==FormWindowState.Maximized?0:7);if(Padding!=wanted)Padding=wanted;
            if(maximizeButton!=null){maximizeButton.Text=WindowState==FormWindowState.Maximized?"❐":"□";maximizeButton.AccessibleName=WindowState==FormWindowState.Maximized?"Восстановить":"Развернуть";}
        }
        internal static int FrameHit(Point p,Size size,int border){
            bool left=p.X<border,right=p.X>=size.Width-border,top=p.Y<border,bottom=p.Y>=size.Height-border;
            return top?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:right?11:1;
        }
        Panel AddTitleBar(){
            var bar=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=Theme.Panel};
            var label=Theme.Label(VersionInfo.IsDev?"GameSwitch   ·   DEV":"GameSwitch",10,true,Theme.Sub);label.Location=new Point(14,9);bar.Controls.Add(label);
            Action maximize=()=>{WindowState=WindowState==FormWindowState.Maximized?FormWindowState.Normal:FormWindowState.Maximized;};
            Action<Control> drag=c=>{c.MouseDown+=(o,e)=>{if(e.Button==MouseButtons.Left){if(e.Clicks>1){maximize();return;}var pt=c.PointToScreen(e.Location);ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),new IntPtr((pt.Y<<16)|(pt.X&65535)));}};};
            drag(bar);drag(label);
            var buttons=new TableLayoutPanel{Dock=DockStyle.Right,Width=147,ColumnCount=3,RowCount=1,Margin=new Padding(0),Padding=new Padding(0,4,0,4)};
            for(int i=0;i<3;i++)buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,49));
            string[] glyphs={"−","□","×"};Action[] commands={ ()=>WindowState=FormWindowState.Minimized,maximize,Close};
            for(int i=0;i<3;i++){int j=i;var b=Theme.Button(glyphs[i]);b.Dock=DockStyle.Fill;b.Margin=new Padding(3,0,3,0);b.FlatAppearance.BorderSize=0;b.Font=Theme.Font(14);b.AccessibleName=new[]{"Свернуть","Развернуть","Закрыть"}[i];if(i==1)maximizeButton=b;if(i==2)b.FlatAppearance.MouseOverBackColor=Color.FromArgb(150,53,64);b.Click+=(o,e)=>commands[j]();buttons.Controls.Add(b,i,0);}
            bar.Controls.Add(buttons);return bar;
        }
        void ResizeHit(ref Message m){
            if(m.Msg==0x24&&m.LParam!=IntPtr.Zero){ // WM_GETMINMAXINFO
                var info=new FrameMonitorInfo{Size=Marshal.SizeOf(typeof(FrameMonitorInfo))};
                if(GetMonitorInfo(MonitorFromWindow(m.HWnd,2),ref info)){
                    var bounds=(FrameMinMax)Marshal.PtrToStructure(m.LParam,typeof(FrameMinMax));
                    bounds.MaxPosition=new FramePoint{X=info.Work.Left-info.Monitor.Left,Y=info.Work.Top-info.Monitor.Top};
                    bounds.MaxSize=new FramePoint{X=info.Work.Right-info.Work.Left,Y=info.Work.Bottom-info.Work.Top};
                    Marshal.StructureToPtr(bounds,m.LParam,false);
                }return;
            }
            if(m.Msg!=0x84||WindowState==FormWindowState.Maximized)return;
            long l=m.LParam.ToInt64();var p=PointToClient(new Point((short)(l&65535),(short)((l>>16)&65535)));
            int hit=FrameHit(p,ClientSize,7);m.Result=new IntPtr(hit);
        }
        void ClosingChoice(object sender,FormClosingEventArgs e){
            if(e.CloseReason!=CloseReason.UserClosing||exit)return;
            if(isolationPreparing){e.Cancel=true;return;}
            if(busy){e.Cancel=true;return;}
            int choice=cfg.CloseAction;
            if(choice==0){
                using(var dialog=new Form{Text="GameSwitch",FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(430,218),BackColor=Theme.Bg,ForeColor=Theme.Ink,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false}){
                    var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),FlowDirection=FlowDirection.TopDown,WrapContents=false};
                    flow.Controls.Add(Theme.Label("Закрыть GameSwitch?",19,true));flow.Controls.Add(Theme.Label("В трее хоткеи продолжат работать.",10,false,Theme.Sub));
                    var remember=new ToggleCheck("Запомнить выбор",false);remember.Width=375;flow.Controls.Add(remember);
                    var row=new FlowLayoutPanel{Width=390,Height=50};var hide=Theme.Button("Свернуть в трей",true);hide.Width=155;hide.Click+=(s,a)=>{choice=1;dialog.DialogResult=DialogResult.OK;};
                    var quit=Theme.Button("Выйти");quit.Width=95;quit.Click+=(s,a)=>{choice=2;dialog.DialogResult=DialogResult.OK;};var cancel=Theme.Button("Отмена");cancel.Width=90;cancel.DialogResult=DialogResult.Cancel;row.Controls.Add(hide);row.Controls.Add(quit);row.Controls.Add(cancel);flow.Controls.Add(row);dialog.Controls.Add(flow);dialog.CancelButton=cancel;
                    if(dialog.ShowDialog(this)!=DialogResult.OK){e.Cancel=true;return;}
                    if(remember.Checked){cfg.CloseAction=choice;Store.Save(cfg);closeChoice.SelectedIndex=choice;}
                }
            }
            if(choice==1){e.Cancel=true;padLearn=-1;UpdatePadButtons();Hide();}else exit=true;
        }
        TableLayoutPanel settingsGrid;Panel settingsBody;readonly List<Control> sectionAnchors=new List<Control>();readonly List<Button> sectionButtons=new List<Button>();readonly List<FlowLayoutPanel> sectionPages=new List<FlowLayoutPanel>();
        void AddSettingsNav(){
            settingsGrid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Margin=new Padding(0),Padding=new Padding(0)};
            settingsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,244));settingsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            settingsGrid.RowStyles.Add(new RowStyle(SizeType.Percent,100));settingsGrid.RowStyles.Add(new RowStyle(SizeType.Absolute,50));
            var sidebar=new TableLayoutPanel{Dock=DockStyle.Fill,Margin=new Padding(0),ColumnCount=2,RowCount=1,BackColor=Theme.Bg};
            sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));sidebar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,15));
            sideViewport=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),BackColor=Theme.Bg};
            sideNav=new Panel{Location=Point.Empty,Margin=new Padding(0),BackColor=Theme.Bg};
            sideScroll=new ScrollTrack{Dock=DockStyle.Fill,Margin=new Padding(0)};
            sideViewport.Controls.Add(sideNav);sidebar.Controls.Add(sideViewport,0,0);sidebar.Controls.Add(sideScroll,1,0);
            sideViewport.Resize+=(s,e)=>LayoutSideNav();sideScroll.Scrolled+=v=>sideNav.Top=-v;
            sideViewport.MouseWheel+=(s,e)=>ScrollSide(e);sideNav.MouseWheel+=(s,e)=>ScrollSide(e);
            settingsBody=new Panel{Dock=DockStyle.Fill,Margin=new Padding(0),Padding=new Padding(16,0,0,0),BackColor=Theme.Bg};
            var viewportGrid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};
            viewportGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));viewportGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,15));
            settingsViewport.Margin=new Padding(0);settingsScroll.Dock=DockStyle.Fill;settingsScroll.Margin=new Padding(0);
            viewportGrid.Controls.Add(settingsViewport,0,0);viewportGrid.Controls.Add(settingsScroll,1,0);settingsBody.Controls.Add(viewportGrid);
            settingsGrid.Controls.Add(sidebar,0,0);settingsGrid.SetRowSpan(sidebar,2);settingsGrid.Controls.Add(settingsBody,1,0);settings.Controls.Add(settingsGrid);
            settingsTips=new ToolTip{OwnerDraw=true,AutoPopDelay=10000,InitialDelay=350};
            settingsTips.Popup+=(s,e)=>{e.ToolTipSize=new Size(Math.Min(420,TextRenderer.MeasureText(settingsTips.GetToolTip(e.AssociatedControl),Theme.Font(10)).Width+24),50);};
            settingsTips.Draw+=(s,e)=>{e.Graphics.Clear(Theme.Panel);using(var p=new Pen(Theme.Edge))e.Graphics.DrawRectangle(p,0,0,e.Bounds.Width-1,e.Bounds.Height-1);TextRenderer.DrawText(e.Graphics,e.ToolTipText,Theme.Font(10),new Rectangle(9,4,e.Bounds.Width-18,e.Bounds.Height-8),Theme.Ink,TextFormatFlags.WordBreak|TextFormatFlags.VerticalCenter);};
        }
        void ScrollSide(MouseEventArgs e){if(sideScroll!=null)sideScroll.SetValue(sideScroll.Value-e.Delta/120*72);if(e is HandledMouseEventArgs)((HandledMouseEventArgs)e).Handled=true;}
        void BindSidebarControl(Control c){
            c.MouseWheel+=(s,e)=>ScrollSide(e);
            c.Enter+=(s,e)=>{if(c.Top<sideScroll.Value)sideScroll.SetValue(c.Top);else if(c.Bottom>sideScroll.Value+sideViewport.Height)sideScroll.SetValue(c.Bottom-sideViewport.Height);};
        }
        void LayoutSideNav(){
            if(arrangingNav||sideNav==null||sideViewport==null||sideScroll==null||!sideViewport.Visible)return;
            arrangingNav=true;sideNav.SuspendLayout();
            try{
                int y=0,w=Math.Max(1,sideViewport.ClientSize.Width-5);
                sideNav.Width=sideViewport.ClientSize.Width;
                foreach(Control c in sideNav.Controls)if(c.Visible){
                    c.SetBounds(0,y,w,c is ToggleCheck?35:Math.Max(37,TextRenderer.MeasureText(c.Text,c.Font,new Size(w-16,0),TextFormatFlags.WordBreak).Height+15));
                    y=c.Bottom+5;
                }
                sideNav.Height=y;sideScroll.SetRange(y,sideViewport.Height);sideNav.Top=-sideScroll.Value;
            }finally{sideNav.ResumeLayout(false);arrangingNav=false;}
        }
        void AddSectionLink(string title,Control anchor){
            int index=sectionAnchors.Count;sectionAnchors.Add(anchor);
            var b=Theme.Button(title);((RoundedButton)b).WrapText=true;b.Width=224;b.Height=37;b.TextAlign=ContentAlignment.MiddleLeft;b.Click+=(s,e)=>SelectSettingsSection(index);sectionButtons.Add(b);sideNav.Controls.Add(b);BindSidebarControl(b);
        }
        void FinalizeSettingsPages(){
            var original=settingsFlow;var children=original.Controls.Cast<Control>().ToArray();int section=-1;
            foreach(var child in children){
                if(sectionAnchors.Contains(child)){section++;var flow=new FlowLayoutPanel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(0,3,12,8),Location=Point.Empty,Visible=false};
                    sectionPages.Add(flow);}
                if(section>=0)sectionPages[section].Controls.Add(child);
            }
            settingsViewport.Controls.Remove(original);original.Dispose();
            foreach(var flow in sectionPages){settingsViewport.Controls.Add(flow);flow.SizeChanged+=(s,e)=>{if(Object.ReferenceEquals(settingsFlow,flow))UpdateScrollRange();};flow.MouseWheel+=(s,e)=>ScrollWheel(e);BindScrollEvents(flow);}
            var advanced=new ToggleCheck("Расширенные",false);advanced.Width=224;sideNav.Controls.Add(advanced);BindSidebarControl(advanced);
            var advancedNames=new[]{"Ручная настройка","Расширенные параметры","Уведомления","Дополнительные режимы","Диагностика"};
            Action filter=()=>{foreach(var b in sectionButtons)b.Visible=advanced.Checked||!advancedNames.Contains(b.Text);if(!advanced.Checked&&sectionButtons.Count>0&&sectionPages.IndexOf(settingsFlow)>=0&&advancedNames.Contains(sectionButtons[sectionPages.IndexOf(settingsFlow)].Text))SelectSettingsSection(0);LayoutSideNav();};
            advanced.CheckedChanged+=(s,e)=>filter();SelectSettingsSection(0);filter();
        }
        void SelectSettingsSection(int index){
            if(index<0||index>=sectionPages.Count)return;settingsViewport.SuspendLayout();
            settingsFlow=sectionPages[index];foreach(var p in sectionPages)p.Visible=Object.ReferenceEquals(p,settingsFlow);
            settingsFlow.BringToFront();settingsScroll.SetValue(0);settingsFlow.Top=0;
            for(int i=0;i<sectionButtons.Count;i++){sectionButtons[i].BackColor=i==index?Theme.Accent:Theme.Panel;sectionButtons[i].ForeColor=i==index?Theme.Bg:Theme.Ink;}
            settingsViewport.ResumeLayout(true);ResizeSettings();LayoutSideNav();
        }
        string HelpFor(string name){
            if(name.Contains("удержания"))return "Сколько секунд удерживать комбинацию, чтобы случайно не переключить экран.";
            if(name.Contains("автозапуска"))return "Пауза только при запуске вместе с Windows. Даёт драйверам время обнаружить мониторы и ТВ.";
            if(name.Contains("Steam"))return "Пауза после смены дисплея перед запуском Big Picture.";
            if(name.Contains("Аварийный"))return "Возвращает мониторы ПК, даже если переключение ещё не завершилось.";
            if(name.Contains("микрофон"))return "Авто ищет микрофон гарнитуры; можно оставить текущий или выбрать вручную.";
            return "Настройте «"+name+"» для выбранного действия; затем сохраните настройки.";
        }
        void AddSaveBar(Button save){var panel=new Panel{Dock=DockStyle.Bottom,Height=48,BackColor=Theme.Bg};save.Dock=DockStyle.Left;panel.Controls.Add(save);settingsGrid.Controls.Add(panel,1,1);}
        void AddCloseSetting(){closeChoice=AudioCombo();closeChoice.Items.Add("Спрашивать каждый раз");closeChoice.Items.Add("Свернуть в трей");closeChoice.Items.Add("Выйти");closeChoice.SelectedIndex=cfg.CloseAction;Line("При закрытии окна",closeChoice);}
        Panel changesPage;Button changesNav;
        void ShowChanges(){
            if(changesPage==null){
                changesPage=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Bg};
                var viewport=new Panel{Dock=DockStyle.Fill,BackColor=Theme.Bg};
                var track=new ScrollTrack{Dock=DockStyle.Right};
                var flow=new FlowLayoutPanel{Location=Point.Empty,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Padding=new Padding(0,4,12,10),BackColor=Theme.Bg};
                Action updateRange=()=>{track.SetRange(flow.Height,viewport.Height);flow.Top=-track.Value;};
                track.Scrolled+=v=>flow.Top=-v;
                MouseEventHandler wheel=(s,e)=>{track.SetValue(track.Value-e.Delta/120*72);if(e is HandledMouseEventArgs)((HandledMouseEventArgs)e).Handled=true;};
                viewport.MouseWheel+=wheel;flow.MouseWheel+=wheel;
                flow.SizeChanged+=(s,e)=>updateRange();
                var blocks=new List<Panel>();
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("GameSwitch.Changelog"))using(var reader=new StreamReader(stream)){
                    var versions=reader.ReadToEnd().Replace("\r","").Split(new[]{"\n## "},StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray();
                    for(int i=0;i<versions.Length;i++){
                        var lines=versions[i].Split('\n');if(!VersionInfo.IsDev&&lines[0].Contains("-dev."))continue;var card=new Panel{BackColor=Theme.Panel,Margin=new Padding(0,0,0,12),Padding=new Padding(15),Width=700};
                        var body=new FlowLayoutPanel{FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Location=new Point(15,48),Padding=new Padding(0,0,0,8),BackColor=Theme.Panel};
                        var toggle=Theme.Button((blocks.Count==0?"−  ":"+  ")+lines[0]);toggle.TextAlign=ContentAlignment.MiddleLeft;toggle.Dock=DockStyle.Top;toggle.Height=40;toggle.Margin=new Padding(0);toggle.FlatAppearance.BorderSize=0;
                        foreach(var raw in lines.Skip(1)){var line=raw.Trim();if(line.Length==0)continue;bool group=line.StartsWith("###");var l=Theme.Label(group?line.TrimStart('#',' '):line,group?12:10,group,group?Theme.Accent:Theme.Ink);l.AutoSize=true;l.MaximumSize=new Size(650,0);l.Margin=new Padding(0,3,0,6);body.Controls.Add(l);}
                        bool expanded=blocks.Count==0;Action resize=()=>{card.Width=Math.Max(230,viewport.ClientSize.Width-16);body.Width=card.Width-30;foreach(Label l in body.Controls)l.MaximumSize=new Size(Math.Max(180,body.Width-8),0);body.PerformLayout();body.Visible=expanded;card.Height=expanded?body.PreferredSize.Height+58:53;};
                        toggle.Click+=(o,e)=>{expanded=!expanded;toggle.Text=(expanded?"−  ":"+  ")+lines[0];resize();};card.Controls.Add(body);card.Controls.Add(toggle);flow.Controls.Add(card);blocks.Add(card);viewport.Resize+=(o,e)=>{resize();updateRange();};card.MouseWheel+=wheel;body.MouseWheel+=wheel;toggle.MouseWheel+=wheel;foreach(Control child in body.Controls)child.MouseWheel+=wheel;resize();
                    }
                }
                var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0)};grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,15));viewport.Margin=track.Margin=new Padding(0);track.Dock=DockStyle.Fill;viewport.Controls.Add(flow);grid.Controls.Add(viewport,0,0);grid.Controls.Add(track,1,0);changesPage.Controls.Add(grid);pageHost.Controls.Add(changesPage);updateRange();
            }
            home.Visible=false;settings.Visible=false;UpdateUpdateUi();changesPage.Visible=true;changesPage.BringToFront();homeNav.BackColor=settingsNav.BackColor=Theme.Panel;homeNav.ForeColor=settingsNav.ForeColor=Theme.Ink;if(changesNav!=null){changesNav.BackColor=Theme.Accent;changesNav.ForeColor=Theme.Bg;}
        }
        Action queuedMenuHotkey;bool menuCancelRequested;
        void HandleMenuHotkey(Action action,bool toggle){
            if(menuTransition||(quickMenu!=null&&!quickMenu.IsDisposed)){
                // Global keyboard actions must not be discarded while the gamepad menu prepares or is open.
                if(!emergencyQueued)queuedMenuHotkey=toggle?null:action;
                menuCancelRequested=true;
                Store.Log("Keyboard hotkey deferred until menu closes; toggle="+toggle);
                CancelIsolationQuestion();
                if(quickMenu!=null&&!quickMenu.IsDisposed)quickMenu.Close();
                return;
            }
            BeginInvoke(action);
        }
        bool FinishMenuTransition(){
            bool canceled=menuCancelRequested;menuTransition=false;menuCancelRequested=false;
            var next=queuedMenuHotkey;queuedMenuHotkey=null;
            if(IsDisposed)return true;
            if(emergencyQueued){emergencyQueued=false;Store.Log("Deferred emergency dispatch");RunMode(0,true);return true;}
            if(next!=null){Store.Log("Deferred keyboard hotkey dispatch");next();return true;}
            return canceled;
        }
        void Emergency(){
            if(initialReconnect!=null&&!isolationPreparing){StopIsolation();autoAttempted=true;}
            if(menuTransition||(quickMenu!=null&&!quickMenu.IsDisposed)){
                emergencyQueued=true;queuedMenuHotkey=null;menuCancelRequested=true;
                CancelIsolationQuestion();if(quickMenu!=null&&!quickMenu.IsDisposed)quickMenu.Close();return;
            }
            if(busy)emergencyQueued=true;else BeginInvoke(new Action(()=>RunMode(0,true)));
        }
        async Task FocusQuickMenu(QuickMenu popup,IntPtr original){
            if(popup.IsDisposed)return;
            popup.Activate();popup.BringToFront();SetForegroundWindow(popup.Handle);
            await Task.Delay(150);
            if(!popup.IsDisposed)Store.Log("Quick menu foreground="+(GetForegroundWindow()==popup.Handle)+" previous="+ProcessNameFor(original)+" current="+ProcessNameFor(GetForegroundWindow()));
        }
        async Task OpenManagedMenu(string[] names,Action<int> selected,string heading="Быстрое меню"){
            if(busy||menuTransition||IsDisposed)return;
            menuTransition=true;bool handedOff=false;
            try{
                if(VersionInfo.ControllerIsolation&&cfg.PadEnabled&&controllers!=null&&controllers.HasGamepad){
                    if(!await EnsureIsolation(true)){PadDiagnostics.Event("menu refused: bridge unavailable");if(!menuCancelRequested&&reconnectCandidate==null&&!isolationPreparing)Report("Быстрое меню: перехват геймпада не готов.",true);return;}
                }
                if(menuCancelRequested||emergencyQueued)return;
                bool protectedMenu=VersionInfo.ControllerIsolation&&bridge!=null;
                if(protectedMenu&&!MuteIsolation(true)){PadDiagnostics.Event("menu refused: neutral verification failed");StopIsolation();Report("Не удалось заблокировать ввод геймпада.",true);return;}
                PadDiagnostics.Event("menu opening: protected="+protectedMenu+" controller="+(controllers!=null&&controllers.HasGamepad));
                IntPtr original=GetForegroundWindow();
                int choice=-1;
                var popup=new QuickMenu(names,i=>choice=i,heading,protectedMenu);quickMenu=popup;
                // Place it on the foreground app's display, even if it is not primary.
                if(original!=IntPtr.Zero){
                    var area=Screen.FromHandle(original).WorkingArea;
                    popup.Location=new Point(area.Left+(area.Width-popup.Width)/2,area.Top+(area.Height-popup.Height)/2);
                }
                if(controllers!=null)controllers.ResetMenu();
                popup.FormClosed+=(sender,args)=>{
                    quickMenu=null;menuTransition=true;MuteIsolation(false);PadDiagnostics.Event("menu closed; awaiting release");
                    if(controllers!=null){controllers.StopMenu();controllers.Reset();}
                    Store.Log("Quick menu closed: choice="+choice+" emergency="+emergencyQueued);
                    if(IsDisposed){menuTransition=false;return;}
                    // Controller confirmation already arrived on button release.
                    // Dispatch once after FormClosed, without a second global neutral-state veto.
                    BeginInvoke(new Action(()=>{
                        if(FinishMenuTransition())return;
                        if(choice<0)return;
                        try{Store.Log("Quick menu dispatch: "+names[choice]);selected(choice);}
                        catch(Exception ex){Store.Log("Quick menu action: "+ex);Report(ex.Message,true);}
                    }));
                };
                menuTransition=false;popup.Show();handedOff=true;
                if(!protectedMenu)await FocusQuickMenu(popup,original);
            }catch(Exception ex){MuteIsolation(false);if(controllers!=null)controllers.StopMenu();Store.Log("Quick menu: "+ex);Report("Не удалось открыть быстрое меню: "+ex.Message,true);}
            finally{if(!handedOff){if(quickMenu!=null&&!quickMenu.IsDisposed){quickMenu.Close();}else FinishMenuTransition();}}
        }
        async void ShowQuickMenu(){
            if(busy||menuTransition)return;if(quickMenu!=null&&!quickMenu.IsDisposed){quickMenu.Close();return;}
            int active=ActiveMode();var names=new List<string>();var actions=new List<Action>();
            for(int i=0;i<(cfg.ExtraModes?4:3);i++){int mode=i;names.Add((active==i?"✓  ":"")+cards[i].Title);actions.Add(()=>RunMode(mode,false));}
            if(cfg.ExtraModes)foreach(var item in cfg.CustomProfiles){var p=item;names.Add(p.Name);actions.Add(()=>RunMode(3,false,p));}
            names.Add("Переключить звук");actions.Add(ToggleAudio);
            names.Add("Аварийный возврат");actions.Add(Emergency);
            await OpenManagedMenu(names.ToArray(),i=>actions[i]());
        }
        int ActiveMode(){try{var p=Displays.Capture();return p.SameTargets(combined)?3:p.SameTargets(tv)?cfg.LastTvMode:0;}catch{return 0;}}
        string OutputFor(int mode){return cfg.Outputs[mode]??(mode==2?cfg.TvAudio:cfg.Headphones);}
        void EditProfileAudio(int mode){
            if(busy)return;try{
                var outputs=Audio.List();var inputs=Audio.List(1);string currentMic=null;try{currentMic=Audio.Default(1).Id;}catch{}
                using(var form=new Form{Text="GameSwitch · "+cards[mode].Title,StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(590,335),FormBorderStyle=FormBorderStyle.FixedDialog,BackColor=Theme.Bg,ForeColor=Theme.Ink,MaximizeBox=false,MinimizeBox=false}){
                    var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20)};
                    flow.Controls.Add(Theme.Label(cards[mode].Title,19,true));flow.Controls.Add(Theme.Label("Устройство воспроизведения",10,true));
                    var output=AudioCombo();output.Width=540;output.Items.Add(new AudioDevice{Id="inherit",Name="Как в общих настройках",State=1});
                    foreach(var d in outputs.Where(x=>x.State==1||x.Id==OutputFor(mode)))output.Items.Add(d);output.SelectedIndex=0;
                    for(int i=1;i<output.Items.Count;i++)if(((AudioDevice)output.Items[i]).Id==cfg.Outputs[mode])output.SelectedIndex=i;
                    flow.Controls.Add(output);flow.Controls.Add(Theme.Label("Микрофон",10,true));var input=AudioCombo();input.Width=540;
                    AudioHints.FillMic(input,inputs,cfg.Microphones[mode],AudioHints.GuessMic(inputs,outputs.FirstOrDefault(x=>x.Id==cfg.Headphones),currentMic),false);flow.Controls.Add(input);
                    var row=new FlowLayoutPanel{Width=540,Height=52,Margin=new Padding(0,12,0,0)};var save=Theme.Button("Сохранить",true);save.Width=160;save.DialogResult=DialogResult.OK;var cancel=Theme.Button("Отмена");cancel.Width=125;cancel.DialogResult=DialogResult.Cancel;row.Controls.Add(save);row.Controls.Add(cancel);flow.Controls.Add(row);var details=Theme.Button("Предпросмотр экранов");details.Width=235;details.Click+=(s,e)=>{try{MessageBox.Show(form,ProfileSummary(mode,ProfileFor(mode),Discovery.Detect()),"Предпросмотр");}catch(Exception ex){MessageBox.Show(form,ex.Message);}};flow.Controls.Add(details);form.Controls.Add(flow);form.AcceptButton=save;form.CancelButton=cancel;
                    if(form.ShowDialog()!=DialogResult.OK)return;
                    cfg.Outputs[mode]=Selected(output)=="inherit"?null:Selected(output);cfg.Microphones[mode]=Selected(input)??"auto";Store.Save(cfg);
                    microphones[mode].SelectedIndex=-1;LoadAudio(false);RefreshState();Report("Параметры режима сохранены.");if(ActiveMode()==mode)ApplyProfileAudio(mode);
                }
            }catch(Exception ex){Report(ex.Message,true);}
        }
        async void ApplyProfileAudio(int mode){
            if(busy)return;busy=true;UpdateButtons();try{
                string output=OutputFor(mode),mic=cfg.Microphones[mode];
                if(!String.IsNullOrEmpty(output))await Task.Run(()=>Audio.Set(output));
                if(mic=="auto"){var found=await Task.Run(()=>AudioHints.GuessMic(Audio.List(1),Audio.List().FirstOrDefault(x=>x.Id==cfg.Headphones),Audio.Default(1).Id));mic=found==null?null:found.Id;}
                if(!String.IsNullOrEmpty(mic)&&mic!="keep")await Task.Run(()=>Audio.SetInput(mic));Report("Звук и микрофон обновлены.");
            }catch(Exception ex){Report(ex.Message,true);}finally{busy=false;RefreshState();if(emergencyQueued){emergencyQueued=false;RunMode(0,true);}}
        }
        void AddProfileTools(){
            Section("Перенос настроек","Один файл для другого компьютера. Экраны и звук определяются заново.");
            var ex=Theme.Button("Экспорт настроек");ex.Width=235;ex.Click+=(s,e)=>ExportProfiles();settingsFlow.Controls.Add(ex);
            var im=Theme.Button("Импорт настроек");im.Width=235;im.Click+=(s,e)=>ImportProfiles();settingsFlow.Controls.Add(im);
            Section("Дополнительные режимы","Настройка произвольных наборов экранов.");AddCustomProfiles();
            Section("Диагностика",VersionInfo.IsDev?"Проверка режимов, звука, геймпадов и журнал DEV.":"Проверка режимов, звука и журнал переключений.");AddDevDiagnostics();
            var log=Theme.Button("Журнал переключений");log.Width=235;log.Click+=(s,e)=>{try{string path=Path.Combine(Store.Root,"GameSwitch.log");if(File.Exists(path))Launch(path);else Report("Журнал пока пуст.");}catch(Exception err){Report(err.Message,true);}};settingsFlow.Controls.Add(log);
            var preview=Theme.Button("Предпросмотр профилей");preview.Width=235;preview.Click+=(s,e)=>{try{PreviewProfiles();}catch(Exception err){Report(err.Message,true);}};settingsFlow.Controls.Add(preview);
            var test=Theme.Button("Проверить текущий звук");test.Width=235;test.Click+=(s,e)=>{System.Media.SystemSounds.Asterisk.Play();Report("Тест текущего устройства Windows.");};settingsFlow.Controls.Add(test);
        }
        string[] Names(DisplayProfile p,List<ScreenTarget> screens){if(p==null)return new string[0];return p.Targets.Select(id=>{var t=screens.FirstOrDefault(x=>x.Id==id);return t==null?null:t.Name;}).ToArray();}
        void ExportProfiles(){ExportPortable();}
        List<ScreenTarget> Resolve(string[] names,List<ScreenTarget> screens){
            if(names==null||names.Length==0)return null;var result=new List<ScreenTarget>();foreach(string name in names){var matches=screens.Where(x=>x.Name==name).ToList();if(matches.Count!=1||result.Contains(matches[0]))return null;result.Add(matches[0]);}return result;
        }
        string Remap(string id,List<AudioDevice> available,Dictionary<string,string> names){
            if(String.IsNullOrEmpty(id)||id=="auto"||id=="keep")return id;
            if(available.Any(x=>x.Id==id))return id;string name;if(names!=null&&names.TryGetValue(id,out name)){var matches=available.Where(x=>x.Name==name).ToList();if(matches.Count==1)return matches[0].Id;}return null;
        }
        void ImportProfiles(){
            if(busy)return;try{using(var dialog=new OpenFileDialog{Filter="GameSwitch (*.gameswitch;*.gsbackup)|*.gameswitch;*.gsbackup"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;if(new FileInfo(dialog.FileName).Length>1024*1024)throw new InvalidDataException("Слишком большой файл.");if(Path.GetExtension(dialog.FileName).Equals(".gameswitch",StringComparison.OrdinalIgnoreCase)){ImportPortable(dialog.FileName);return;}
                var data=new JavaScriptSerializer().Deserialize<ProfileBackup>(File.ReadAllText(dialog.FileName));if(data==null||data.Format!=1||data.Settings==null)throw new InvalidDataException("Неверный формат.");
                var next=data.Settings;Store.Normalize(next);next.CustomProfiles=cfg.CustomProfiles;if(next.CustomProfiles.Any(x=>x.Key!=0&&next.Keys.Contains(x.Key)))throw new InvalidDataException("Хоткей импорта занят пользовательским профилем.");if(next.Keys.Where(k=>k!=0).Distinct().Count()!=next.Keys.Count(k=>k!=0)||next.Keys.Any(k=>k!=0&&((k&65535)==0||(k>>16)>15)))throw new InvalidDataException("Некорректные хоткеи.");
                var screens=Discovery.Detect();var p=Resolve(data.PcScreens,screens);var t=Resolve(data.TvScreens,screens);
                bool resolved=p!=null&&t!=null&&t.Count==1&&!p.Intersect(t).Any();
                var outputs=Audio.List();var inputs=Audio.List(1);next.Headphones=Remap(next.Headphones,outputs,data.AudioNames);next.TvAudio=Remap(next.TvAudio,outputs,data.AudioNames);
                for(int i=0;i<4;i++){next.Outputs[i]=Remap(next.Outputs[i],outputs,data.AudioNames);next.Microphones[i]=Remap(next.Microphones[i],inputs,data.AudioNames)??"auto";}
                string warning=resolved?"Экраны найдены по названиям. Разрешение и частота будут повторно проверены.":"Экраны не найдены однозначно: текущие профили дисплеев сохранены. Настройте их вручную.";
                if(MessageBox.Show(this,warning+"\nАудио сопоставлено по ID или названию. Ненайденные устройства оставлены на автовыборе. Импортировать?","Импорт",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                next.Startup=cfg.Startup;next.LastUpdateCheckUtc=cfg.LastUpdateCheckUtc;next.LastUpdateResult=cfg.LastUpdateResult;next.LastNotifiedTag=cfg.LastNotifiedTag;next.TvIdentity=cfg.TvIdentity;next.PcTrusted=cfg.PcTrusted;next.TvTrusted=cfg.TvTrusted;
                if(resolved){var now=Displays.Capture();var np=Discovery.Profile(p,now);var nt=Discovery.Profile(t,now);np.Save(Store.Pc);nt.Save(Store.Tv);pc=np;tv=nt;next.PcTrusted=false;next.TvTrusted=false;next.TvName=t[0].Name;next.TvIdentity=Discovery.IdentityMap(t).Values.FirstOrDefault();var combo=Resolve(data.CombinedScreens,screens);if(combo!=null&&combo.Count>=2&&combo.Contains(t[0])&&combo.All(q=>q==t[0]||p.Contains(q))){combined=Discovery.Profile(combo,now);combined.Save(Store.Combined);next.CombinedTrusted=false;var primary=combo.Where(q=>q.Name==data.CombinedPrimaryName).ToList();next.CombinedPrimary=primary.Count==1?primary[0].Id:null;}else{next.CombinedPrimary=null;next.CombinedTrusted=false;combined=null;if(File.Exists(Store.Combined))File.Delete(Store.Combined);}}
                else {next.TvName=cfg.TvName;next.CombinedPrimary=cfg.CombinedPrimary;next.CombinedTrusted=cfg.CombinedTrusted;}
                string error=BindHotkeys(next.Keys);if(error!=null){next.Keys=cfg.Keys;BindHotkeys(next.Keys);Report(error,true);}
                cfg=next;Store.Save(cfg);
                for(int i=0;i<8;i++){fields[i].Value=cfg.Keys[i];fields[i].Text=KeyField.Format(cfg.Keys[i]);}
                headphones.SelectedIndex=-1;tvAudio.SelectedIndex=-1;foreach(var combo in microphones)combo.SelectedIndex=-1;LoadAudio(false);padEnabled.Checked=cfg.PadEnabled;padHold.Value=cfg.PadHoldMs;delay.Value=cfg.Delay;steam.Checked=cfg.Steam;trayCheck.Checked=cfg.Tray;updateCheck.Checked=cfg.AutoUpdate;closeChoice.SelectedIndex=cfg.CloseAction;SyncDev4Settings();startupDelayChoice.Value=cfg.StartupDelay;bootPcCheck.Checked=cfg.PreferPcAtBoot;extraModesCheck.Checked=cfg.ExtraModes;holidayCheck.Checked=cfg.HolidayEffects;LayoutModes();UpdatePadButtons();UpdateProfileLabels();RefreshState();Report("Импорт завершён. "+warning);
            }}catch(Exception ex){Report(ex.Message,true);}
        }
    }
}




