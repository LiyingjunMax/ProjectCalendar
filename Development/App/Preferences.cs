using System;
using System.IO;
using System.Xml.Serialization;
using Microsoft.Win32;
using ProjectCalendar.Core;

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
        public int DesktopMonths { get; set; }=1;
        public int? Left { get; set; }
        public int? Top { get; set; }
        public bool ShowDesktop { get; set; }=true;
        public string TeamPath { get; set; }
        public string PersonalPath { get; set; }
        internal static string Title(WorkbookKind kind) => kind==WorkbookKind.Team ? "团队排期" : "个人节点";
        internal static string Template(WorkbookKind kind) =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Title(kind)+".xlsx");
        internal string Workbook(WorkbookKind kind) =>
            (kind==WorkbookKind.Team ? TeamPath : PersonalPath) ?? Template(kind);

        private static bool ValidPath(string path) => !string.IsNullOrWhiteSpace(path) &&
            path.IndexOfAny(Path.GetInvalidPathChars())<0 && Path.IsPathRooted(path) &&
            string.Equals(Path.GetExtension(path),".xlsx",StringComparison.OrdinalIgnoreCase) &&
            !Path.GetFileName(path).StartsWith("~$",StringComparison.Ordinal);

        internal async System.Threading.Tasks.Task SelectWorkbook(WorkbookKind kind,string path)
        {
            if(!ValidPath(path)) throw new InvalidDataException("请选择已保存的 .xlsx 工作簿。");
            path=Path.GetFullPath(path);
            var other=kind==WorkbookKind.Team ? WorkbookKind.Personal : WorkbookKind.Team;
            if(string.Equals(path,Path.GetFullPath(Workbook(other)),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("团队排期和个人节点需要使用不同的文件。");
            // An invalid or swapped file must never replace the working selection.
            await System.Threading.Tasks.Task.Run(()=>ExcelScheduleReader.Load(path,kind));
            string value=string.Equals(path,Template(kind),StringComparison.OrdinalIgnoreCase) ? null : path;
            if(kind==WorkbookKind.Team) TeamPath=value;
            else PersonalPath=value;
        }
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
                    if(p.DesktopMonths<1 || p.DesktopMonths>4) p.DesktopMonths=1;
                    // 0.82 was the solid-panel default and was not a slider step.
                    if(!(p.Glass>=0 && p.Glass<=1) || p.Glass==0.82) p.Glass=DefaultGlass;
                    if(!ValidPath(p.TeamPath)) p.TeamPath=null;
                    if(!ValidPath(p.PersonalPath)) p.PersonalPath=null;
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
