using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameSwitch {
    internal sealed class SwitchToast:Form {
        readonly Timer timer;
        protected override bool ShowWithoutActivation {get{return true;}}
        protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
        public SwitchToast(string title,string[] lines,int seconds,int position,Rectangle area,bool warning){
            FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;BackColor=Theme.Edge;Padding=new Padding(1);StartPosition=FormStartPosition.Manual;
            int width=Math.Min(440,Math.Max(240,area.Width-32));
            var body=new FlowLayoutPanel{Dock=DockStyle.Fill,BackColor=Theme.Panel,Padding=new Padding(15,10,15,12),FlowDirection=FlowDirection.TopDown,WrapContents=false};
            var head=Theme.Label(title,15,true,warning?Theme.Warn:Theme.Good);head.MaximumSize=new Size(width-36,0);body.Controls.Add(head);
            int total=48;
            foreach(string line in lines){var l=Theme.Label(line,10,false,Theme.Ink);l.MaximumSize=new Size(width-36,0);l.AutoSize=true;l.Margin=new Padding(0,3,0,3);body.Controls.Add(l);total+=TextRenderer.MeasureText(line,l.Font,new Size(width-36,0),TextFormatFlags.WordBreak).Height+8;}
            ClientSize=new Size(width,Math.Min(area.Height-24,total));Controls.Add(body);
            int col=position%3,row=position/3;Location=new Point(col==0?area.Left+12:col==1?area.Left+(area.Width-Width)/2:area.Right-Width-12,row==0?area.Top+12:row==1?area.Top+(area.Height-Height)/2:area.Bottom-Height-12);
            timer=new Timer{Interval=seconds*1000};timer.Tick+=(s,e)=>Close();Shown+=(s,e)=>timer.Start();FormClosed+=(s,e)=>timer.Dispose();
        }
    }
    internal sealed partial class MainForm {
        Label combinedInfo;DarkCombo tvHzChoice,tvResChoice,toastPosition;DarkSlider toastTime;CheckBox toastCheck,focusGameCheck;SwitchToast toast;
        readonly List<int> tvRates=new List<int>();readonly List<Size> tvSizes=new List<Size>();
        DisplayProfile ProfileFor(int mode){return mode==0?pc:mode==3?combined:tv;}
        void SaveActualProfile(int mode,DisplayProfile actual){
            if(mode==0){actual.Save(Store.Pc);pc=actual;cfg.PcTrusted=true;}
            else if(mode==3){actual.Save(Store.Combined);combined=actual;cfg.CombinedTrusted=true;}
            else{actual.Save(Store.Tv);tv=actual;cfg.TvTrusted=true;}
            Store.Save(cfg);UpdateProfileLabels();
        }
        bool PrimaryMatches(DisplayProfile p,string target){
            if(p==null)return false;
            for(int i=0;i<p.Count;i++){int off=i*DisplayProfile.PathSize;if(BitConverter.ToString(p.Paths,off+20,12)!=target)continue;int m=BitConverter.ToInt32(p.Paths,off+12);if(m<0||m>=p.Modes.Length/DisplayProfile.ModeSize)return false;int o=m*DisplayProfile.ModeSize;return BitConverter.ToInt32(p.Modes,o)==1&&BitConverter.ToInt32(p.Modes,o+28)==0&&BitConverter.ToInt32(p.Modes,o+32)==0;}
            return false;
        }
        void InvalidateCombinedIfNeeded(){
            if(combined==null)return;
            if(pc==null||tv==null||!combined.Targets.Contains(tv.Targets[0])||!combined.Targets.All(x=>pc.Targets.Contains(x)||tv.Targets.Contains(x))||!combined.Targets.Any(x=>pc.Targets.Contains(x))){
                combined=null;cfg.CombinedPrimary=null;cfg.CombinedTrusted=false;if(File.Exists(Store.Combined))File.Delete(Store.Combined);
            }
        }
        void UpdateCombinedLabel(){if(combinedInfo!=null)combinedInfo.Text=combined==null?"ПК + ТВ: не настроен":"ПК + ТВ: "+combined.Count+" диспл. · "+(cfg.CombinedTrusted?"проверен":"ожидает проверки");}
        void AddDisplaySettings(){
            combinedInfo=Theme.Label("",10,false,Theme.Sub);settingsFlow.Controls.Add(combinedInfo);
            var configure=Theme.Button("Настроить ПК + ТВ",true);configure.Width=300;configure.Click+=(s,e)=>ConfigureCombined();settingsFlow.Controls.Add(configure);
            var capture=Theme.Button("Запомнить расширенный рабочий стол");capture.Width=330;capture.Click+=(s,e)=>CaptureCombined();settingsFlow.Controls.Add(capture);
            settingsFlow.Controls.Add(Theme.Label("Параметры телевизора",12,true,Theme.Accent));
            tvHzChoice=AudioCombo();tvResChoice=AudioCombo();LoadTvChoices();
            Line("Частота ТВ",tvHzChoice);Line("Разрешение ТВ",tvResChoice);
            var detect=Theme.Button("Обновить список режимов ТВ");detect.Width=300;detect.Click+=(s,e)=>{LoadTvChoices();Report("Если ТВ отключён, варианты проверяются при его включении.");};settingsFlow.Controls.Add(detect);
            var hint=Theme.Label("144 Гц можно выбрать вручную. Если ТВ отключён, поддержка проверяется после активации. Параметры мониторов запоминаются при сохранении профиля.",9,false,Theme.Sub);hint.AutoSize=false;hint.Height=66;settingsFlow.Controls.Add(hint);
        }
        void LoadTvChoices(){
            int hz=tvHzChoice.SelectedIndex>=0&&tvHzChoice.SelectedIndex<tvRates.Count?tvRates[tvHzChoice.SelectedIndex]:cfg.TvHz;
            Size res=tvResChoice.SelectedIndex>=0&&tvResChoice.SelectedIndex<tvSizes.Count?tvSizes[tvResChoice.SelectedIndex]:new Size(cfg.TvWidth,cfg.TvHeight);
            List<DisplayModes.Mode> modes=null;
            try{if(tv!=null)modes=DisplayModes.List(DisplayModes.SourceName(Displays.Capture(),tv.Targets[0]));}catch{}
            tvHzChoice.Items.Clear();tvRates.Clear();tvResChoice.Items.Clear();tvSizes.Clear();
            tvRates.Add(0);tvHzChoice.Items.Add("Как в сохранённом профиле");tvRates.Add(-1);tvHzChoice.Items.Add("Максимальная доступная");
            IEnumerable<int> rates=modes==null||modes.Count==0?new[]{60,100,120,144,165,240}:modes.Select(m=>m.Hz).Distinct();
            foreach(int rate in rates.Concat(hz>0?new[]{hz}:new int[0]).Distinct().OrderBy(x=>x)){tvRates.Add(rate);tvHzChoice.Items.Add(rate+" Гц"+(modes==null?" (проверить)":""));}
            tvSizes.Add(Size.Empty);tvResChoice.Items.Add("Как в сохранённом профиле");
            IEnumerable<Size> sizes=modes==null||modes.Count==0?new[]{new Size(3840,2160),new Size(2560,1440),new Size(1920,1080)}:modes.Select(m=>new Size(m.Width,m.Height)).Distinct();
            foreach(var size in sizes.Concat(res.Width>0?new[]{res}:new Size[0]).Distinct().OrderByDescending(x=>x.Width).ThenByDescending(x=>x.Height)){tvSizes.Add(size);tvResChoice.Items.Add(size.Width+" × "+size.Height+(modes==null?" (проверить)":""));}
            tvHzChoice.SelectedIndex=Math.Max(0,tvRates.IndexOf(hz));tvResChoice.SelectedIndex=Math.Max(0,tvSizes.IndexOf(res));
        }
        void AddToastSettings(){
            Section("Уведомления","Фактические параметры после переключения. Уведомления не забирают фокус у игры.");
            toastCheck=Check("Показывать уведомления при переключении",cfg.ToastEnabled);settingsFlow.Controls.Add(toastCheck);
            toastTime=new DarkSlider{Minimum=2,Maximum=15,Step=1,Value=cfg.ToastSeconds};Line("Длительность",toastTime);
            toastPosition=AudioCombo();foreach(string pos in new[]{"Сверху слева","Сверху по центру","Сверху справа","Слева по центру","По центру","Справа по центру","Снизу слева","Снизу по центру","Снизу справа"})toastPosition.Items.Add(pos);toastPosition.SelectedIndex=cfg.ToastPosition;Line("Расположение",toastPosition);
            var test=Theme.Button("Предпросмотр уведомления");test.Width=250;test.Click+=(s,e)=>ShowSwitchToast("Пример уведомления",new List<string>(),true);settingsFlow.Controls.Add(test);
        }
        void ReadDev4Settings(){
            int oldHz=cfg.TvHz,oldW=cfg.TvWidth,oldH=cfg.TvHeight;
            if(tvHzChoice.SelectedIndex>=0)cfg.TvHz=tvRates[tvHzChoice.SelectedIndex];if(tvResChoice.SelectedIndex>=0){var size=tvSizes[tvResChoice.SelectedIndex];cfg.TvWidth=size.Width;cfg.TvHeight=size.Height;}
            if(oldHz!=cfg.TvHz||oldW!=cfg.TvWidth||oldH!=cfg.TvHeight){cfg.TvTrusted=false;cfg.CombinedTrusted=false;}
            cfg.ToastEnabled=toastCheck.Checked;cfg.ToastSeconds=toastTime.Value;cfg.ToastPosition=Math.Max(0,toastPosition.SelectedIndex);cfg.FocusGames=focusGameCheck.Checked;
        }
        void SyncDev4Settings(){tvHzChoice.SelectedIndex=-1;tvResChoice.SelectedIndex=-1;LoadTvChoices();toastCheck.Checked=cfg.ToastEnabled;toastTime.Value=cfg.ToastSeconds;toastPosition.SelectedIndex=cfg.ToastPosition;focusGameCheck.Checked=cfg.FocusGames;}
        void ShowSwitchToast(string title,List<string> warnings,bool preview=false){
            try{
                if(!preview&&!cfg.ToastEnabled)return;
                if(toast!=null&&!toast.IsDisposed)toast.Close();
                var lines=new List<string>();try{var p=Displays.Capture();lines.Add(ScreenDetails(p,Discovery.Detect()));}catch{lines.Add("Экраны: не удалось проверить");}
                try{lines.Add("Звук: "+Audio.Default().Name);}catch{lines.Add("Звук: недоступен");}
                try{lines.Add("Микрофон: "+Audio.Default(1).Name);}catch{lines.Add("Микрофон: недоступен");}
                lines.AddRange(warnings.Take(2));toast=new SwitchToast(title,lines.ToArray(),preview?toastTime.Value:cfg.ToastSeconds,preview?Math.Max(0,toastPosition.SelectedIndex):cfg.ToastPosition,Screen.PrimaryScreen.WorkingArea,warnings.Count>0);toast.Show();
            }catch(Exception e){Store.Log("Toast: "+e.Message);}
        }
        string ProfileSummary(int mode,DisplayProfile p,List<ScreenTarget> screens){
            string output=DeviceName(Audio.List(),OutputFor(mode));string choice=cfg.Microphones[mode];string mic=choice=="auto"?"Автовыбор гарнитуры":choice=="keep"?"Без изменений":DeviceName(Audio.List(1),choice);
            return cards[mode].Title+"\n"+ScreenDetails(p,screens)+"\nЗвук: "+output+"\nМикрофон: "+mic+(mode!=0&&cfg.TvHz!=0?"\nЦелевая частота ТВ: "+(cfg.TvHz<0?"максимальная":cfg.TvHz+" Гц"):"");
        }
        void PreviewProfiles(){try{var screens=Discovery.Detect();MessageBox.Show(this,String.Join("\n\n",Enumerable.Range(0,4).Select(i=>ProfileSummary(i,ProfileFor(i),screens))),"Предпросмотр режимов",MessageBoxButtons.OK,MessageBoxIcon.Information);}catch(Exception e){Report(e.Message,true);}}
        bool ConfigureCombined(){
            if(busy||pc==null||tv==null){Report("Сначала настройте ПК и ТВ.",true);return false;}
            try{
                var all=Discovery.Detect();var television=all.FirstOrDefault(x=>tv.Targets.Contains(x.Id));var monitors=all.Where(x=>pc.Targets.Contains(x.Id)).ToList();
                if(television==null||monitors.Count==0)throw new InvalidOperationException("Включите телевизор и подключите мониторы.");
                using(var dialog=new Form{Text="GameSwitch · ПК + ТВ",StartPosition=FormStartPosition.CenterScreen,BackColor=Theme.Bg,ForeColor=Theme.Ink,ClientSize=new Size(650,430),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
                    var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),FlowDirection=FlowDirection.TopDown,WrapContents=false};
                    flow.Controls.Add(Theme.Label("Расширенный рабочий стол",20,true));flow.Controls.Add(Theme.Label("Телевизор: "+television.Name,11,true));flow.Controls.Add(Theme.Label("Мониторы, которые останутся включёнными",10));
                    var list=new CheckedListBox{Width=600,Height=110,CheckOnClick=true,BackColor=Theme.Panel,ForeColor=Theme.Ink,BorderStyle=BorderStyle.FixedSingle};
                    foreach(var m in monitors)list.Items.Add(m,combined==null||combined.Targets.Contains(m.Id));flow.Controls.Add(list);
                    flow.Controls.Add(Theme.Label("Основной дисплей",10,true));var primary=AudioCombo();primary.Width=600;foreach(var m in monitors)primary.Items.Add(m);primary.Items.Add(television);primary.SelectedIndex=0;
                    for(int i=0;i<primary.Items.Count;i++)if(((ScreenTarget)primary.Items[i]).Id==cfg.CombinedPrimary)primary.SelectedIndex=i;flow.Controls.Add(primary);
                    var info=Theme.Label("Звук и микрофон: как указано в карточке ПК + ТВ.",10,false,Theme.Sub);flow.Controls.Add(info);
                    var row=new FlowLayoutPanel{Width=600,Height=50};var ok=Theme.Button("Предпросмотр и сохранить",true);ok.Width=250;var cancel=Theme.Button("Отмена");cancel.Width=120;cancel.DialogResult=DialogResult.Cancel;row.Controls.Add(ok);row.Controls.Add(cancel);flow.Controls.Add(row);dialog.Controls.Add(flow);dialog.CancelButton=cancel;
                    ok.Click+=(s,e)=>{
                        try{var selected=list.CheckedItems.Cast<ScreenTarget>().ToList();if(selected.Count==0)throw new InvalidOperationException("Выберите хотя бы один монитор.");selected.Add(television);var chosen=primary.SelectedItem as ScreenTarget;if(chosen==null||!selected.Contains(chosen))throw new InvalidOperationException("Основной дисплей должен быть включён.");
                            var candidate=Discovery.Profile(selected,Displays.Capture());
                            if(MessageBox.Show(dialog,"Будут включены:\n"+String.Join("\n",selected.Select(x=>x.Name))+"\nОсновной: "+chosen.Name+"\nЗвук: "+DeviceName(Audio.List(),OutputFor(3))+"\nМикрофон: "+(cfg.Microphones[3]=="auto"?"Авто":cfg.Microphones[3]=="keep"?"Не менять":DeviceName(Audio.List(1),cfg.Microphones[3]))+"\nСохранить профиль?","Предпросмотр",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                            candidate.Save(Store.Combined);combined=candidate;cfg.CombinedPrimary=chosen.Id;cfg.CombinedTrusted=false;Store.Save(cfg);dialog.DialogResult=DialogResult.OK;
                        }catch(Exception error){MessageBox.Show(dialog,error.Message,"GameSwitch");}
                    };
                    if(dialog.ShowDialog()!=DialogResult.OK)return false;
                }UpdateCombinedLabel();RefreshState();Report("ПК + ТВ настроен. Переключение выполняется автоматически.");return true;
            }catch(Exception e){Report(e.Message,true);return false;}
        }
        void CaptureCombined(){
            if(busy)return;try{var current=Displays.Capture();if(pc==null||tv==null||!DisplayModes.IsExtended(current)||!current.Targets.Contains(tv.Targets[0])||!current.Targets.Any(x=>pc.Targets.Contains(x))||!current.Targets.All(x=>pc.Targets.Contains(x)||tv.Targets.Contains(x)))throw new InvalidOperationException("Сначала включите ТВ и мониторы в режиме «Расширить» Windows.");
                if(MessageBox.Show(this,ProfileSummary(3,current,Discovery.Detect())+"\n\nСохранить текущие расположение, разрешения и частоты?","Предпросмотр",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                cfg.CombinedPrimary=current.Targets.FirstOrDefault(x=>PrimaryMatches(current,x));SaveActualProfile(3,current);Report("Расширенный рабочий стол сохранён.");RefreshState();
            }catch(Exception e){Report(e.Message,true);}
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect {public int Left,Top,Right,Bottom;}
        [StructLayout(LayoutKind.Sequential)] struct WindowPlacement {public int Length,Flags,Show;public Point Min,Max;public NativeRect Normal;}
        delegate bool EnumWindowProc(IntPtr h,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowProc callback,IntPtr data);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder title,int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr hwnd,ref WindowPlacement placement);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr hwnd,ref WindowPlacement placement);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll",SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd,IntPtr insertAfter,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out NativeRect rect);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        WindowPlacement? steamPlacement;
        string WindowTitle(IntPtr h){var b=new StringBuilder(512);GetWindowText(h,b,b.Capacity);return b.ToString();}
        string ProcessNameFor(IntPtr h){try{uint id;GetWindowThreadProcessId(h,out id);using(var p=Process.GetProcessById((int)id))return p.ProcessName;}catch{return "";}}
        bool SteamWindow(IntPtr h){var n=ProcessNameFor(h);return n.Equals("steam",StringComparison.OrdinalIgnoreCase)||n.Equals("steamwebhelper",StringComparison.OrdinalIgnoreCase);}
        IntPtr FindSteam(){IntPtr found=IntPtr.Zero;EnumWindows((h,l)=>{if((IsWindowVisible(h)||IsIconic(h))&&SteamWindow(h)&&WindowTitle(h).Equals("Steam",StringComparison.OrdinalIgnoreCase)){found=h;return false;}return true;},IntPtr.Zero);return found;}
        internal static bool IsBigPictureTitle(string title){return !String.IsNullOrEmpty(title)&&title.IndexOf("Big Picture",StringComparison.OrdinalIgnoreCase)>=0;}
        IntPtr FindBigPicture(){
            IntPtr found=IntPtr.Zero;
            EnumWindows((h,l)=>{if((IsWindowVisible(h)||IsIconic(h))&&SteamWindow(h)&&IsBigPictureTitle(WindowTitle(h))){found=h;return false;}return true;},IntPtr.Zero);
            return found;
        }
        // Steam policy belongs to the selected mode, not the overlay or input source.
        internal static int SteamModeCommand(int mode,bool emergency,bool enabled,bool running,bool wasTv,bool tracked,bool observed){
            if(mode==0&&running&&(emergency||observed||tracked||wasTv))return -1;
            if(mode==3&&running&&enabled&&(wasTv||tracked||observed))return -1;
            if((mode==1||mode==2)&&enabled&&!emergency&&!observed&&(!wasTv||!tracked||!running))return 1;
            return 0;
        }
        async Task<string> ApplySteamMode(int mode,bool emergency,bool wasTv,bool observedBefore){
            bool running=Process.GetProcessesByName("steam").Length>0;
            bool observed=FindBigPicture()!=IntPtr.Zero;
            int command=SteamModeCommand(mode,emergency,cfg.Steam,running,wasTv,session,observed||((mode==0||mode==3)&&observedBefore));
            Store.Log("Steam mode="+mode+" emergency="+emergency+" running="+running+" observed="+observed+" before="+observedBefore+" tracked="+session+" command="+command);
            if(command==0)return null;
            if(command>0){
                Report("Запуск Steam…");await Task.Delay(cfg.Delay*1000);
                if(emergencyQueued)return null;
                if(FindBigPicture()!=IntPtr.Zero){session=true;return null;}
                string error=TrySteam(true);if(error!=null)return error;
                session=true;return null;
            }
            Report("Выход из Steam Big Picture…");
            string closeError=TrySteam(false);
            if(closeError!=null)return closeError;
            // Wait for the Big Picture window to disappear; a successful URI launch alone is not confirmation.
            for(int i=0;i<16;i++){
                await Task.Delay(250);
                if(emergencyQueued&&!emergency)return null;
                if(i==7&&FindBigPicture()!=IntPtr.Zero){closeError=TrySteam(false);if(closeError!=null)return closeError;}
                if(FindBigPicture()==IntPtr.Zero&&FindSteam()!=IntPtr.Zero){
                    await Task.Delay(350);
                    if(FindBigPicture()==IntPtr.Zero&&FindSteam()!=IntPtr.Zero)break;
                }
            }
            if(FindBigPicture()!=IntPtr.Zero){Store.Log("Steam: Big Picture still present after close.");return "Steam: не удалось подтвердить выход из Big Picture.";}
            session=false;
            if(mode==0&&FindSteam()==IntPtr.Zero&&Process.GetProcessesByName("steam").Length>0){try{Launch("steam://open/main");Store.Log("Steam protocol: open/main");}catch(Exception ex){Store.Log("Steam open/main: "+ex.Message);}}
            Report("Восстановление обычного окна Steam…");
            bool restored=await RestoreSteamWindow(mode==0);
            if(mode==0&&!restored)return "Steam: обычное окно не найдено или не удалось восстановить.";
            return null;
        }
        void CaptureSteamWindow(){try{var h=FindSteam();if(h==IntPtr.Zero){steamPlacement=null;return;}var p=new WindowPlacement{Length=Marshal.SizeOf(typeof(WindowPlacement))};steamPlacement=GetWindowPlacement(h,ref p)?(WindowPlacement?)p:null;}catch{steamPlacement=null;}}
        internal static Rectangle SteamNormalBounds(Rectangle area,Size saved){
            // Preserve a reasonable previous size, not the maximized/full-screen state.
            int maxW=Math.Max(1,area.Width*4/5),maxH=Math.Max(1,area.Height*4/5);
            int w=Math.Min(maxW,saved.Width>=320?saved.Width:Math.Max(1,area.Width*3/4));
            int h=Math.Min(maxH,saved.Height>=240?saved.Height:Math.Max(1,area.Height*3/4));
            return new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
        }
        async Task<bool> RestoreSteamWindow(bool normalOnPc){
            var saved=steamPlacement;steamPlacement=null;
            if(!saved.HasValue&&!normalOnPc)return true;
            await Task.Delay(800);
            for(int i=0;i<18;i++){
                if(emergencyQueued)return false;
                await Task.Delay(350);
                if(FindBigPicture()!=IntPtr.Zero)continue;
                var h=FindSteam();if(h==IntPtr.Zero)continue;
                var area=Screen.PrimaryScreen.WorkingArea;
                if(normalOnPc){
                    var size=Size.Empty;
                    if(saved.HasValue){var n=saved.Value.Normal;size=new Size(Math.Max(0,n.Right-n.Left),Math.Max(0,n.Bottom-n.Top));}
                    var target=SteamNormalBounds(area,size);
                    // SW_SHOWNORMAL restores a maximized/minimized window; use screen
                    // coordinates for SetWindowPos instead of WINDOWPLACEMENT workspace coordinates.
                    ShowWindowAsync(h,1);
                    await Task.Delay(250);
                    if(emergencyQueued)return false;
                    if(FindSteam()!=h)continue;
                    bool requested=SetWindowPos(h,new IntPtr(-2),target.X,target.Y,target.Width,target.Height,0x4010|0x0200);
                    await Task.Delay(300);
                    if(emergencyQueued)return false;
                    NativeRect actual;
                    if(requested&&FindSteam()==h&&!IsZoomed(h)&&!IsIconic(h)&&GetWindowRect(h,out actual)){
                        var bounds=Rectangle.FromLTRB(actual.Left,actual.Top,actual.Right,actual.Bottom);
                        if(area.Contains(bounds)&&bounds.Width>0&&bounds.Height>0&&bounds.Width<area.Width&&bounds.Height<area.Height){
                            Store.Log("Steam desktop restored to normal window: "+bounds);return FindBigPicture()==IntPtr.Zero;
                        }
                    }
                    // Steam may still be recreating its desktop window after Big Picture.
                    continue;
                }
                var p=saved.Value;var rect=p.Normal;var original=new Rectangle(rect.Left,rect.Top,Math.Max(100,rect.Right-rect.Left),Math.Max(100,rect.Bottom-rect.Top));
                if(!Screen.AllScreens.Any(screen=>screen.WorkingArea.IntersectsWith(original))){int w=Math.Min(original.Width,area.Width),height=Math.Min(original.Height,area.Height);p.Normal=new NativeRect{Left=area.Left+10,Top=area.Top+10,Right=area.Left+10+w,Bottom=area.Top+10+height};}
                bool restored=SetWindowPlacement(h,ref p);Store.Log("Steam window placement restored="+restored);return restored;
            }
            if(normalOnPc)Store.Log("Steam desktop normal window could not be verified.");return false;
        }
        readonly HashSet<IntPtr> knownGameWindows=new HashSet<IntPtr>();bool gameWatch;
        IntPtr retryGame=IntPtr.Zero;DateTime retryUntil;
        bool IsSteamGameWindow(IntPtr h){
            if((!IsWindowVisible(h)&&!IsIconic(h))||String.IsNullOrEmpty(WindowTitle(h))||SteamWindow(h))return false;
            try{uint id;GetWindowThreadProcessId(h,out id);using(var p=Process.GetProcessById((int)id))return p.MainModule.FileName.IndexOf(@"\steamapps\common\",StringComparison.OrdinalIgnoreCase)>=0;}catch{return false;}
        }
        void BringGameForward(){
            IntPtr found=IntPtr.Zero;EnumWindows((h,l)=>{if(IsSteamGameWindow(h)){found=h;return false;}return true;},IntPtr.Zero);
            if(found==IntPtr.Zero){Report("Окно игры Steam не найдено.",true);return;}if(IsIconic(found))ShowWindowAsync(found,9);if(!SetForegroundWindow(found))Report("Windows ограничила перевод игры на передний план. Попробуйте Alt + Tab.",true);
        }
        void WatchGameWindows(){
            if(busy||!cfg.FocusGames)return;
            try{
                var active=Displays.Capture();
                if(tv==null||!active.Targets.Contains(tv.Targets[0])||!PrimaryMatches(active,tv.Targets[0])){gameWatch=false;knownGameWindows.Clear();retryGame=IntPtr.Zero;return;}
                if(quickMenu!=null&&!quickMenu.IsDisposed)return;
                var windows=new List<IntPtr>();EnumWindows((h,l)=>{if((IsWindowVisible(h)||IsIconic(h))&&!String.IsNullOrEmpty(WindowTitle(h))&&!SteamWindow(h)){try{uint id;GetWindowThreadProcessId(h,out id);using(var p=Process.GetProcessById((int)id)){var path=p.MainModule.FileName;if(path.IndexOf(@"\steamapps\common\",StringComparison.OrdinalIgnoreCase)>=0)windows.Add(h);}}catch{}}return true;},IntPtr.Zero);
                knownGameWindows.RemoveWhere(h=>!windows.Contains(h));
                var foreground=GetForegroundWindow();
                if(retryGame!=IntPtr.Zero){var h=retryGame;retryGame=IntPtr.Zero;if(DateTime.UtcNow<=retryUntil&&windows.Contains(h)&&SteamWindow(foreground)){if(IsIconic(h))ShowWindowAsync(h,9);SetForegroundWindow(h);Store.Log("One retry of game focus: "+WindowTitle(h));}}
                bool canFocus=SteamWindow(foreground)||foreground==Handle||foreground==IntPtr.Zero;
                foreach(var h in windows){if(knownGameWindows.Contains(h))continue;if(!gameWatch&&!canFocus){knownGameWindows.Add(h);continue;}if(!canFocus&&foreground!=h){knownGameWindows.Add(h);continue;}
                    knownGameWindows.Add(h);if(IsIconic(h))ShowWindowAsync(h,9);if(foreground!=h){SetForegroundWindow(h);retryGame=h;retryUntil=DateTime.UtcNow.AddSeconds(5);}Store.Log("Game window focus requested: "+WindowTitle(h));}
                gameWatch=true;
            }catch(Exception e){Store.Log("Game focus: "+e.Message);}
        }
    }
}
