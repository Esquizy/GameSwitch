using System;
using System.Collections.Generic;
using System.IO;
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
                var cfg=new Config();cfg.Pads[4]=new PadBinding{Device="XINPUT",Mask="300",Label="LB + RB"};
                var ser=new JavaScriptSerializer();var roundtrip=ser.Deserialize<Config>(ser.Serialize(cfg));
                Assert(roundtrip.Pads[4].Buttons==0x300&&roundtrip.Keys.Length==5,"gamepad configuration roundtrip");
                using(var icon=Theme.MakeIcon()){Assert(icon!=null,"embedded icon");}
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex.ToString());return 1;}
        }
    }
}
