using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace GameSwitch {
    internal static class SelfTests {
        static void Assert(bool ok,string name){if(!ok)throw new Exception("Test failed: "+name);}
        static ScreenTarget Target(int id,int[] sources){
            var t=new ScreenTarget{Name="Test "+id,Id=null};
            foreach(var source in sources){var path=new byte[DisplayProfile.PathSize];Buffer.BlockCopy(BitConverter.GetBytes(source),0,path,8,4);Buffer.BlockCopy(BitConverter.GetBytes(id),0,path,28,4);t.Id=BitConverter.ToString(path,20,12);t.Routes.Add(path);}
            return t;
        }
        static void TestDropDown(){
            using(var host=new Form{ShowInTaskbar=false,Width=320,Height=180})
            using(var combo=new DarkCombo()){
                combo.Items.Add("first");combo.Items.Add("second");combo.SelectedIndex=0;
                host.Controls.Add(combo);host.Show();
                var menu=combo.Open();Assert(menu!=null,"dropdown opens");
                bool aliveAtClose=false;menu.Closed+=(sender,args)=>aliveAtClose=!menu.IsDisposed;
                menu.Items[1].PerformClick();menu.Close();
                Assert(aliveAtClose&&!menu.IsDisposed&&combo.SelectedIndex==0,"dropdown survives close and defers selection");
                Application.DoEvents();Assert(combo.SelectedIndex==1,"deferred selection");
                var again=combo.Open();Assert(Object.ReferenceEquals(menu,again)&&!again.IsDisposed,"popup reused");
                again.Close();combo.Dispose();Assert(menu.IsDisposed,"popup disposed with owner");
                host.Close();
            }
        }
        public static int Run(){
            try{
                var a=Target(1,new[]{1,2});var b=Target(2,new[]{1});var p=Discovery.Profile(new List<ScreenTarget>{a,b},null);
                Assert(p.Count==2&&p.Modes.Length==0,"generated topology");
                Assert(BitConverter.ToInt32(p.Paths,8)==2&&BitConverter.ToInt32(p.Paths,DisplayProfile.PathSize+8)==1,"independent source matching");
                Assert(BitConverter.ToUInt32(p.Paths,12)==UInt32.MaxValue&&BitConverter.ToUInt32(p.Paths,32)==UInt32.MaxValue,"invalidated source and target mode indices");
                b.Score=100;a.Score=-15;Assert(Discovery.SuggestTv(new List<ScreenTarget>{a,b})==b,"TV suggestion");
                a.Score=100;Assert(Discovery.SuggestTv(new List<ScreenTarget>{a,b})==null,"ambiguous TV is not guessed");
                var hp=new AudioDevice{Id="hp",Name="Headphones",State=1,FormFactor=3};
                var tv=new AudioDevice{Id="tv",Name="Yandex TV",State=8,FormFactor=9};
                var ghost=new AudioDevice{Id="ghost",Name="NVIDIA Output",State=8,FormFactor=9};
                var list=new List<AudioDevice>{hp,tv,ghost};
                Assert(AudioHints.Guess(list,"hp","Yandex TV","hp")==hp,"headphone proposal");
                Assert(AudioHints.Guess(list,"tv","Yandex TV",null)==tv,"TV audio proposal");
                Assert(AudioHints.Filter(list,"tv","Yandex TV",null,false).Count==1,"unused output hidden");
                var h=new AudioDevice{Id="headset",Name="Headphones (Flydigi Test)",State=1,Container="head"};
                var m=new AudioDevice{Id="mic",Name="Microphone (Flydigi Test)",State=1,Container="head"};
                var webcam=new AudioDevice{Id="cam",Name="Webcam",State=1};
                Assert(AudioHints.GuessMic(new List<AudioDevice>{m,webcam},h,"cam")==m,"headset microphone prior to current webcam");
                m.Container=null;h.Container=null;
                Assert(AudioHints.GuessMic(new List<AudioDevice>{m,webcam},h,"cam")==m,"headset family mic matching");
                Assert(AudioHints.GuessMic(new List<AudioDevice>{m,webcam},null,null)==null,"ambiguous microphone not guessed");
                Assert(ControllerInput.DescribeBinding("HID:054C:0CE6",0x12).Contains("Крестик")&&ControllerInput.DescribeBinding("HID:054C:0CE6",0x12).Contains("L1"),"DualSense labels");
                var cfg=new Config();cfg.PadHoldMs=3500;cfg.Microphones[2]="keep";cfg.Pads[4]=new PadBinding{Device="XINPUT",Mask="300",Label="LB + RB"};
                var ser=new JavaScriptSerializer();var roundtrip=ser.Deserialize<Config>(ser.Serialize(cfg));
                Assert(roundtrip.Pads[4].Buttons==0x300&&roundtrip.Keys.Length==8&&roundtrip.PadHoldMs==3500&&roundtrip.Microphones[2]=="keep","gamepad configuration roundtrip");
                var legacy=new Config{Keys=new[]{1,2,3,4,5},Pads=new PadBinding[5]};legacy.Pads[0]=new PadBinding{Mask="3"};Store.Normalize(legacy);Assert(legacy.Keys[0]==1&&legacy.Keys[5]==0x00030077&&legacy.Pads[0].Buttons==3&&legacy.Pads.Length==8,"legacy migration");
                Assert(legacy.Microphones.Length==4&&legacy.Outputs.Length==4&&legacy.Keys[7]==0,"dev4 settings migration");
                var modes=new[]{new DisplayModes.Mode{Width=3840,Height=2160,Hz=60},new DisplayModes.Mode{Width=3840,Height=2160,Hz=144},new DisplayModes.Mode{Width=1920,Height=1080,Hz=240}};
                Assert(DisplayModes.Choose(modes,3840,2160,-1).Hz==144&&DisplayModes.Choose(modes,3840,2160,120)==null,"refresh selection constrained to resolution");
                Assert(DisplayModes.IsExtended(p),"extended unique sources");
                cfg.CustomProfiles.Add(new CustomScreenProfile{Name="TV plus monitor",Paths=p.Paths,Modes=p.Modes,Primary=a.Id,Output="keep",Mic="keep"});
                var customRoundtrip=ser.Deserialize<Config>(ser.Serialize(cfg));Assert(customRoundtrip.CustomProfiles[0].Snapshot().SameTargets(p),"custom profile serialization");
                Assert(new Config().Keys.Count(k=>k!=0)==3,"minimal default hotkeys");
                Assert(new Config().PadHoldMs==2000&&new Config().Microphones.All(x=>x=="auto"),"new default settings");
                TestDropDown();
                using(var icon=Theme.MakeIcon()){Assert(icon!=null,"embedded icon");}
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex.ToString());return 1;}
        }
    }
}
