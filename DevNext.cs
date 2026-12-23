using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Web.Script.Serialization;

namespace GameSwitch {
    internal sealed class HolidayPanel : IDisposable {
        readonly Form host;readonly Func<bool> enabled;readonly Timer animation;
        readonly HashSet<Control> watched=new HashSet<Control>();
        readonly Random random=new Random(24);
        readonly float[] x=new float[88],y=new float[88],speed=new float[88];
        bool active,disposed;
        public static bool InSeason(DateTime now){return (now.Month==12&&now.Day>=20)||(now.Month==1&&now.Day<=14);}
        public HolidayPanel(Form window,Func<bool> enabled){
            host=window;this.enabled=enabled;
            for(int i=0;i<x.Length;i++){x[i]=(float)random.NextDouble();y[i]=(float)random.NextDouble();speed[i]=0.0015f+(float)random.NextDouble()*0.003f;}
            animation=new Timer{Interval=85};animation.Tick+=(s,e)=>Tick();
            Watch(host);host.VisibleChanged+=VisibilityChanged;host.Resize+=VisibilityChanged;RefreshEnabled();
        }
        void VisibilityChanged(object sender,EventArgs e){RefreshEnabled();}
        void Watch(Control c){
            if(!watched.Add(c))return;
            c.ControlAdded+=Added;c.Disposed+=Removed;
            if(c is Form||c is Panel)c.Paint+=PaintBackground;
            foreach(Control child in c.Controls)Watch(child);
        }
        void Added(object sender,ControlEventArgs e){Watch(e.Control);}
        void Removed(object sender,EventArgs e){var c=(Control)sender;c.ControlAdded-=Added;c.Disposed-=Removed;c.Paint-=PaintBackground;watched.Remove(c);}
        bool Surface(Control c){return (c is Form||c is Panel)&&c.BackColor==Theme.Bg&&!c.IsDisposed&&c.Visible&&c.IsHandleCreated;}
        void InvalidateBackgrounds(){foreach(var c in watched.ToArray())if(Surface(c))c.Invalidate(false);}
        public void RefreshEnabled(){
            if(disposed)return;bool next=enabled()&&InSeason(DateTime.Now)&&host.Visible&&host.WindowState!=FormWindowState.Minimized;
            if(next==active)return;active=next;if(active)animation.Start();else animation.Stop();InvalidateBackgrounds();
        }
        void Tick(){
            RefreshEnabled();if(!active)return;
            for(int i=0;i<y.Length;i++){y[i]+=speed[i];if(y[i]>1){y[i]=0;x[i]=(float)random.NextDouble();}}
            InvalidateBackgrounds();
        }
        internal static Rectangle SnowBounds(Rectangle r){r.Inflate(2,2);return r;}
        void PaintBackground(object sender,PaintEventArgs e){
            var surface=(Control)sender;if(!active||!Surface(surface)||host.ClientSize.Width<1||host.ClientSize.Height<1)return;
            var origin=host.PointToClient(surface.PointToScreen(Point.Empty));var g=e.Graphics;var state=g.Save();
            try{
                // Each panel paints its own empty area; never paint over a child, including labels.
                foreach(Control child in surface.Controls)if(child.Visible)g.ExcludeClip(SnowBounds(child.Bounds));
                g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using(var brush=new SolidBrush(Color.FromArgb(110,185,221,248)))
                    for(int i=0;i<x.Length;i++){float px=x[i]*host.ClientSize.Width-origin.X,py=y[i]*host.ClientSize.Height-origin.Y;float size=2+i%4;if(px>=-size&&py>=-size&&px<surface.Width&&py<surface.Height)g.FillEllipse(brush,px,py,size,size);}
            }finally{g.Restore(state);}
        }
        public void Dispose(){
            if(disposed)return;disposed=true;animation.Stop();animation.Dispose();host.VisibleChanged-=VisibilityChanged;host.Resize-=VisibilityChanged;
            foreach(var c in watched.ToArray())Removed(c,EventArgs.Empty);
        }
    }
    internal sealed class PortableMode {
        public string Name {get;set;}
        public string[] Screens {get;set;}
        public string Primary {get;set;}
        public string Output {get;set;}
        public string Mic {get;set;}
        public int Key {get;set;}
    }
    internal sealed class PortableSettings {
        public int Format {get;set;}
        public Config Settings {get;set;}
        public int MonitorCount {get;set;}
        public PortableMode Combined {get;set;}
        public List<PortableMode> Custom {get;set;}
    }
    internal sealed partial class MainForm {
        HolidayPanel holiday;CheckBox extraModesCheck,holidayCheck;DarkSlider startupDelayChoice;
        bool testingController;
        string lastInventory;
        void LogInventory(List<ScreenTarget> screens,List<AudioDevice> outputs,List<AudioDevice> inputs){
            if(!VersionInfo.IsDev)return;
            var lines=screens.Select(x=>"Screen "+x.Id+" "+x.Name+" "+x.Connector+" model="+x.Model+" active="+x.Active)
                .Concat(outputs.Select(x=>"Output "+x.Id+" "+x.Name+" state="+x.State))
                .Concat(inputs.Select(x=>"Input "+x.Id+" "+x.Name+" state="+x.State)).OrderBy(x=>x).ToArray();
            string inventory=String.Join("\n",lines);
            if(lastInventory==inventory)return;lastInventory=inventory;Store.Log("Device inventory:\n"+inventory);
        }
        void AddDevDiagnostics(){
            if(VersionInfo.ControllerIsolation){
                var isolation=Theme.Button("Компоненты геймпада");isolation.Width=275;isolation.Click+=(s,e)=>ShowIsolationSettings();settingsFlow.Controls.Add(isolation);
            }
            if(!VersionInfo.IsDev)return;
            var gamepad=Theme.Button("Тестирование геймпада");gamepad.Width=275;gamepad.Click+=(s,e)=>ShowControllerTest();settingsFlow.Controls.Add(gamepad);
            var export=Theme.Button("Экспорт диагностики");export.Width=235;export.Click+=(s,e)=>ExportLogs();settingsFlow.Controls.Add(export);
            var bring=Theme.Button("Вывести игру на передний план");bring.Width=330;bring.Click+=(s,e)=>BringGameForward();settingsFlow.Controls.Add(bring);
        }
        void ExportLogs(){
            try{
                using(var dialog=new SaveFileDialog{Filter="Текстовый журнал (*.txt)|*.txt",FileName="GameSwitch-DEV-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".txt"}){
                    if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                    var sb=new StringBuilder("GameSwitch "+VersionInfo.Display+"\r\nWindows "+Environment.OSVersion+"\r\n");
                    foreach(string name in new[]{"GameSwitch.log.old","GameSwitch.log"}){string path=Path.Combine(Store.Root,name);if(File.Exists(path))using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var reader=new StreamReader(stream))sb.AppendLine(reader.ReadToEnd());}
                    sb.AppendLine("Диагностика перехвата геймпада (последние события):\r\n"+PadDiagnostics.Snapshot());
                    if(controllers!=null)sb.AppendLine("Последний тест геймпада:\r\n"+controllers.TestTrace);
                    File.WriteAllText(dialog.FileName,sb.ToString(),Encoding.UTF8);Report("Журнал DEV экспортирован.");
                }
            }catch(Exception ex){Report(ex.Message,true);}
        }
        void ShowControllerTest(){
            if(busy||controllers==null||testingController)return;
            testingController=true;padLearn=-1;controllers.Reset();controllers.StartTest();PauseOrdinaryHotkeys();Store.Log("Controller test started (only gamepad reports)");
            try{
                using(var f=new Form{Text="GameSwitch DEV · Тест геймпада",ClientSize=new Size(780,550),MinimumSize=new Size(650,450),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Bg,ForeColor=Theme.Ink})
                using(var timer=new Timer{Interval=120}){
                    var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),ColumnCount=1,RowCount=6};
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute,42));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,53));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,48));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,50));
                    layout.Controls.Add(Theme.Label("Тест дополнительных кнопок",18,true),0,0);
                    var hint=Theme.Label("Нажимай C, Z, M1–M4 по одной и отпускай. Обычные хоткеи временно отключены. Если сигнал не меняется — Windows может не видеть эту кнопку отдельно.",10,false,Theme.Sub);hint.AutoSize=false;hint.Dock=DockStyle.Fill;layout.Controls.Add(hint,0,1);
                    var live=Theme.Label("Ожидание…",11,true);live.Dock=DockStyle.Fill;live.AutoSize=false;layout.Controls.Add(live,0,2);
                    var trace=new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=new Font("Consolas",10)};layout.Controls.Add(trace,0,3);
                    var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill};var clear=Theme.Button("Очистить тест");clear.Width=160;clear.Click+=(s,e)=>controllers.StartTest();buttons.Controls.Add(clear);var save=Theme.Button("Экспорт логов");save.Width=160;save.Click+=(s,e)=>ExportLogs();buttons.Controls.Add(save);var close=Theme.Button("Закрыть");close.Width=120;close.Click+=(s,e)=>f.Close();buttons.Controls.Add(close);layout.Controls.Add(buttons,0,5);
                    var assignRow=new FlowLayoutPanel{Dock=DockStyle.Fill,WrapContents=false};
                    var assign=Theme.Button("Назначить кнопку",true);assign.Width=190;assign.Enabled=false;assign.Click+=(s,e)=>{var b=controllers.LastTestButton;if(b!=null)EditPadRemap(f,b);};assignRow.Controls.Add(assign);
                    var mappings=Theme.Button("Мои назначения");mappings.Width=180;mappings.Click+=(s,e)=>ShowPadRemaps(f);assignRow.Controls.Add(mappings);
                    var capture=Theme.Label("Нажмите кнопку…",9,false,Theme.Sub);capture.AutoSize=false;capture.Width=310;capture.Height=34;capture.AutoEllipsis=true;assignRow.Controls.Add(capture);layout.Controls.Add(assignRow,0,4);f.Controls.Add(layout);
                    timer.Tick+=(s,e)=>{live.Text=controllers.Status+"\n"+controllers.LiveButtons;var b=controllers.LastTestButton;assign.Enabled=b!=null;capture.Text=b==null?"Нажмите кнопку…":"Сигнал: "+ControllerInput.Caption(b)+" · 0x"+b.Mask;mappings.Text="Мои назначения ("+cfg.Remaps.Count+")";string next=controllers.TestTrace;if(trace.Text!=next){trace.Text=next;trace.SelectionStart=trace.TextLength;trace.ScrollToCaret();}};timer.Start();f.ShowDialog(this);
                }
            }finally{controllers.Testing=false;controllers.Reset();testingController=false;ResumeOrdinaryHotkeys();Store.Log("Controller test ended");}
        }
        void EditPadRemap(Form owner,PadBinding binding){
            if(cfg.Pads.Any(b=>ControllerInput.Matches(b,binding.Device,binding.Buttons))){MessageBox.Show(owner,"Эта кнопка уже назначена обычному хоткею. Сначала освободите его.");return;}
            var previous=cfg.Remaps.FirstOrDefault(m=>ControllerInput.Matches(m.Binding,binding.Device,binding.Buttons));
            using(var f=new Form{Text="GameSwitch DEV · Назначение кнопки",ClientSize=new Size(490,300),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Bg,ForeColor=Theme.Ink,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
                var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),FlowDirection=FlowDirection.TopDown,WrapContents=false};
                flow.Controls.Add(Theme.Label(ControllerInput.Caption(binding)+" · 0x"+binding.Mask,14,true));
                var hint=Theme.Label("Клавиша отправляется в активное приложение один раз за нажатие. Действия GameSwitch — после установленного удержания. Исходная кнопка не блокируется.",10,false,Theme.Sub);hint.MaximumSize=new Size(450,0);flow.Controls.Add(hint);
                var action=new DarkCombo{Width=440};action.Items.Add("Клавиша клавиатуры");foreach(var name in PadRemap.Names)action.Items.Add(name);action.SelectedIndex=previous==null?0:previous.Action+1;flow.Controls.Add(action);
                int key=previous==null?0:previous.Key;var keyBox=new RemapKeyButton{Text=key==0?"Нажмите здесь и выберите клавишу":((Keys)key).ToString(),Width=440,Height=37,BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=Theme.Font(10,true),FlatStyle=FlatStyle.Flat};keyBox.FlatAppearance.BorderColor=Theme.Accent;keyBox.Captured+=k=>{key=k;keyBox.Text=((Keys)k).ToString();};keyBox.KeyDown+=(s,e)=>{if(e.KeyCode!=Keys.Tab){key=(int)e.KeyCode;keyBox.Text=e.KeyCode.ToString();e.SuppressKeyPress=true;}};flow.Controls.Add(keyBox);
                action.SelectedIndexChanged+=(s,e)=>keyBox.Enabled=action.SelectedIndex==0;keyBox.Enabled=action.SelectedIndex==0;
                var row=new FlowLayoutPanel{Width=450,Height=46,WrapContents=false};var ok=Theme.Button("Сохранить",true);ok.Width=140;ok.Click+=(s,e)=>{
                    var m=new PadRemap{Binding=binding,Key=key,Action=action.SelectedIndex-1};
                    if(!PadRemap.Valid(m)){MessageBox.Show(f,"Выберите клавишу или действие.");return;}
                    if(previous==null&&cfg.Remaps.Count>=32){MessageBox.Show(f,"Достигнут предел назначений (32).");return;}
                    var old=cfg.Remaps.ToList();try{if(previous!=null)cfg.Remaps.Remove(previous);cfg.Remaps.Add(m);Store.Save(cfg);f.DialogResult=DialogResult.OK;}catch(Exception ex){cfg.Remaps=old;MessageBox.Show(f,ex.Message);}
                };row.Controls.Add(ok);var cancel=Theme.Button("Отмена");cancel.Width=120;cancel.DialogResult=DialogResult.Cancel;row.Controls.Add(cancel);flow.Controls.Add(row);f.Controls.Add(flow);f.ShowDialog(owner);
            }
        }
        void ShowPadRemaps(Form owner){
            using(var f=new Form{Text="GameSwitch DEV · Назначения",ClientSize=new Size(540,370),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Bg,ForeColor=Theme.Ink}){
                var list=new ListBox{Dock=DockStyle.Fill,BackColor=Theme.Panel,ForeColor=Theme.Ink,BorderStyle=BorderStyle.None,Font=Theme.Font(10)};
                Action refreshList=()=>{list.Items.Clear();foreach(var m in cfg.Remaps)list.Items.Add(m);};refreshList();
                var row=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=49,Padding=new Padding(8,5,0,0)};var edit=Theme.Button("Изменить");edit.Width=130;edit.Click+=(s,e)=>{var m=list.SelectedItem as PadRemap;if(m!=null){EditPadRemap(f,m.Binding);refreshList();}};row.Controls.Add(edit);
                var remove=Theme.Button("Удалить");remove.Width=130;remove.Click+=(s,e)=>{var m=list.SelectedItem as PadRemap;if(m==null)return;var old=cfg.Remaps.ToList();try{cfg.Remaps.Remove(m);Store.Save(cfg);refreshList();}catch(Exception ex){cfg.Remaps=old;MessageBox.Show(f,ex.Message);}};row.Controls.Add(remove);
                var close=Theme.Button("Закрыть");close.Width=130;close.Click+=(s,e)=>f.Close();row.Controls.Add(close);f.Controls.Add(list);f.Controls.Add(row);f.ShowDialog(owner);
            }
        }
        static string PortableAudio(string id,Config cfg,List<AudioDevice> devices,bool mic){
            if(String.IsNullOrEmpty(id)||id=="auto"||id=="keep")return id;
            if(!mic&&id==cfg.Headphones)return "@pc";
            if(!mic&&id==cfg.TvAudio)return "@tv";
            var found=devices.FirstOrDefault(x=>x.Id==id);
            return found==null?(mic?"auto":null):"name:"+found.Name;
        }
        static PortableMode PortableFrom(string title,DisplayProfile p,string primary,string output,string mic,int key,Dictionary<string,string> roles){
            if(p==null)return null;
            if(p.Targets.Any(id=>!roles.ContainsKey(id)))throw new InvalidOperationException("Профиль "+title+" содержит экран вне ролей ПК/ТВ. Добавьте его к ПК или перенастройте профиль перед экспортом.");
            return new PortableMode{Name=title,Screens=p.Targets.Select(id=>roles[id]).ToArray(),Primary=primary!=null&&roles.ContainsKey(primary)?roles[primary]:null,Output=output,Mic=mic,Key=key};
        }
        void ExportPortable(){
            if(busy)return;
            try{
                var ser=new JavaScriptSerializer();var copy=ser.Deserialize<Config>(ser.Serialize(cfg));
                var outputs=Audio.List();var inputs=Audio.List(1);
                var roles=new Dictionary<string,string>();if(pc!=null)for(int i=0;i<pc.Targets.Length;i++)roles[pc.Targets[i]]="pc"+(i+1);
                if(tv!=null&&tv.Count==1)roles[tv.Targets[0]]="tv";
                var data=new PortableSettings{Format=2,Settings=copy,MonitorCount=pc==null?0:pc.Count,Custom=new List<PortableMode>()};
                data.Combined=PortableFrom("ПК + ТВ",combined,cfg.CombinedPrimary,null,null,0,roles);
                foreach(var c in cfg.CustomProfiles)data.Custom.Add(PortableFrom(c.Name,c.Snapshot(),c.Primary,PortableAudio(c.Output,cfg,outputs,false),PortableAudio(c.Mic,cfg,inputs,true),c.Key,roles));
                for(int i=0;i<4;i++){copy.Outputs[i]=PortableAudio(cfg.Outputs[i],cfg,outputs,false);copy.Microphones[i]=PortableAudio(cfg.Microphones[i],cfg,inputs,true)??"auto";}
                copy.CustomProfiles.Clear();copy.TvIdentity=null;copy.TvName=null;copy.CombinedPrimary=null;copy.Headphones=null;copy.TvAudio=null;copy.PcTrusted=copy.TvTrusted=copy.CombinedTrusted=false;copy.Startup=false;copy.LastUpdateCheckUtc=copy.LastUpdateResult=copy.LastNotifiedTag=null;
                using(var dialog=new SaveFileDialog{Filter="GameSwitch (*.gameswitch)|*.gameswitch",FileName="MySetup.gameswitch"})if(dialog.ShowDialog(this)==DialogResult.OK){File.WriteAllText(dialog.FileName,ser.Serialize(data),Encoding.UTF8);Report("Настройки экспортированы без аппаратных ID.");}
            }catch(Exception ex){Report(ex.Message,true);}
        }
        static string ResolveAudioRole(string role,Config cfg,Dictionary<string,string> mapped,bool mic){
            if(role=="@pc")return cfg.Headphones;if(role=="@tv")return cfg.TvAudio;
            if(String.IsNullOrEmpty(role)||role=="auto"||role=="keep")return role;
            string result;return mapped.TryGetValue((mic?"in:":"out:")+role,out result)?result:(mic?"auto":null);
        }
        bool MapPortableAudio(PortableSettings data,Config next,List<AudioDevice> outputs,List<AudioDevice> inputs,out Dictionary<string,string> mapped){
            mapped=new Dictionary<string,string>();var result=mapped;
            var missing=new List<Tuple<string,string,List<AudioDevice>,bool>>();
            var outNames=next.Outputs.Concat(data.Custom.Select(x=>x.Output));var inNames=next.Microphones.Concat(data.Custom.Select(x=>x.Mic));
            for(int f=0;f<2;f++){bool mic=f==1;var list=mic?inputs:outputs;foreach(string value in (mic?inNames:outNames).Where(x=>x!=null&&x.StartsWith("name:")).Distinct()){
                string key=(mic?"in:":"out:")+value;string name=value.Substring(5);var match=list.Where(x=>x.Name==name).ToList();
                if(match.Count==1)result[key]=match[0].Id;else missing.Add(Tuple.Create(key,name,list,mic));
            }}
            if(missing.Count==0)return true;
            using(var form=new Form{Text="GameSwitch · Сопоставление звука",ClientSize=new Size(650,Math.Min(620,130+missing.Count*83)),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Bg,ForeColor=Theme.Ink}){
                var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(18)};
                flow.Controls.Add(Theme.Label("Выберите устройства на этом ПК",16,true));var choices=new List<DarkCombo>();
                foreach(var m in missing){var label=Theme.Label((m.Item4?"Микрофон: ":"Звук: ")+m.Item2,10);label.MaximumSize=new Size(600,0);flow.Controls.Add(label);
                    var combo=AudioCombo();combo.Width=590;combo.Items.Add(new AudioDevice{Id=m.Item4?"auto":"inherit",Name=m.Item4?"Авто":"Как в настройках режима",State=1});foreach(var a in m.Item3.Where(x=>x.State==1))combo.Items.Add(a);combo.SelectedIndex=0;flow.Controls.Add(combo);choices.Add(combo);}
                var ok=Theme.Button("Продолжить",true);ok.Width=180;ok.DialogResult=DialogResult.OK;flow.Controls.Add(ok);form.Controls.Add(flow);if(form.ShowDialog(this)!=DialogResult.OK)return false;
                for(int i=0;i<missing.Count;i++){string value=Selected(choices[i]);result[missing[i].Item1]=value=="inherit"?null:value;}
                return true;
            }
        }
        bool MapScreenRoles(PortableSettings data,List<ScreenTarget> monitors,ScreenTarget television,out Dictionary<string,ScreenTarget> roles){
            roles=new Dictionary<string,ScreenTarget>();roles["tv"]=television;
            if(data.MonitorCount==0)return true;
            if(data.Combined==null&&data.Custom.Count==0)return true;
            // Roles are logical slots; confirm mapping once, not for each profile.
            using(var form=new Form{Text="GameSwitch · Роли экранов",ClientSize=new Size(650,Math.Min(610,140+data.MonitorCount*73)),StartPosition=FormStartPosition.CenterParent,BackColor=Theme.Bg,ForeColor=Theme.Ink}){
                var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(18),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
                flow.Controls.Add(Theme.Label("Сопоставьте мониторы для дополнительных режимов",13,true));
                var fields=new List<DarkCombo>();for(int i=0;i<data.MonitorCount;i++){flow.Controls.Add(Theme.Label("Монитор ПК "+(i+1),10));var c=AudioCombo();c.Width=585;foreach(var m in monitors)c.Items.Add(m);if(i<monitors.Count)c.SelectedIndex=i;flow.Controls.Add(c);fields.Add(c);}
                var ok=Theme.Button("Продолжить",true);ok.Width=180;ok.Click+=(s,e)=>{if(fields.Any(c=>c.SelectedIndex<0)||fields.Select(c=>c.SelectedIndex).Distinct().Count()!=fields.Count){MessageBox.Show(form,"Нужно выбрать разные мониторы. Если их меньше, импорт дополнительных профилей невозможен.");return;}form.DialogResult=DialogResult.OK;};flow.Controls.Add(ok);form.Controls.Add(flow);
                if(data.MonitorCount>monitors.Count){MessageBox.Show(this,"На этом ПК меньше мониторов. Дополнительные режимы будут пропущены; основные и хоткеи перенесутся.","Импорт",MessageBoxButtons.OK,MessageBoxIcon.Information);return true;}
                if(form.ShowDialog(this)!=DialogResult.OK)return false;for(int i=0;i<fields.Count;i++)roles["pc"+(i+1)]=(ScreenTarget)fields[i].SelectedItem;
                return true;
            }
        }
        DisplayProfile BuildPortableMode(PortableMode mode,Dictionary<string,ScreenTarget> roles,DisplayProfile current){
            if(mode==null||mode.Screens==null||mode.Screens.Length==0||mode.Screens.Any(x=>x==null||!roles.ContainsKey(x)))return null;
            var selected=mode.Screens.Select(x=>roles[x]).Distinct().ToList();return Discovery.Profile(selected,current);
        }
        void ImportPortable(string path){
            var ser=new JavaScriptSerializer();var data=ser.Deserialize<PortableSettings>(File.ReadAllText(path));
            if(data==null||data.Format!=2||data.Settings==null||data.MonitorCount<0||data.MonitorCount>16)throw new InvalidDataException("Неверный формат файла.");
            data.Custom=(data.Custom??new List<PortableMode>()).Where(x=>x!=null&&!String.IsNullOrWhiteSpace(x.Name)).Take(16).ToList();
            var next=data.Settings;Store.Normalize(next);next.CustomProfiles.Clear();next.Startup=cfg.Startup;next.LastUpdateCheckUtc=cfg.LastUpdateCheckUtc;next.LastUpdateResult=cfg.LastUpdateResult;next.LastNotifiedTag=cfg.LastNotifiedTag;next.TvName=null;next.TvIdentity=null;next.Headphones=null;next.TvAudio=null;
            var screens=Discovery.Detect();var outputs=Audio.List();var inputs=Audio.List(1);string currentAudio=null;try{currentAudio=Audio.Default().Id;}catch{}
            if(screens.Count<2)throw new InvalidOperationException("Включите телевизор и подключите мониторы перед импортом.");
            // Local remembered TV helps detection, never a hardware ID from the file.
            next.TvIdentity=cfg.TvIdentity;next.TvName=cfg.TvName;
            List<ScreenTarget> monitors;ScreenTarget television;
            using(var setup=new SetupDialog(screens,outputs,next,currentAudio)){if(setup.ShowDialog(this)!=DialogResult.OK)return;monitors=setup.Monitors;television=setup.Tv;next.Headphones=setup.Headphones;next.TvAudio=setup.TvAudio;}
            next.TvName=television.Name;next.TvIdentity=Discovery.IdentityMap(new[]{television}).Values.FirstOrDefault();
            Dictionary<string,ScreenTarget> roles;if(!MapScreenRoles(data,monitors,television,out roles))return;
            Dictionary<string,string> audio;if(!MapPortableAudio(data,next,outputs,inputs,out audio))return;
            for(int i=0;i<4;i++){next.Outputs[i]=ResolveAudioRole(next.Outputs[i],next,audio,false);next.Microphones[i]=ResolveAudioRole(next.Microphones[i],next,audio,true)??"auto";}
            var now=Displays.Capture();var np=Discovery.Profile(monitors,now);var nt=Discovery.Profile(new List<ScreenTarget>{television},now);var nc=BuildPortableMode(data.Combined,roles,now);
            next.CombinedPrimary=nc!=null&&data.Combined.Primary!=null&&roles.ContainsKey(data.Combined.Primary)?roles[data.Combined.Primary].Id:null;
            int skipped=0;foreach(var mode in data.Custom){var profile=BuildPortableMode(mode,roles,now);if(profile==null){skipped++;continue;}next.CustomProfiles.Add(new CustomScreenProfile{Name=mode.Name,Paths=profile.Paths,Modes=profile.Modes,Identities=profile.Identities,Primary=mode.Primary!=null&&roles.ContainsKey(mode.Primary)?roles[mode.Primary].Id:null,Output=ResolveAudioRole(mode.Output,next,audio,false)??"keep",Mic=ResolveAudioRole(mode.Mic,next,audio,true)??"auto",Key=mode.Key});}
            if(data.Combined!=null&&nc==null)skipped++;
            if(nc!=null&&(nc.Count<2||!nc.Targets.Contains(television.Id)))throw new InvalidDataException("Некорректный расширенный режим.");
            var allKeys=next.Keys.Concat(next.CustomProfiles.Select(x=>x.Key)).Where(x=>x!=0).ToArray();
            if(allKeys.Any(k=>(k&65535)==0||(k>>16)>15)||allKeys.Distinct().Count()!=allKeys.Length)throw new InvalidDataException("В файле есть конфликтующие хоткеи.");
            if(MessageBox.Show(this,"Перенести настройки и "+next.CustomProfiles.Count+" дополнительных профилей?"+(skipped>0?"\nПропущено несовместимых профилей: "+skipped:"")+"\nЭкраны не переключатся до выбора режима.","Импорт настроек",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            next.PcTrusted=next.TvTrusted=next.CombinedTrusted=false;
            var previous=cfg;
            string[] paths={Store.Pc,Store.Pc+".identity.json",Store.Tv,Store.Tv+".identity.json",Store.Combined,Store.Combined+".identity.json",Path.Combine(Store.Root,"settings.json")};
            Directory.CreateDirectory(Store.Root);
            var backup=paths.ToDictionary(x=>x,x=>File.Exists(x)?File.ReadAllBytes(x):null);
            cfg=next;try{
                string error=BindHotkeys(next.Keys);if(error!=null)throw new InvalidOperationException(error);
                np.Save(Store.Pc);nt.Save(Store.Tv);if(nc!=null)nc.Save(Store.Combined);else{if(File.Exists(Store.Combined))File.Delete(Store.Combined);if(File.Exists(Store.Combined+".identity.json"))File.Delete(Store.Combined+".identity.json");}Store.Save(next);
            }catch{cfg=previous;foreach(var pair in backup){if(pair.Value!=null)Store.Atomic(pair.Key,f=>f.Write(pair.Value,0,pair.Value.Length));else if(File.Exists(pair.Key))File.Delete(pair.Key);}BindHotkeys(previous.Keys);throw;}
            pc=np;tv=nt;combined=nc;
            for(int i=0;i<8;i++){fields[i].Value=cfg.Keys[i];fields[i].Text=KeyField.Format(cfg.Keys[i]);}
            headphones.SelectedIndex=-1;tvAudio.SelectedIndex=-1;foreach(var combo in microphones)combo.SelectedIndex=-1;
            LoadAudio(false);padEnabled.Checked=cfg.PadEnabled;padHold.Value=cfg.PadHoldMs;delay.Value=cfg.Delay;steam.Checked=cfg.Steam;trayCheck.Checked=cfg.Tray;startup.Checked=cfg.Startup;updateCheck.Checked=cfg.AutoUpdate;closeChoice.SelectedIndex=cfg.CloseAction;startupDelayChoice.Value=cfg.StartupDelay;bootPcCheck.Checked=cfg.PreferPcAtBoot;extraModesCheck.Checked=cfg.ExtraModes;holidayCheck.Checked=cfg.HolidayEffects;SyncDev4Settings();UpdatePadButtons();UpdateProfileLabels();LayoutModes();
            emergencyHint.Text="Аварийный возврат: "+KeyField.Format(cfg.Keys[5])+"  ·  v"+VersionInfo.Display;
            RefreshState();Report("Настройки импортированы. Пропущено несовместимых профилей: "+skipped);
        }
    }
}


