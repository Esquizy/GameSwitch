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
        readonly List<Button> buttons=new List<Button>();int selected;
        public QuickMenu(string[] labels,Action<int> action){
            Text="GameSwitch · Быстрое меню";BackColor=Theme.Bg;ForeColor=Theme.Ink;Font=Theme.Font(12);FormBorderStyle=FormBorderStyle.None;TopMost=true;ShowInTaskbar=false;KeyPreview=true;
            var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(23),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
            flow.Controls.Add(Theme.Label("Быстрое меню",22,true));flow.Controls.Add(Theme.Label("↑ ↓  Выбор   ·   A / ×  ОК   ·   B / ○  Назад",10,false,Theme.Sub));
            for(int i=0;i<labels.Length;i++){int j=i;var b=Theme.Button(labels[i]);b.Width=365;b.Height=41;b.Click+=(s,e)=>{Close();action(j);};buttons.Add(b);flow.Controls.Add(b);}
            Controls.Add(flow);ClientSize=new Size(420,Math.Min(620,110+labels.Length*48));StartPosition=FormStartPosition.Manual;var area=Screen.PrimaryScreen.WorkingArea;Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            Shown+=(s,e)=>Highlight();KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape){Close();e.Handled=true;}else if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){Navigate(e.KeyCode==Keys.Up?1:2);e.Handled=true;}else if(e.KeyCode==Keys.Enter){Navigate(3);e.Handled=true;}};
        }
        void Highlight(){for(int i=0;i<buttons.Count;i++){buttons[i].BackColor=i==selected?Theme.Accent:Theme.Panel;buttons[i].ForeColor=i==selected?Theme.Bg:Theme.Ink;}buttons[selected].Focus();}
        public void Navigate(int n){if(IsDisposed)return;if(n==4){Close();return;}if(n==3){buttons[selected].PerformClick();return;}selected=(selected+(n==1?-1:1)+buttons.Count)%buttons.Count;Highlight();}
    }
    internal sealed class ProfileBackup {
        public Config Settings {get;set;}
        public string[] PcScreens {get;set;}
        public string[] TvScreens {get;set;}
        public Dictionary<string,string> AudioNames {get;set;}
        public int Format {get;set;}
    }
    internal sealed partial class MainForm {
        Label emergencyHint;DarkCombo closeChoice;
        FlowLayoutPanel sideNav;ToolTip settingsTips;QuickMenu quickMenu;
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h,int m,IntPtr w,IntPtr l);
        void AddTitleBar(){
            FormBorderStyle=FormBorderStyle.None;
            var bar=new Panel{Dock=DockStyle.Top,Height=37,BackColor=Theme.Panel};
            var label=Theme.Label("GameSwitch   ·   DEV",10,true,Theme.Sub);label.Location=new Point(14,9);bar.Controls.Add(label);
            Action maximize=()=>{if(WindowState==FormWindowState.Maximized)WindowState=FormWindowState.Normal;else{MaximizedBounds=Screen.FromControl(this).WorkingArea;WindowState=FormWindowState.Maximized;}};
            Action<Control> drag=c=>{c.MouseDown+=(o,e)=>{if(e.Button==MouseButtons.Left&&WindowState!=FormWindowState.Maximized){ReleaseCapture();SendMessage(Handle,0xA1,new IntPtr(2),IntPtr.Zero);}};c.DoubleClick+=(o,e)=>maximize();};
            drag(bar);drag(label);
            string[] glyphs={"×","□","−"};Action[] commands={Close,maximize,()=>WindowState=FormWindowState.Minimized};
            for(int i=0;i<3;i++){int j=i;var b=Theme.Button(glyphs[i]);b.Dock=DockStyle.Right;b.Width=47;b.Height=37;b.Margin=new Padding(0);b.FlatAppearance.BorderSize=0;b.Font=Theme.Font(14);if(i==0)b.FlatAppearance.MouseOverBackColor=Color.FromArgb(150,53,64);b.Click+=(o,e)=>commands[j]();bar.Controls.Add(b);}
            Controls.Add(bar);bar.BringToFront();
        }
        void ResizeHit(ref Message m){
            if(m.Msg!=0x84||WindowState==FormWindowState.Maximized||m.Result.ToInt32()!=1)return;
            long l=m.LParam.ToInt64();var p=PointToClient(new Point((short)(l&65535),(short)((l>>16)&65535)));bool left=p.X<6,right=p.X>=ClientSize.Width-6,top=p.Y<6,bottom=p.Y>=ClientSize.Height-6;
            int hit=top?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:right?11:1;m.Result=new IntPtr(hit);
        }
        void ClosingChoice(object sender,FormClosingEventArgs e){
            if(e.CloseReason!=CloseReason.UserClosing||exit)return;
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
        void AddSettingsNav(){
            sideNav=new FlowLayoutPanel{Dock=DockStyle.Left,Width=155,Padding=new Padding(0,0,10,0),FlowDirection=FlowDirection.TopDown,WrapContents=false,BackColor=Theme.Bg};
            settingsTips=new ToolTip{OwnerDraw=true,AutoPopDelay=10000,InitialDelay=350};
            settingsTips.Popup+=(s,e)=>{e.ToolTipSize=new Size(Math.Min(420,TextRenderer.MeasureText(settingsTips.GetToolTip(e.AssociatedControl),Theme.Font(10)).Width+24),50);};
            settingsTips.Draw+=(s,e)=>{e.Graphics.Clear(Theme.Panel);using(var p=new Pen(Theme.Edge))e.Graphics.DrawRectangle(p,0,0,e.Bounds.Width-1,e.Bounds.Height-1);TextRenderer.DrawText(e.Graphics,e.ToolTipText,Theme.Font(10),new Rectangle(9,4,e.Bounds.Width-18,e.Bounds.Height-8),Theme.Ink,TextFormatFlags.WordBreak|TextFormatFlags.VerticalCenter);};
            settings.Controls.Add(sideNav);sideNav.BringToFront();
        }
        void AddSectionLink(string title,Control anchor){
            var b=Theme.Button(title);b.Width=143;b.Height=35;b.TextAlign=ContentAlignment.MiddleLeft;b.Click+=(s,e)=>settingsScroll.SetValue(anchor.Top-5);sideNav.Controls.Add(b);
        }
        string HelpFor(string name){
            if(name.Contains("удержания"))return "Сколько секунд удерживать комбинацию, чтобы случайно не переключить экран.";
            if(name.Contains("Steam"))return "Пауза после смены дисплея перед запуском Big Picture.";
            if(name.Contains("Аварийный"))return "Возвращает мониторы ПК, даже если проверка изображения не завершилась.";
            if(name.Contains("микрофон"))return "Авто ищет микрофон гарнитуры; можно оставить текущий или выбрать вручную.";
            return "Настройте «"+name+"» для выбранного действия; затем сохраните настройки.";
        }
        void AddSaveBar(Button save){var panel=new Panel{Dock=DockStyle.Bottom,Height=48,BackColor=Theme.Bg};save.Dock=DockStyle.Left;panel.Controls.Add(save);settings.Controls.Add(panel);panel.BringToFront();}
        void AddCloseSetting(){closeChoice=AudioCombo();closeChoice.Items.Add("Спрашивать каждый раз");closeChoice.Items.Add("Свернуть в трей");closeChoice.Items.Add("Выйти");closeChoice.SelectedIndex=cfg.CloseAction;Line("При закрытии окна",closeChoice);}
        void ShowChanges(){
            using(var form=new Form{Text="GameSwitch · Список изменений",BackColor=Theme.Bg,ForeColor=Theme.Ink,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(700,600),MinimumSize=new Size(450,400)}){
                var text=new RichTextBox{Dock=DockStyle.Fill,ReadOnly=true,BackColor=Theme.Bg,ForeColor=Theme.Ink,Font=Theme.Font(11),BorderStyle=BorderStyle.None};
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("GameSwitch.Changelog"))using(var reader=new StreamReader(stream)){foreach(var line in reader.ReadToEnd().Split('\n')){text.SelectionColor=line.StartsWith("#")?Theme.Accent:Theme.Ink;text.SelectionFont=Theme.Font(line.StartsWith("##")?15:11,line.StartsWith("#"));text.AppendText(line.TrimStart('#',' ').TrimEnd('\r')+Environment.NewLine);}}
                form.Controls.Add(text);form.ShowDialog(this);
            }
        }
        void Emergency(){if(quickMenu!=null&&!quickMenu.IsDisposed)quickMenu.Close();if(confirm!=null){emergencyQueued=true;confirm.DialogResult=DialogResult.Cancel;confirm.Close();}else if(busy)emergencyQueued=true;else BeginInvoke(new Action(()=>RunMode(0,true)));}
        void ShowQuickMenu(){
            if(busy)return;if(quickMenu!=null&&!quickMenu.IsDisposed){quickMenu.Close();return;}
            var names=new[]{"Режим ПК","ТВ + наушники","ТВ + динамики","Переключить звук","Микрофон: настройки","Steam Big Picture","Аварийный возврат","Закрыть меню"};
            quickMenu=new QuickMenu(names,i=>{if(i<3)RunMode(i,false);else if(i==3)ToggleAudio();else if(i==4){ShowWindow();EditProfileAudio(ActiveMode());}else if(i==5)TrySteam(true);else if(i==6)Emergency();});
            if(controllers!=null)controllers.ResetMenu();quickMenu.FormClosed+=(s,e)=>{quickMenu=null;if(controllers!=null)controllers.Reset();};quickMenu.Show();quickMenu.Activate();
        }
        int ActiveMode(){try{return Displays.Capture().SameTargets(tv)?cfg.LastTvMode:0;}catch{return 0;}}
        string OutputFor(int mode){return cfg.Outputs[mode]??(mode==2?cfg.TvAudio:cfg.Headphones);}
        void EditProfileAudio(int mode){
            if(busy)return;try{
                var outputs=Audio.List();var inputs=Audio.List(1);string currentMic=null;try{currentMic=Audio.Default(1).Id;}catch{}
                using(var form=new Form{Text="GameSwitch · "+cards[mode].Title,StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(590,280),FormBorderStyle=FormBorderStyle.FixedDialog,BackColor=Theme.Bg,ForeColor=Theme.Ink,MaximizeBox=false,MinimizeBox=false}){
                    var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20)};
                    flow.Controls.Add(Theme.Label(cards[mode].Title,19,true));flow.Controls.Add(Theme.Label("Устройство воспроизведения",10,true));
                    var output=AudioCombo();output.Width=540;output.Items.Add(new AudioDevice{Id="inherit",Name="Как в общих настройках",State=1});
                    foreach(var d in outputs.Where(x=>x.State==1||x.Id==OutputFor(mode)))output.Items.Add(d);output.SelectedIndex=0;
                    for(int i=1;i<output.Items.Count;i++)if(((AudioDevice)output.Items[i]).Id==cfg.Outputs[mode])output.SelectedIndex=i;
                    flow.Controls.Add(output);flow.Controls.Add(Theme.Label("Микрофон",10,true));var input=AudioCombo();input.Width=540;
                    AudioHints.FillMic(input,inputs,cfg.Microphones[mode],AudioHints.GuessMic(inputs,outputs.FirstOrDefault(x=>x.Id==cfg.Headphones),currentMic),false);flow.Controls.Add(input);
                    var row=new FlowLayoutPanel{Width=540,Height=52,Margin=new Padding(0,12,0,0)};var save=Theme.Button("Сохранить",true);save.Width=160;save.DialogResult=DialogResult.OK;var cancel=Theme.Button("Отмена");cancel.Width=125;cancel.DialogResult=DialogResult.Cancel;row.Controls.Add(save);row.Controls.Add(cancel);flow.Controls.Add(row);form.Controls.Add(flow);form.AcceptButton=save;form.CancelButton=cancel;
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
            Section("Профили и журнал","Экспорт переносит настройки и названия устройств. Импорт повторно проверяет экраны и аудио.");
            var ex=Theme.Button("Экспорт профилей");ex.Width=235;ex.Click+=(s,e)=>ExportProfiles();settingsFlow.Controls.Add(ex);
            var im=Theme.Button("Импорт профилей");im.Width=235;im.Click+=(s,e)=>ImportProfiles();settingsFlow.Controls.Add(im);
            var log=Theme.Button("Журнал переключений");log.Width=235;log.Click+=(s,e)=>{try{string path=Path.Combine(Store.Root,"GameSwitch.log");if(File.Exists(path))Launch(path);else Report("Журнал пока пуст.");}catch(Exception err){Report(err.Message,true);}};settingsFlow.Controls.Add(log);
            var preview=Theme.Button("Предпросмотр профилей");preview.Width=235;preview.Click+=(s,e)=>{try{var screens=Discovery.Detect();MessageBox.Show(this,"ПК: "+ScreenDetails(pc,screens)+"\nТВ: "+ScreenDetails(tv,screens)+"\n\n"+String.Join("\n",cards.Take(3).Select(c=>c.Title+": "+c.AudioText+"; "+c.MicText)),"Профили GameSwitch");}catch(Exception err){Report(err.Message,true);}};settingsFlow.Controls.Add(preview);
            var test=Theme.Button("Проверить текущий звук");test.Width=235;test.Click+=(s,e)=>{System.Media.SystemSounds.Asterisk.Play();Report("Тест текущего устройства Windows.");};settingsFlow.Controls.Add(test);
        }
        string[] Names(DisplayProfile p,List<ScreenTarget> screens){if(p==null)return new string[0];return p.Targets.Select(id=>{var t=screens.FirstOrDefault(x=>x.Id==id);return t==null?null:t.Name;}).ToArray();}
        void ExportProfiles(){
            if(busy)return;try{var screens=Discovery.Detect();var b=new ProfileBackup{Format=1,Settings=cfg,PcScreens=Names(pc,screens),TvScreens=Names(tv,screens),AudioNames=Audio.List().Concat(Audio.List(1)).GroupBy(x=>x.Id).ToDictionary(x=>x.Key,x=>x.First().Name)};
                using(var dialog=new SaveFileDialog{Filter="GameSwitch (*.gsbackup)|*.gsbackup",FileName="GameSwitch.gsbackup"})if(dialog.ShowDialog(this)==DialogResult.OK){File.WriteAllText(dialog.FileName,new JavaScriptSerializer().Serialize(b));Report("Профили экспортированы.");}
            }catch(Exception ex){Report(ex.Message,true);}
        }
        List<ScreenTarget> Resolve(string[] names,List<ScreenTarget> screens){
            if(names==null||names.Length==0)return null;var result=new List<ScreenTarget>();foreach(string name in names){var matches=screens.Where(x=>x.Name==name).ToList();if(matches.Count!=1||result.Contains(matches[0]))return null;result.Add(matches[0]);}return result;
        }
        string Remap(string id,List<AudioDevice> available,Dictionary<string,string> names){
            if(String.IsNullOrEmpty(id)||id=="auto"||id=="keep")return id;
            if(available.Any(x=>x.Id==id))return id;string name;if(names!=null&&names.TryGetValue(id,out name)){var matches=available.Where(x=>x.Name==name).ToList();if(matches.Count==1)return matches[0].Id;}return null;
        }
        void ImportProfiles(){
            if(busy)return;try{using(var dialog=new OpenFileDialog{Filter="GameSwitch (*.gsbackup)|*.gsbackup"}){if(dialog.ShowDialog(this)!=DialogResult.OK)return;if(new FileInfo(dialog.FileName).Length>1024*1024)throw new InvalidDataException("Слишком большой файл.");
                var data=new JavaScriptSerializer().Deserialize<ProfileBackup>(File.ReadAllText(dialog.FileName));if(data==null||data.Format!=1||data.Settings==null)throw new InvalidDataException("Неверный формат.");
                var next=data.Settings;Store.Normalize(next);if(next.Keys.Distinct().Count()!=7||next.Keys.Any(k=>(k&65535)==0||(k>>16)>15))throw new InvalidDataException("Некорректные хоткеи.");
                var screens=Discovery.Detect();var p=Resolve(data.PcScreens,screens);var t=Resolve(data.TvScreens,screens);
                bool resolved=p!=null&&t!=null&&t.Count==1&&!p.Intersect(t).Any();
                var outputs=Audio.List();var inputs=Audio.List(1);next.Headphones=Remap(next.Headphones,outputs,data.AudioNames);next.TvAudio=Remap(next.TvAudio,outputs,data.AudioNames);
                for(int i=0;i<3;i++){next.Outputs[i]=Remap(next.Outputs[i],outputs,data.AudioNames);next.Microphones[i]=Remap(next.Microphones[i],inputs,data.AudioNames)??"auto";}
                string warning=resolved?"Экраны найдены по названиям. Разрешение и частота будут повторно проверены.":"Экраны не найдены однозначно: текущие профили дисплеев сохранены. Настройте их вручную.";
                if(MessageBox.Show(this,warning+"\nАудио сопоставлено по ID или названию. Ненайденные устройства оставлены на автовыборе. Импортировать?","Импорт",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
                next.Startup=cfg.Startup;next.PcTrusted=cfg.PcTrusted;next.TvTrusted=cfg.TvTrusted;
                if(resolved){var now=Displays.Capture();var np=Discovery.Profile(p,now);var nt=Discovery.Profile(t,now);np.Save(Store.Pc);nt.Save(Store.Tv);pc=np;tv=nt;next.PcTrusted=false;next.TvTrusted=false;next.TvName=t[0].Name;}
                else next.TvName=cfg.TvName;
                string error=BindHotkeys(next.Keys);if(error!=null){next.Keys=cfg.Keys;BindHotkeys(next.Keys);Report(error,true);}
                cfg=next;Store.Save(cfg);
                for(int i=0;i<7;i++){fields[i].Value=cfg.Keys[i];fields[i].Text=KeyField.Format(cfg.Keys[i]);}
                headphones.SelectedIndex=-1;tvAudio.SelectedIndex=-1;foreach(var combo in microphones)combo.SelectedIndex=-1;LoadAudio(false);padEnabled.Checked=cfg.PadEnabled;padHold.Value=cfg.PadHoldMs;delay.Value=cfg.Delay;steam.Checked=cfg.Steam;trayCheck.Checked=cfg.Tray;updateCheck.Checked=cfg.AutoUpdate;closeChoice.SelectedIndex=cfg.CloseAction;UpdatePadButtons();UpdateProfileLabels();RefreshState();Report("Импорт завершён. "+warning);
            }}catch(Exception ex){Report(ex.Message,true);}
        }
    }
}
