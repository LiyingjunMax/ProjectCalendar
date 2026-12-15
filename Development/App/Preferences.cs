using System;
using System.IO;
using System.Xml.Serialization;
using Microsoft.Win32;

namespace ProjectCalendar
{
    public enum CalendarStyle { Clear, Song, Mono }

    public sealed class Preferences
    {
        // Opacity applies to the desktop glass tint only. Content stays at full opacity.
        internal const double DefaultGlass=0.10;
        public double Glass { get; set; }=DefaultGlass;
        public bool Frosted { get; set; }
        public bool DarkText { get; set; }
        public CalendarStyle Style { get; set; }
        public double Scale { get; set; }=1;
        public int? Left { get; set; }
        public int? Top { get; set; }
        public bool ShowDesktop { get; set; }=true;
        public string CustomPath { get; set; }
        public static string TemplatePath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"项目日历.xlsx");
        [XmlIgnore] public string Workbook => string.IsNullOrEmpty(CustomPath) ? TemplatePath : CustomPath;
        private const string AutoKey=@"Software\Microsoft\Windows\CurrentVersion\Run", AutoName="ProjectCalendar";
        private static readonly string ConfigFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ProjectCalendar","settings.xml");

        internal static Preferences Load(string path=null)
        {
            path=path??ConfigFile;
            if(!File.Exists(path)) return new Preferences();
            try
            {
                using(var stream=File.OpenRead(path))
                {
                    var p=(Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(stream);
                    if(!(p.Scale>=0.70 && p.Scale<=1.5)) p.Scale=1;
                    // 0.82 was the solid-panel default and was not a slider step.
                    if(!(p.Glass>=0 && p.Glass<=1) || p.Glass==0.82) p.Glass=DefaultGlass;
                    if(!string.IsNullOrWhiteSpace(p.CustomPath) &&
                        (!Path.IsPathRooted(p.CustomPath) || !p.CustomPath.EndsWith(".xlsx",StringComparison.OrdinalIgnoreCase)))
                        p.CustomPath=null;
                    return p;
                }
            }
            catch(Exception) { return new Preferences(); }
        }
        internal void Save(string path=null)
        {
            path=path??ConfigFile;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+".new";
            using(var stream=File.Create(temp)) new XmlSerializer(typeof(Preferences)).Serialize(stream,this);
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
        internal static bool AutoStart
        {
            get
            {
                try
                {
                    using(var key=Registry.CurrentUser.OpenSubKey(AutoKey))
                        return string.Equals((string)key?.GetValue(AutoName),LaunchCommand,StringComparison.OrdinalIgnoreCase);
                }
                catch(Exception) { return false; }
            }
            set
            {
                using(var key=Registry.CurrentUser.CreateSubKey(AutoKey))
                {
                    if(value) key.SetValue(AutoName,LaunchCommand);
                    else key.DeleteValue(AutoName,false);
                }
            }
        }
        private static string LaunchCommand => "\""+System.Windows.Forms.Application.ExecutablePath+"\"";
    }
}
