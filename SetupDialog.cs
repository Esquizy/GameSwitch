using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace GameSwitch {
    internal static class AudioHints {
        static string Normal(string x){return new string((x??"").Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());}
        public static bool TvMatch(AudioDevice a,string tv){
            var n=Normal(a.Name);var t=Normal(tv);
            if(t.Length>=4&&t!="дисплей"&&n.Contains(t))return true;
            if(t.Contains("yandex")||t.Contains("яндекс"))return n.Contains("yandex")||n.Contains("яндекс");
            return false;
        }
        static bool Noise(AudioDevice a){
            string n=a.Name.ToLowerInvariant();
            return n.Contains("virtual cable")||n.Contains("vb-audio")||n.Contains("steam streaming")||n.Contains("dualsense")||n.Contains("wireless controller")||n.Contains("xbox controller")||n.Contains("nvidia output");
        }
        public static List<AudioDevice> Filter(List<AudioDevice> list,string role,string tv,string saved,bool all){
            return list.Where(a=>all||a.Id==saved||(role=="hp"?
                a.State==1&&!Noise(a)&&!a.IsHdmi&&!TvMatch(a,tv):
                TvMatch(a,tv)||(a.State==1&&a.IsHdmi&&!Noise(a))))
                .OrderByDescending(a=>a.Id==saved).ThenByDescending(a=>role=="hp"?a.IsHeadphones:TvMatch(a,tv))
                .ThenByDescending(a=>a.State==1).ThenBy(a=>a.Name).ToList();
        }
        public static AudioDevice Guess(List<AudioDevice> list,string role,string tv,string current){
            var candidates=Filter(list,role,tv,null,false);
            if(role=="tv"){
                var exact=candidates.Where(x=>TvMatch(x,tv)).ToList();if(exact.Count==1)return exact[0];
                if(exact.Count>1)return null;
                var hdmi=candidates.Where(x=>x.State==1&&x.IsHdmi).ToList();
                return hdmi.Count==1?hdmi[0]:null;
            }
            var hp=candidates.Where(x=>x.IsHeadphones).ToList();
            var active=hp.FirstOrDefault(x=>x.Id==current);if(active!=null)return active;
            if(hp.Count==1)return hp[0];if(hp.Count>1)return null;
            active=candidates.FirstOrDefault(x=>x.Id==current);return active??(candidates.Count==1?candidates[0]:null);
        }
        static string DeviceFamily(string name){
            int a=(name??"").IndexOf('('),b=(name??"").LastIndexOf(')');
            return a>=0&&b>a?Normal(name.Substring(a+1,b-a-1)):"";
        }
        public static AudioDevice GuessMic(List<AudioDevice> sources,AudioDevice headset,string current){
            var active=sources.Where(x=>x.State==1).ToList();
            if(headset!=null){
                string family=DeviceFamily(headset.Name);
                var matched=active.Where(x=>(!String.IsNullOrEmpty(headset.Container)&&headset.Container!=Guid.Empty.ToString()&&x.Container==headset.Container)
                    ||(family.Length>=4&&family==DeviceFamily(x.Name))).ToList();
                if(matched.Count==1)return matched[0];
                if(matched.Count>1){var chosen=matched.FirstOrDefault(x=>x.Id==current);if(chosen!=null)return chosen;return null;}
            }
            active=active.Where(x=>!Noise(x)).ToList();
            var headsets=active.Where(x=>x.IsHeadphones||x.FormFactor==5).ToList();
            var preferred=headsets.FirstOrDefault(x=>x.Id==current);
            if(preferred!=null)return preferred;
            if(headsets.Count==1)return headsets[0];
            if(headsets.Count>1)return null;
            return active.Count==1?active[0]:active.FirstOrDefault(x=>x.Id==current);
        }
        public static void FillMic(DarkCombo combo,List<AudioDevice> devices,string selected,AudioDevice suggested,bool all){
            combo.Items.Clear();
            combo.Items.Add(new AudioDevice{Id="auto",Name="Авто"+(suggested==null?" (без уверенного выбора)":" — "+suggested.Name),State=1});
            combo.Items.Add(new AudioDevice{Id="keep",Name="Не менять микрофон",State=1});
            foreach(var d in devices.Where(x=>all||x.Id==selected||(x.State==1||x.FormFactor==4||x.FormFactor==5||x.IsHeadphones||x==suggested)))combo.Items.Add(d);
            for(int i=0;i<combo.Items.Count;i++)if(((AudioDevice)combo.Items[i]).Id==selected){combo.SelectedIndex=i;return;}
            if(!String.IsNullOrEmpty(selected)&&selected!="auto"&&selected!="keep"){combo.Items.Add(new AudioDevice{Id=selected,Name="Сохранённый микрофон (не найден)",State=0});combo.SelectedIndex=combo.Items.Count-1;}
            else combo.SelectedIndex=0;
        }
        public static string Id(DarkCombo c){var a=c.SelectedItem as AudioDevice;return a==null?null:a.Id;}
        public static void Fill(DarkCombo combo,List<AudioDevice> devices,string role,string tv,string selected,string current,bool all){
            combo.Items.Clear();foreach(var a in Filter(devices,role,tv,selected,all))combo.Items.Add(a);
            string id=selected; if(String.IsNullOrEmpty(id)){var guess=Guess(devices,role,tv,current);if(guess!=null)id=guess.Id;}
            for(int i=0;i<combo.Items.Count;i++)if(((AudioDevice)combo.Items[i]).Id==id){combo.SelectedIndex=i;break;}
        }
    }

    internal sealed class SetupDialog : Form {
        DarkCombo television,hp,ta;CheckedListBox monitors;CheckBox all;
        readonly List<ScreenTarget> screens;readonly List<AudioDevice> audio;readonly Config cfg;readonly string currentAudio;
        Label info;
        public ScreenTarget Tv {get {return television.SelectedItem as ScreenTarget;}}
        public List<ScreenTarget> Monitors {get{return monitors.CheckedItems.Cast<ScreenTarget>().ToList();}}
        public string Headphones {get{return AudioHints.Id(hp);}}
        public string TvAudio {get{return AudioHints.Id(ta);}}
        DarkCombo Combo(){return new DarkCombo{Width=620,DropDownWidth=680,BackColor=Theme.Panel,ForeColor=Theme.Ink,Font=Theme.Font(10)};}
        public SetupDialog(List<ScreenTarget> devices,List<AudioDevice> endpoints, Config settings,string current):base(){
            screens=devices;audio=endpoints;cfg=settings;currentAudio=current;
            Text="GameSwitch · Быстрая настройка";Icon=Theme.MakeIcon();StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(680,640);MinimumSize=new Size(620,560);BackColor=Theme.Bg;ForeColor=Theme.Ink;Font=Theme.Font(10);
            var body=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true,Padding=new Padding(24,18,24,12)};
            body.Controls.Add(Theme.Label("Настроим экраны и звук",21,true));body.Controls.Add(Theme.Label("Ничего не переключится, пока вы не выберете режим на главном экране.",9,false,Theme.Sub));
            body.Controls.Add(Theme.Label("Какой экран — телевизор?",13,true));
            television=Combo();foreach(var s in screens)television.Items.Add(s);body.Controls.Add(television);
            info=Theme.Label("Выберите телевизор по модели и размеру.",10,false,Theme.Sub);info.AutoSize=false;info.Width=620;info.Height=32;body.Controls.Add(info);
            body.Controls.Add(Theme.Label("Какие мониторы оставить в режиме ПК?",13,true));
            monitors=new CheckedListBox{Width=620,Height=118,CheckOnClick=true,BackColor=Theme.Panel,ForeColor=Theme.Ink,BorderStyle=BorderStyle.FixedSingle,Font=Theme.Font(10)};
            body.Controls.Add(monitors);
            body.Controls.Add(Theme.Label("Звук в наушниках / на ПК",13,true));hp=Combo();body.Controls.Add(hp);
            body.Controls.Add(Theme.Label("Звук на телевизоре",13,true));ta=Combo();body.Controls.Add(ta);
            all=new ToggleCheck("Показать все аудиоустройства (включая отключённые)",false);all.Width=620;body.Controls.Add(all);
            var note=Theme.Label("Микрофон гарнитуры будет предложен автоматически. Если HDMI-звук недоступен, настройте его после включения ТВ.",9,false,Theme.Sub);note.AutoSize=false;note.Width=620;note.Height=44;body.Controls.Add(note);
            var actions=new FlowLayoutPanel{Width=620,Height=48,Margin=new Padding(0,8,0,0)};
            var ok=Theme.Button("Сохранить и продолжить",true);ok.Width=250;ok.Click+=(s,e)=>{if(Tv==null||Monitors.Count==0){MessageBox.Show(this,"Выберите телевизор и хотя бы один монитор.","GameSwitch");return;}if(Headphones!=null&&Headphones==TvAudio){MessageBox.Show(this,"Выберите разные устройства звука.","GameSwitch");return;}DialogResult=DialogResult.OK;Close();};actions.Controls.Add(ok);
            var cancel=Theme.Button("Отмена");cancel.Width=120;cancel.DialogResult=DialogResult.Cancel;actions.Controls.Add(cancel);CancelButton=cancel;body.Controls.Add(actions);
            Controls.Add(body);
            television.SelectedIndexChanged+=(s,e)=>RefreshChoices(true);
            all.CheckedChanged+=(s,e)=>RefreshChoices(false);
            var suggested=Discovery.SuggestTv(screens);
            if(!String.IsNullOrEmpty(cfg.TvName)){var matches=screens.Where(x=>x.Name==cfg.TvName).ToList();if(matches.Count==1)suggested=matches[0];}
            if(suggested!=null)television.SelectedItem=suggested;else RefreshChoices(true);
            Shown+=(s,e)=>{if(suggested!=null)info.Text="Предложение GameSwitch: "+suggested.Name+". Проверьте выбор.";};
        }
        void RefreshChoices(bool rebuild){
            var t=Tv;string name=t==null?"":t.Name;
            if(rebuild){monitors.Items.Clear();foreach(var screen in screens)if(screen!=t)monitors.Items.Add(screen,true);info.Text=t==null?"Не удалось уверенно определить ТВ: выберите его вручную.":"Телевизор: "+name;}
            AudioHints.Fill(hp,audio,"hp",name,Headphones??cfg.Headphones,currentAudio,all.Checked);
            // Re-evaluate the HDMI suggestion if the selected screen changed.
            AudioHints.Fill(ta,audio,"tv",name,rebuild?null:TvAudio??cfg.TvAudio,currentAudio,all.Checked);
        }
    }
}
