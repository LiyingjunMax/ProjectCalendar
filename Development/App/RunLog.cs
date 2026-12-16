using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace ProjectCalendar
{
    // Only the primary instance owns the run marker. Write and close each entry
    // immediately so an abrupt shutdown cannot lose a buffered session.
    internal sealed class RunLog
    {
        private const int SizeLimit=1024*1024;
        private readonly object sync=new object();
        private readonly string marker,identity;
        internal string Folder { get; }
        internal string FileName { get; }

        internal RunLog(string folder=null)
        {
            Folder=folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ProjectCalendar","Logs");
            FileName=Path.Combine(Folder,"calendar.log");
            marker=Path.Combine(Folder,"running");
            using(var process=Process.GetCurrentProcess())
                identity=" v"+typeof(RunLog).Assembly.GetName().Version.ToString(3)+" PID="+process.Id+" ";
        }

        private static string Now()=>DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz",CultureInfo.InvariantCulture);

        internal void Start()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                if(File.Exists(marker)) Write("上次运行未记录退出，原因未知。");
                File.WriteAllText(marker,Now()+identity);
            }
            catch(Exception) { /* Logging must not prevent the calendar from opening. */ }
            Write("启动");
        }

        internal void Finish(string reason)
        {
            if(!Write(reason)) return;
            try { File.Delete(marker); }
            catch(Exception) { /* A leftover marker is inconclusive. */ }
        }

        // Only pass fixed event labels. Exception messages may contain cell values
        // or workbook paths, so keep the type, code and method stack without file names.
        internal bool Write(string label,Exception error=null)
        {
            try
            {
                var text=new StringBuilder(Now()).Append(identity).AppendLine(label);
                for(int level=0;error!=null && level<5;level++,error=error.InnerException)
                {
                    text.Append("  ").Append(error.GetType().FullName).Append(" 0x")
                        .AppendLine(error.HResult.ToString("X8",CultureInfo.InvariantCulture));
                    text.AppendLine(new StackTrace(error,false).ToString());
                }
                if(text.Length>16384) text.Length=16384;
                lock(sync)
                {
                    Directory.CreateDirectory(Folder);
                    var file=new FileInfo(FileName);
                    if(file.Exists && file.Length>=SizeLimit)
                    {
                        File.Delete(FileName+".old");
                        File.Move(FileName,FileName+".old");
                    }
                    File.AppendAllText(FileName,text.ToString(),Encoding.UTF8);
                }
                return true;
            }
            catch(Exception) { return false; }
        }
    }
}
