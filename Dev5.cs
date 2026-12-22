using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace GameSwitch {
    public sealed class CustomScreenProfile {
        public string Name {get;set;}
        public Dictionary<string,DisplayIdentity> Identities {get;set;}
        public byte[] Paths {get;set;}
        public byte[] Modes {get;set;}
        public string Primary {get;set;}
        public string Output {get;set;}
        public string Mic {get;set;}
        public int Key {get;set;}
        internal DisplayProfile Snapshot(){
            if(Paths==null||Paths.Length<DisplayProfile.PathSize||Paths.Length>128*DisplayProfile.PathSize||Paths.Length%DisplayProfile.PathSize!=0||Modes==null||Modes.Length>512*DisplayProfile.ModeSize||Modes.Length%DisplayProfile.ModeSize!=0)throw new InvalidOperationException("Повреждён профиль экранов.");
            return new DisplayProfile{Paths=Paths,Modes=Modes,Identities=Identities};
        }
        public override string ToString(){return Name+(Key==0?"":" · "+KeyField.Format(Key));}
    }
    internal sealed partial class MainForm {
        const int CustomKeyBase=201, CustomLimit=16;
        void AddCustomProfiles(){
            var b=Theme.Button("Пользовательские профили экранов");b.Width=330;b.Click+=(s,e)=>ManageCustomProfiles();settingsFlow.Controls.Add(b);
        }
        void ManageCustomProfiles(){
            if(busy)return;
            using(var f=new Form{Text="GameSwitch · Профили экранов",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(650,365),BackColor=Theme.Bg,ForeColor=Theme.Ink,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
                var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),FlowDirection=FlowDirection.TopDown,WrapContents=false};
                flow.Controls.Add(Theme.Label("Пользовательские профили",19,true));
                flow.Controls.Add(Theme.Label("Выберите любые экраны, сохраните текущие режимы или задайте новый состав.",10));
                var list=new ListBox{Width=600,Height=175,BackColor=Theme.Panel,ForeColor=Theme.Ink};flow.Controls.Add(list);
                Action reload=()=>{list.Items.Clear();foreach(var p in cfg.CustomProfiles)list.Items.Add(p);if(list.Items.Count>0)list.SelectedIndex=0;};reload();
                var row=new FlowLayoutPanel{Width=610,Height=52};
                Action<string,Action> add=(title,action)=>{var b=Theme.Button(title);b.Width=142;b.Click+=(s,e)=>action();row.Controls.Add(b);};
                add("Создать",()=>{if(cfg.CustomProfiles.Count>=CustomLimit){Report("Доступно до 16 профилей.",true);return;}if(EditCustom(null,f))reload();});
                add("Изменить",()=>{var p=list.SelectedItem as CustomScreenProfile;if(p!=null&&EditCustom(p,f))reload();});
                add("Удалить",()=>{var p=list.SelectedItem as CustomScreenProfile;if(p==null||MessageBox.Show(f,"Удалить профиль «"+p.Name+"»?","GameSwitch",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;cfg.CustomProfiles.Remove(p);Store.Save(cfg);BindHotkeys(cfg.Keys);reload();});
                add("Применить",()=>{var p=list.SelectedItem as CustomScreenProfile;if(p!=null){f.Close();BeginInvoke(new Action(()=>RunMode(3,false,p)));}});
                flow.Controls.Add(row);f.Controls.Add(flow);f.ShowDialog(this);LayoutModes();
            }
        }
        bool EditCustom(CustomScreenProfile old,Form owner){
            try{
                var all=Discovery.Detect();var now=Displays.Capture();string currentAudio=null;try{currentAudio=Audio.Default().Id;}catch{}var existing=old==null?now:old.Snapshot();
                using(var f=new Form{Text="GameSwitch · Настройка профиля",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(650,600),BackColor=Theme.Bg,ForeColor=Theme.Ink,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false}){
                    var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(20),FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
                    flow.Controls.Add(Theme.Label("Название",11,true));var name=new TextBox{Width=590,Text=old==null?"ТВ + монитор":old.Name};flow.Controls.Add(name);
                    flow.Controls.Add(Theme.Label("Активные экраны",11,true));var list=new CheckedListBox{Width=590,Height=100,CheckOnClick=true,BackColor=Theme.Panel,ForeColor=Theme.Ink};foreach(var t in all)list.Items.Add(t,existing.Targets.Contains(t.Id));flow.Controls.Add(list);
                    flow.Controls.Add(Theme.Label("Основной дисплей",11,true));var primary=AudioCombo();primary.Width=590;foreach(var t in all)primary.Items.Add(t);for(int i=0;i<all.Count;i++)if(all[i].Id==(old==null?now.Targets.FirstOrDefault(x=>PrimaryMatches(now,x)):old.Primary))primary.SelectedIndex=i;flow.Controls.Add(primary);
                    flow.Controls.Add(Theme.Label("Звук",11,true));var output=AudioCombo();output.Width=590;output.Items.Add(new AudioDevice{Id="keep",Name="Не менять",State=1});foreach(var d in Audio.List())output.Items.Add(d);output.SelectedIndex=0;for(int i=1;i<output.Items.Count;i++)if(((AudioDevice)output.Items[i]).Id==(old==null?currentAudio:old.Output))output.SelectedIndex=i;flow.Controls.Add(output);
                    flow.Controls.Add(Theme.Label("Микрофон",11,true));var mic=AudioCombo();mic.Width=590;mic.Items.Add(new AudioDevice{Id="keep",Name="Не менять",State=1});foreach(var d in Audio.List(1))mic.Items.Add(d);mic.SelectedIndex=0;for(int i=1;i<mic.Items.Count;i++)if(((AudioDevice)mic.Items[i]).Id==(old==null?"keep":old.Mic))mic.SelectedIndex=i;flow.Controls.Add(mic);
                    flow.Controls.Add(Theme.Label("Хоткей (Delete — удалить назначение)",11,true));var key=new KeyField(old==null?0:old.Key);key.Width=590;flow.Controls.Add(key);
                    var info=Theme.Label("Для точных разрешений и частот сначала настройте выбранные экраны в Windows и сохраните их здесь. При новом составе параметры будут запомнены после успешного переключения.",10,false,Theme.Sub);info.MaximumSize=new Size(590,0);flow.Controls.Add(info);
                    var save=Theme.Button("Сохранить",true);save.Width=175;flow.Controls.Add(save);f.Controls.Add(flow);
                    save.Click+=(s,e)=>{
                        try{
                            var chosen=list.CheckedItems.Cast<ScreenTarget>().ToList();var main=primary.SelectedItem as ScreenTarget;string title=name.Text.Trim();
                            if(title.Length<1||title.Length>60||chosen.Count==0||main==null||!chosen.Contains(main))throw new InvalidOperationException("Укажите название и включённый основной экран.");
                            if(cfg.CustomProfiles.Any(x=>x!=old&&x.Name.Equals(title,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException("Название уже используется.");
                            if(key.Value!=0&&(cfg.Keys.Contains(key.Value)||cfg.CustomProfiles.Any(x=>x!=old&&x.Key==key.Value)))throw new InvalidOperationException("Хоткей уже назначен.");
                            var actual=Displays.Capture();var ids=chosen.Select(x=>x.Id).OrderBy(x=>x,StringComparer.Ordinal);
                            var candidate=ids.SequenceEqual(actual.Targets)&&(chosen.Count==1||DisplayModes.IsExtended(actual))?actual:ids.SequenceEqual(existing.Targets)?existing:Discovery.Profile(chosen,actual);
                            Discovery.Remember(candidate,all);
                            var p=new CustomScreenProfile{Identities=candidate.Identities,Name=title,Paths=candidate.Paths,Modes=candidate.Modes,Primary=main.Id,Output=Selected(output)??"keep",Mic=Selected(mic)??"keep",Key=key.Value};
                            int index=old==null?cfg.CustomProfiles.Count:cfg.CustomProfiles.IndexOf(old);
                            if(old==null)cfg.CustomProfiles.Add(p);else cfg.CustomProfiles[index]=p;
                            var error=BindHotkeys(cfg.Keys);if(error!=null){if(old==null)cfg.CustomProfiles.Remove(p);else cfg.CustomProfiles[index]=old;BindHotkeys(cfg.Keys);throw new InvalidOperationException(error);}
                            Store.Save(cfg);f.DialogResult=DialogResult.OK;
                        }catch(Exception ex){MessageBox.Show(f,ex.Message,"GameSwitch");}
                    };
                    PauseOrdinaryHotkeys();try{return f.ShowDialog(owner)==DialogResult.OK;}finally{ResumeOrdinaryHotkeys();}
                }
            }catch(Exception ex){Report(ex.Message,true);return false;}
        }
    }
}


