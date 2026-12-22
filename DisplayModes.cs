using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace GameSwitch {
    // DEVMODEW, fixed public part (220 bytes). Driver-private data is not requested.
    internal static class DisplayModes {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device,int mode,[In,Out] byte[] dm);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsExW(string device,[In,Out] byte[] dm,IntPtr hwnd,uint flags,IntPtr param);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(IntPtr packet);
        static void Set(byte[] b,int at,int v){Buffer.BlockCopy(BitConverter.GetBytes(v),0,b,at,4);}
        static int Get(byte[] b,int at){return BitConverter.ToInt32(b,at);}
        static byte[] NewMode(){var dm=new byte[220];Buffer.BlockCopy(BitConverter.GetBytes((ushort)220),0,dm,68,2);return dm;}
        public sealed class Mode {
            public int Width,Height,Hz;internal byte[] Bytes;
            public override string ToString(){return Width+" × "+Height+" · "+Hz+" Гц";}
        }
        static Mode Read(byte[] dm){return new Mode{Width=Get(dm,172),Height=Get(dm,176),Hz=Get(dm,184),Bytes=dm};}
        public static string SourceName(DisplayProfile p,string target){
            for(int i=0;i<p.Count;i++){
                int off=i*DisplayProfile.PathSize;if(BitConverter.ToString(p.Paths,off+20,12)!=target)continue;
                var packet=new byte[84];Set(packet,0,1);Set(packet,4,84);Buffer.BlockCopy(p.Paths,off,packet,8,12);
                IntPtr mem=Marshal.AllocHGlobal(84);
                try{Marshal.Copy(packet,0,mem,84);if(DisplayConfigGetDeviceInfo(mem)!=0)break;return Marshal.PtrToStringUni(IntPtr.Add(mem,20),32).TrimEnd('\0');}finally{Marshal.FreeHGlobal(mem);}
            }
            throw new InvalidOperationException("Не найден активный источник экрана.");
        }
        public static Mode Current(string device){var dm=NewMode();if(!EnumDisplaySettingsW(device,-1,dm))throw new InvalidOperationException("Не удалось прочитать текущие параметры экрана.");return Read(dm);}
        public static List<Mode> List(string device){
            var result=new List<Mode>();for(int i=0;i<4096;i++){var dm=NewMode();if(!EnumDisplaySettingsW(device,i,dm))break;var m=Read(dm);if(Get(dm,168)>=32&&m.Width>0&&m.Height>0&&m.Hz>1)result.Add(m);}
            return result.GroupBy(m=>m.Width+":"+m.Height+":"+m.Hz).Select(g=>g.First()).OrderByDescending(m=>m.Width).ThenByDescending(m=>m.Height).ThenByDescending(m=>m.Hz).ToList();
        }
        internal static Mode Choose(IEnumerable<Mode> modes,int width,int height,int hz){
            var candidates=modes.Where(m=>m.Width==width&&m.Height==height&&(hz<0||m.Hz==hz)).OrderByDescending(m=>m.Hz);return candidates.FirstOrDefault();
        }
        public static bool NeedsChange(string target,int width,int height,int hz){
            if(hz==0&&width==0)return false;var dev=SourceName(Displays.Capture(),target);var now=Current(dev);
            if(width==0){width=now.Width;height=now.Height;}
            if(hz==0)hz=now.Hz;
            var chosen=Choose(List(dev),width,height,hz);if(chosen==null)return true;
            return now.Width!=chosen.Width||now.Height!=chosen.Height||now.Hz!=chosen.Hz;
        }
        public static string Apply(string target,int width,int height,int hz){
            var dev=SourceName(Displays.Capture(),target);var now=Current(dev);if(width==0){width=now.Width;height=now.Height;}if(hz==0)hz=now.Hz;
            var chosen=Choose(List(dev),width,height,hz);
            if(chosen==null)return "ТВ: "+width+"×"+height+" / "+(hz<0?"максимальная частота":hz+" Гц")+" не поддерживается драйвером. Оставлен "+now+".";
            if(now.Width==chosen.Width&&now.Height==chosen.Height&&now.Hz==chosen.Hz)return null;
            var dm=(byte[])chosen.Bytes.Clone();Set(dm,72,0x80000|0x100000|0x400000); // width, height, frequency only; preserve desktop position
            int rc=ChangeDisplaySettingsExW(dev,dm,IntPtr.Zero,2,IntPtr.Zero);
            if(rc!=0)return "ТВ: режим не прошёл проверку Windows ("+rc+").";
            rc=ChangeDisplaySettingsExW(dev,dm,IntPtr.Zero,0,IntPtr.Zero);
            if(rc!=0)return "ТВ: Windows не применила режим ("+rc+").";
            for(int i=0;i<8;i++){Thread.Sleep(250);try{var actual=Current(dev);if(actual.Width==width&&actual.Height==height&&actual.Hz==chosen.Hz)return null;}catch{}}
            return "ТВ: драйвер не подтвердил заданную частоту.";
        }
        // CCD source mode contains a signed desktop origin at offsets 28 and 32.
        public static DisplayProfile Primary(DisplayProfile p,string target){
            if(String.IsNullOrEmpty(target))return p;var result=new DisplayProfile{Paths=(byte[])p.Paths.Clone(),Modes=(byte[])p.Modes.Clone()};
            int desired=-1;var sources=new HashSet<int>();
            for(int i=0;i<p.Count;i++){int off=i*DisplayProfile.PathSize;int index=Get(p.Paths,off+12);if(index<0||index>=p.Modes.Length/DisplayProfile.ModeSize)throw new InvalidOperationException("Нет полного режима рабочего стола.");
                int m=index*DisplayProfile.ModeSize;if(Get(p.Modes,m)!=1||!sources.Add(m))throw new InvalidOperationException("Дублирование не поддерживается в расширенном режиме.");
                if(BitConverter.ToString(p.Paths,off+20,12)==target)desired=m;}
            if(desired<0)throw new InvalidOperationException("Основной дисплей отсутствует.");
            int x=Get(p.Modes,desired+28),y=Get(p.Modes,desired+32);
            foreach(int m in sources){Set(result.Modes,m+28,Get(p.Modes,m+28)-x);Set(result.Modes,m+32,Get(p.Modes,m+32)-y);}
            return result;
        }
        public static bool IsExtended(DisplayProfile p){
            if(p==null||p.Count<2)return false;return Enumerable.Range(0,p.Count).Select(i=>BitConverter.ToString(p.Paths,i*DisplayProfile.PathSize,12)).Distinct().Count()==p.Count;
        }
    }
}

