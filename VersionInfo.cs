using System.Reflection;
[assembly: AssemblyTitle("GameSwitch")]
[assembly: AssemblyProduct("GameSwitch DEV")]
[assembly: AssemblyDescription("Monitor, TV and audio switcher for Windows")]
[assembly: AssemblyVersion("0.2.8.14")]
[assembly: AssemblyFileVersion("0.2.8.14")]
namespace GameSwitch {
    internal static class VersionInfo {
        public const string Current = "0.2.8.14";
        public const string Display = "0.2.8-dev.14";
        public const string DataFolder = "GameSwitch-dev";
        public static bool IsDev {get{return Display.Contains("-dev.");}}
        public const bool ControllerIsolation = true;
        public const string Repository = "Esquizy/GameSwitch";
    }
}





