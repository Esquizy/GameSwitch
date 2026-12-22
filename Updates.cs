using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace GameSwitch {
    internal sealed class ReleaseAsset {
        public ReleaseAsset() {}
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public string digest { get; set; }
        public int size { get; set; }
        public string state { get; set; }
    }
    internal sealed class ReleaseData {
        public ReleaseData() {}
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public ReleaseAsset[] assets { get; set; }
    }
    internal sealed class ReleaseInfo {
        public Version Version;
        public string Tag, Digest;
        public int Size;
        public Uri Download;
    }
    internal static class Updates {
        const int MaxExe = 25 * 1024 * 1024;
        static readonly string Root=Path.Combine(Store.Root,"Updates");
        static readonly Regex TagPattern=new Regex(VersionInfo.IsDev?@"^v([0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6})-dev\.([0-9]{1,6})$":@"^v([0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6})$",RegexOptions.CultureInvariant);
        static Version CurrentAssemblyVersion(){return new Version(VersionInfo.Current+(VersionInfo.IsDev?"":".0"));}
        internal static bool TryReleaseVersion(string tag,bool prerelease,out Version version){
            version=null;if(String.IsNullOrEmpty(tag)||prerelease!=VersionInfo.IsDev)return false;
            var m=TagPattern.Match(tag);return m.Success&&Version.TryParse(m.Groups[1].Value+"."+(VersionInfo.IsDev?m.Groups[2].Value:"0"),out version);
        }
        static readonly Regex HashPattern=new Regex(@"^[a-fA-F0-9]{64}$",RegexOptions.CultureInvariant);
        static bool SafeUri(Uri uri,bool api) {
            if(uri==null||!uri.IsAbsoluteUri||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo.Length!=0)return false;
            string host=uri.Host.ToLowerInvariant();
            return api?host=="api.github.com":host=="github.com"||host=="release-assets.githubusercontent.com"||host=="objects.githubusercontent.com"||host=="github-releases.githubusercontent.com";
        }
        // Explicit HTTPS-only redirect handling; never run code returned by the API.
        static byte[] Get(Uri uri,int limit,bool api) {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            for(int redirects=0;redirects<6;redirects++){
                if(!SafeUri(uri,api))throw new InvalidOperationException("Недопустимый адрес обновления.");
                var req=(HttpWebRequest)WebRequest.Create(uri);
                req.AllowAutoRedirect=false;req.Timeout=15000;req.ReadWriteTimeout=15000;
                req.UserAgent="GameSwitch/"+VersionInfo.Current;
                req.Accept=api?"application/vnd.github+json":"application/octet-stream";
                if(api)req.Headers["X-GitHub-Api-Version"]="2022-11-28";
                using(var response=(HttpWebResponse)req.GetResponse()){
                    int code=(int)response.StatusCode;
                    if(code>=300&&code<400){string dest=response.Headers["Location"];if(String.IsNullOrEmpty(dest))throw new IOException("Переадресация без адреса.");uri=new Uri(uri,dest);continue;}
                    if(code!=200||response.ContentLength>limit)throw new IOException("Недопустимый размер ответа GitHub.");
                    using(var input=response.GetResponseStream())using(var output=new MemoryStream()){
                        if(input==null)throw new IOException("Пустой ответ GitHub.");
                        byte[] buffer=new byte[32768];int n;
                        while((n=input.Read(buffer,0,buffer.Length))>0){if(output.Length+n>limit)throw new IOException("Ответ превышает допустимый размер.");output.Write(buffer,0,n);}
                        return output.ToArray();
                    }
                }
            }
            throw new IOException("Слишком много переадресаций GitHub.");
        }
        public static ReleaseInfo Check(){
            var current=CurrentAssemblyVersion();
            string api="https://api.github.com/repos/"+VersionInfo.Repository+"/releases?per_page=20";
            var serializer=new JavaScriptSerializer {MaxJsonLength=2*1024*1024};
            var releases=serializer.Deserialize<ReleaseData[]>(Encoding.UTF8.GetString(Get(new Uri(api),2*1024*1024,true)));
            var valid=new List<ReleaseInfo>();
            foreach(var release in releases??new ReleaseData[0]){
                if(release==null||release.draft)continue;
                Version version;if(!TryReleaseVersion(release.tag_name,release.prerelease,out version)||version<=current)continue;
                var asset=(release.assets??new ReleaseAsset[0]).FirstOrDefault(a=>a!=null&&a.name=="GameSwitch.exe"&&a.state=="uploaded");
                if(asset==null||asset.size<=0||asset.size>MaxExe||String.IsNullOrEmpty(asset.digest)||!asset.digest.StartsWith("sha256:",StringComparison.OrdinalIgnoreCase))continue;
                string hash=asset.digest.Substring(7);
                if(!HashPattern.IsMatch(hash))continue;
                string expected="https://github.com/"+VersionInfo.Repository+"/releases/download/"+release.tag_name+"/GameSwitch.exe";
                if(!String.Equals(asset.browser_download_url,expected,StringComparison.OrdinalIgnoreCase))continue;
                valid.Add(new ReleaseInfo{Version=version,Tag=release.tag_name,Digest=hash.ToLowerInvariant(),Size=asset.size,Download=new Uri(expected)});
            }
            return valid.OrderByDescending(x=>x.Version).FirstOrDefault();
        }
        static string Hash(string path){
            using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        static void ValidateAssembly(string path,Version version,string digest) {
            if(!HashPattern.IsMatch(digest)||!String.Equals(Hash(path),digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Контрольная сумма SHA-256 не совпадает.");
            var assembly=AssemblyName.GetAssemblyName(path);
            if(assembly.Name!="GameSwitch"||!assembly.Version.Equals(version))throw new InvalidDataException("Версия или имя EXE не соответствуют релизу.");
        }
        public static string RunningExe(){
            string path=Path.GetFullPath(Application.ExecutablePath);
            if(!File.Exists(path))throw new FileNotFoundException("EXE перемещён во время работы. Закройте GameSwitch и запустите его из новой папки.",path);
            var assembly=AssemblyName.GetAssemblyName(path);
            if(assembly.Name!="GameSwitch"||assembly.Version!=CurrentAssemblyVersion())throw new InvalidDataException("Запущенный EXE изменился. Перезапустите GameSwitch из нужной папки.");
            return path;
        }
        public static string Prepare(ReleaseInfo release,string target){
            string stage=Path.Combine(Root,Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            string file=Path.Combine(stage,"GameSwitch.new.exe");
            try{
                var bytes=Get(release.Download,MaxExe,false);
                if(bytes.Length!=release.Size)throw new InvalidDataException("Размер загруженного файла не совпадает.");
                File.WriteAllBytes(file,bytes);ValidateAssembly(file,release.Version,release.Digest);
                if(!String.Equals(target,RunningExe(),StringComparison.OrdinalIgnoreCase))throw new IOException("Путь EXE изменился. Перезапустите GameSwitch.");
                File.Copy(target,Path.Combine(stage,"Updater.exe"));
                return stage;
            }catch{try{Directory.Delete(stage,true);}catch{}throw;}
        }
        static string Quote(string arg){return "\""+arg.Replace("\"","\\\"")+"\"";}
        public static void StartApply(string stage,ReleaseInfo release,bool reopenTray,string target){
            if(File.Exists(Store.Pending))throw new InvalidOperationException("Сначала завершите переключение дисплеев.");
            if(!String.Equals(target,RunningExe(),StringComparison.OrdinalIgnoreCase))throw new IOException("Путь EXE изменился. Перезапустите GameSwitch.");
            string helper=Path.Combine(stage,"Updater.exe");
            string args="--apply-update "+Process.GetCurrentProcess().Id+" "+Quote(target)+" "+release.Version+" "+release.Digest+" "+(reopenTray?"tray":"window");
            if(Process.Start(new ProcessStartInfo(helper,args){UseShellExecute=false,WorkingDirectory=stage})==null)throw new InvalidOperationException("Не удалось запустить обновление.");
        }
        static void ReplaceFrom(string source,string target){
            string next=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.Copy(source,next,false);File.Replace(next,target,null);}
            finally{try{if(File.Exists(next))File.Delete(next);}catch{}}
        }
        public static void Apply(string[] args){
            string target=null,stage=null,backup=null;bool replaced=false;
            try{
                if(args.Length!=6)throw new ArgumentException("Неверные параметры обновления.");
                int pid;Version version;
                if(!Int32.TryParse(args[1],out pid)||pid<=0||!Version.TryParse(args[3],out version)||version<=CurrentAssemblyVersion()||!HashPattern.IsMatch(args[4]))throw new ArgumentException("Неверная версия или контрольная сумма.");
                target=Path.GetFullPath(args[2]);
                stage=Path.GetDirectoryName(Application.ExecutablePath);
                Guid id;
                if(!String.Equals(Path.GetDirectoryName(stage),Root,StringComparison.OrdinalIgnoreCase)||!Guid.TryParseExact(Path.GetFileName(stage),"N",out id)||Path.GetFileName(Application.ExecutablePath)!="Updater.exe")
                    throw new InvalidOperationException("Недопустимая папка обновления.");
                string staged=Path.Combine(stage,"GameSwitch.new.exe");
                backup=Path.Combine(stage,"Previous.exe");
                ValidateAssembly(staged,version,args[4]);
                try{using(var previous=Process.GetProcessById(pid)){
                    if(!previous.WaitForExit(60000))throw new IOException("GameSwitch не завершился. Попробуйте обновить позже.");
                }}catch(ArgumentException){}
                using(var mutex=new Mutex(false,"Local\\GameSwitch_V1")){
                    bool acquired=false;
                    try{
                        try{acquired=mutex.WaitOne(15000);}catch(AbandonedMutexException){acquired=true;}
                        if(!acquired||File.Exists(Store.Pending))throw new InvalidOperationException("GameSwitch занят восстановлением дисплеев.");
                        var oldAssembly=AssemblyName.GetAssemblyName(target);
                        if(oldAssembly.Name!="GameSwitch"||oldAssembly.Version!=CurrentAssemblyVersion()||Hash(target)!=Hash(Application.ExecutablePath))throw new InvalidDataException("Исходный файл изменился.");
                        File.Copy(target,backup,false);
                        ValidateAssembly(staged,version,args[4]);
                        ReplaceFrom(staged,target);replaced=true;
                        ValidateAssembly(target,version,args[4]);
                        Store.Log("Updated to "+version);
                    }finally{if(acquired)mutex.ReleaseMutex();}
                }
                var launch=new ProcessStartInfo(target,args[5]=="tray"?"--tray":""){UseShellExecute=true,WorkingDirectory=Path.GetDirectoryName(target)};
                if(Process.Start(launch)==null)throw new IOException("Не удалось открыть новую версию.");
            }catch(Exception ex){
                Store.Log("Update: "+ex);
                if(replaced&&backup!=null&&File.Exists(backup)){
                    try{ReplaceFrom(backup,target);Store.Log("Update rolled back");Process.Start(new ProcessStartInfo(target){UseShellExecute=true});}
                    catch(Exception recovery){Store.Log("Update rollback: "+recovery);MessageBox.Show("Не удалось восстановить EXE. Резервная копия: "+backup,"GameSwitch");}
                }
                MessageBox.Show("Обновление не установлено: "+ex.Message,"GameSwitch",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        }
        public static void Cleanup(){
            try{
                if(!Directory.Exists(Root))return;
                foreach(string dir in Directory.GetDirectories(Root)){
                    Guid id;
                    if(Guid.TryParseExact(Path.GetFileName(dir),"N",out id)&&Directory.GetCreationTimeUtc(dir)<DateTime.UtcNow.AddDays(-7))try{Directory.Delete(dir,true);}catch{}
                }
            }catch{}
        }
    }
}

