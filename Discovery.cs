using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace GameSwitch {
    internal sealed class ScreenTarget {
        public string Id, Name, DevicePath, Connector, Model, Serial;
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
        static void ReadEdid(ScreenTarget screen) {
            string path=screen.DevicePath;
            try {
                var parts=path.Split('#'); if(parts.Length<3)return;
                string bus=parts[0].Substring(parts[0].LastIndexOf('\\')+1);
                if(!bus.Equals("DISPLAY",StringComparison.OrdinalIgnoreCase))return;
                screen.Model=parts[1];
                using(var key=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\DISPLAY\"+parts[1]+"\\"+parts[2]+@"\Device Parameters")){
                    var e=key==null?null:key.GetValue("EDID") as byte[];
                    if(e==null||e.Length<128)return;
                    if(e[21]>0&&e[22]>0)screen.Inches=(int)Math.Round(Math.Sqrt(e[21]*e[21]+e[22]*e[22])/2.54);
                    uint serial=BitConverter.ToUInt32(e,12);
                    if(serial!=0&&serial!=UInt32.MaxValue)screen.Serial=serial.ToString("X8");
                    for(int i=54;i<=108;i+=18)if(e[i]==0&&e[i+1]==0&&e[i+2]==0&&e[i+3]==0xff){
                        string value=Encoding.ASCII.GetString(e,i+5,13).Trim('\0','\r','\n',' ');
                        if(value.Length>0&&value.Any(c=>c!='0'))screen.Serial=value;
                    }
                }
            }catch{}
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
            ReadEdid(s);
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
            if(ordered.Length<2||ordered[0].Score<40||ordered[0].Score==ordered[1].Score)return null;
            return ordered[0];
        }
        public static Dictionary<string,DisplayIdentity> IdentityMap(IEnumerable<ScreenTarget> screens){
            return screens.Where(x=>!String.IsNullOrEmpty(x.DevicePath)).ToDictionary(x=>x.Id,x=>new DisplayIdentity{Path=x.DevicePath,Model=x.Model,Serial=x.Serial,Name=x.Name});
        }
        static bool Equal(string a,string b){return !String.IsNullOrEmpty(a)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        public static ScreenTarget ResolveIdentity(DisplayIdentity saved,List<ScreenTarget> screens){
            if(saved==null)return null;
            var exact=screens.Where(x=>Equal(saved.Path,x.DevicePath)&&
                (String.IsNullOrEmpty(saved.Serial)||String.IsNullOrEmpty(x.Serial)||Equal(saved.Serial,x.Serial))).ToList();
            if(exact.Count==1)return exact[0];if(exact.Count>1)return null;
            // Do not guess by model alone: identical monitors can trade ports.
            if(String.IsNullOrEmpty(saved.Serial)||String.IsNullOrEmpty(saved.Model))return null;
            var serial=screens.Where(x=>Equal(saved.Model,x.Model)&&Equal(saved.Serial,x.Serial)).ToList();
            return serial.Count==1?serial[0]:null;
        }
        public static ScreenTarget KnownTv(Config cfg,List<ScreenTarget> screens){
            var known=ResolveIdentity(cfg.TvIdentity,screens);
            if(known!=null)return known;
            if(cfg.TvIdentity!=null)return null;
            var names=screens.Where(x=>Equal(cfg.TvName,x.Name)).ToList();
            return names.Count==1?names[0]:null;
        }
        public static bool Remember(DisplayProfile profile,List<ScreenTarget> screens){
            if(profile==null)return false;
            if(profile.Identities==null)profile.Identities=new Dictionary<string,DisplayIdentity>();
            bool changed=false;
            foreach(var pair in IdentityMap(screens.Where(x=>profile.Targets.Contains(x.Id))))
                if(!profile.Identities.ContainsKey(pair.Key)){profile.Identities.Add(pair.Key,pair.Value);changed=true;}
            return changed;
        }
        // Returns null if any monitor cannot be matched safely. Never replace a partial profile.
        public static DisplayProfile Rebind(DisplayProfile old,List<ScreenTarget> screens,out Dictionary<string,string> ids){
            ids=new Dictionary<string,string>();
            if(old==null)return null;
            var chosen=new List<ScreenTarget>();bool changed=false;
            for(int i=0;i<old.Count;i++){
                string id=BitConverter.ToString(old.Paths,i*DisplayProfile.PathSize+20,12);
                DisplayIdentity saved=null;if(old.Identities!=null)old.Identities.TryGetValue(id,out saved);
                var target=saved==null?screens.FirstOrDefault(x=>x.Id==id):ResolveIdentity(saved,screens);
                if(target==null||chosen.Contains(target))return null;
                chosen.Add(target);ids[id]=target.Id;
                string source=BitConverter.ToString(old.Paths,i*DisplayProfile.PathSize,12);
                if(id!=target.Id||!target.Routes.Any(x=>BitConverter.ToString(x,0,12)==source))changed=true;
            }
            if(!changed)return old;
            // Select independent routes first, then transplant the saved geometry/timing.
            var fresh=Profile(chosen,null);
            var result=new DisplayProfile{Paths=(byte[])old.Paths.Clone(),Modes=(byte[])old.Modes.Clone(),Identities=IdentityMap(chosen)};
            var touched=new HashSet<int>();
            for(int i=0;i<old.Count;i++){
                int off=i*DisplayProfile.PathSize;
                for(int side=0;side<2;side++){
                    int start=off+side*20;uint index=BitConverter.ToUInt32(old.Paths,start+12);
                    if(index!=UInt32.MaxValue){
                        if(index>=(uint)(old.Modes.Length/DisplayProfile.ModeSize)||!touched.Add((int)index))return null;
                        int mode=(int)index*DisplayProfile.ModeSize;
                        if(BitConverter.ToUInt32(old.Modes,mode)!=(uint)(side+1))return null;
                        // Mode header: type, id, adapter LUID.
                        Buffer.BlockCopy(fresh.Paths,start+8,result.Modes,mode+4,4);
                        Buffer.BlockCopy(fresh.Paths,start,result.Modes,mode+8,8);
                    }
                    Buffer.BlockCopy(fresh.Paths,start,result.Paths,start,12);
                }
                Buffer.BlockCopy(fresh.Paths,off+36,result.Paths,off+36,4);
            }
            return result;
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
            return new DisplayProfile{Paths=paths,Modes=new byte[0],Identities=IdentityMap(screens)};
        }
    }
}


