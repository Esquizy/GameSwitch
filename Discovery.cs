using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace GameSwitch {
    internal sealed class ScreenTarget {
        public string Id, Name, DevicePath, Connector;
        public int Inches, Score;
        public bool Active;
        public readonly List<byte[]> Routes = new List<byte[]>();
        public override string ToString() {
            return Name + "  ·  " + Connector + (Inches>0?"  ·  "+Inches+"″":"") + (Active?"  ·  включён":"  ·  отключён в Windows");
        }
    }
    internal static class Discovery {
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(IntPtr packet);
        static void Set(byte[] b,int at,uint v){ Buffer.BlockCopy(BitConverter.GetBytes(v),0,b,at,4); }
        static string ReadString(IntPtr p,int offset,int chars){
            return (Marshal.PtrToStringUni(IntPtr.Add(p,offset),chars)??"").TrimEnd('\0');
        }
        static int Size(string path) {
            try {
                var parts=path.Split('#'); if(parts.Length<3)return 0;
                string bus=parts[0].Substring(parts[0].LastIndexOf('\\')+1);
                if(!bus.Equals("DISPLAY",StringComparison.OrdinalIgnoreCase))return 0;
                using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\"+parts[1]+"\\"+parts[2]+@"\Device Parameters")){
                    var e=key==null?null:key.GetValue("EDID") as byte[];
                    if(e==null||e.Length<128||e[21]==0||e[22]==0)return 0;
                    return (int)Math.Round(Math.Sqrt(e[21]*e[21]+e[22]*e[22])/2.54);
                }
            }catch{return 0;}
        }
        static ScreenTarget Read(byte[] path) {
            var s=new ScreenTarget {Id=BitConverter.ToString(path,20,12),Name="Дисплей",DevicePath="",Connector="Другой разъём"};
            uint tech=BitConverter.ToUInt32(path,36);
            if(tech==5)s.Connector="HDMI";else if(tech==10||tech==11)s.Connector="DisplayPort";else if(tech==4)s.Connector="DVI";else if(tech==0)s.Connector="VGA";else if(tech==6||tech==0x80000000)s.Connector="Встроенный";
            IntPtr mem=Marshal.AllocHGlobal(420);
            try{
                var packet=new byte[420];Set(packet,0,2);Set(packet,4,420);Buffer.BlockCopy(path,20,packet,8,12);Marshal.Copy(packet,0,mem,420);
                if(DisplayConfigGetDeviceInfo(mem)==0){
                    string n=ReadString(mem,36,64);s.DevicePath=ReadString(mem,164,128);
                    if(!String.IsNullOrWhiteSpace(n))s.Name=n;
                }
            }finally{Marshal.FreeHGlobal(mem);}
            s.Inches=Size(s.DevicePath);
            string lower=s.Name.ToLowerInvariant();
            if(lower.Contains("yandex")||lower.Contains("яндекс")||lower.Contains("yaos")||lower.Contains("television")||lower.Contains(" tv")||lower.StartsWith("tv")||lower.Contains("bravia")||lower.Contains("tuvio"))s.Score+=100;
            if(s.Inches>=38)s.Score+=45;
            if(s.Connector=="HDMI")s.Score+=12;
            if(s.Inches>0&&s.Inches<=32)s.Score-=45;
            if(s.Connector=="DisplayPort"||s.Connector=="Встроенный")s.Score-=15;
            return s;
        }
        public static List<ScreenTarget> Detect(){
            var raw=Displays.QueryAll();var screens=new List<ScreenTarget>();var seen=new Dictionary<string,ScreenTarget>();
            for(int i=0;i<raw.Count;i++){
                var path=new byte[DisplayProfile.PathSize];Buffer.BlockCopy(raw.Paths,i*path.Length,path,0,path.Length);
                if(BitConverter.ToInt32(path,60)==0)continue;
                string id=BitConverter.ToString(path,20,12);
                ScreenTarget s;
                if(!seen.TryGetValue(id,out s)){
                    s=Read(path);
                    // A forced target without a real display has no monitor device path.
                    if(String.IsNullOrEmpty(s.DevicePath)&&s.Name=="Дисплей"&&(BitConverter.ToUInt32(path,68)&1)==0)continue;
                    seen.Add(id,s);screens.Add(s);
                }
                s.Routes.Add(path);
                if((BitConverter.ToUInt32(path,68)&1)!=0)s.Active=true;
            }
            return screens.OrderByDescending(x=>x.Active).ThenBy(x=>x.Name).ToList();
        }
        public static ScreenTarget SuggestTv(List<ScreenTarget> screens){
            var ordered=screens.OrderByDescending(x=>x.Score).ToArray();
            if(ordered.Length<2||ordered[0].Score<12||ordered[0].Score==ordered[1].Score)return null;
            return ordered[0];
        }
        static bool Match(List<ScreenTarget> screens,int i,HashSet<string> sources,List<byte[]> selected,ref int tries){
            if(i==screens.Count)return true;
            if(++tries>10000)return false;
            foreach(var p in screens[i].Routes){
                string source=BitConverter.ToString(p,0,12);
                if(!sources.Add(source))continue;
                selected.Add(p);
                if(Match(screens,i+1,sources,selected,ref tries))return true;
                sources.Remove(source);selected.RemoveAt(selected.Count-1);
            }
            return false;
        }
        public static DisplayProfile Profile(List<ScreenTarget> screens, DisplayProfile current){
            if(screens.Count==0||screens.Count>16)throw new InvalidOperationException("Выберите от одного до 16 экранов.");
            if(current!=null&&current.Targets.SequenceEqual(screens.Select(s=>s.Id).OrderBy(s=>s,StringComparer.Ordinal))&&
               Enumerable.Range(0,current.Count).Select(i=>BitConverter.ToString(current.Paths,i*DisplayProfile.PathSize,12)).Distinct().Count()==current.Count)
                return current;
            var routes=new List<byte[]>();int tries=0;
            if(!Match(screens,0,new HashSet<string>(),routes,ref tries))throw new InvalidOperationException("Windows не нашла независимые пути для выбранных экранов. Используйте ручной профиль.");
            var paths=new byte[routes.Count*DisplayProfile.PathSize];
            for(int i=0;i<routes.Count;i++){
                var p=(byte[])routes[i].Clone();
                Set(p,12,0xffffffff);Set(p,32,0xffffffff);Set(p,40,1);Set(p,44,128);
                Set(p,48,0);Set(p,52,0);Set(p,56,0);Set(p,68,1);
                Buffer.BlockCopy(p,0,paths,i*DisplayProfile.PathSize,p.Length);
            }
            return new DisplayProfile{Paths=paths,Modes=new byte[0]};
        }
    }
}
