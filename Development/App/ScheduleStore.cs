using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;
using ProjectCalendar.Core;

namespace ProjectCalendar
{
    // Publish a new combined view only when one of the two good snapshots changes.
    internal sealed class ScheduleStore : IDisposable
    {
        internal readonly WorkbookSource Team=new WorkbookSource(WorkbookKind.Team);
        internal readonly WorkbookSource Personal=new WorkbookSource(WorkbookKind.Personal);
        public Schedule Data { get; private set; }=Schedule.Empty;
        private Schedule team=Schedule.Empty,personal=Schedule.Empty;
        public string Error => (Team.Error+"\n"+Personal.Error).Trim();
        public DateTime? LastRead => !Team.LastRead.HasValue || !Personal.LastRead.HasValue ? null :
            Team.LastRead>Personal.LastRead ? Team.LastRead : Personal.LastRead;
        public event Action Changed;
        internal ScheduleStore()
        {
            Team.Changed+=Combine;
            Personal.Changed+=Combine;
        }
        internal WorkbookSource Source(WorkbookKind kind) => kind==WorkbookKind.Team ? Team : Personal;
        internal void Observe(Preferences prefs)
        {
            Team.Observe(prefs.Workbook(WorkbookKind.Team));
            Personal.Observe(prefs.Workbook(WorkbookKind.Personal));
        }
        internal void Refresh() { Team.Refresh(); Personal.Refresh(); }
        private void Combine()
        {
            if(Team.Data!=team || Personal.Data!=personal)
            {
                team=Team.Data;
                personal=Personal.Data;
                Data=Schedule.Merge(team,personal);
            }
            Changed?.Invoke();
        }
        public void Dispose() { Team.Dispose(); Personal.Dispose(); }
    }

    // Each workbook has an independent watcher, retry budget and revision number.
    internal sealed class WorkbookSource : IDisposable
    {
        private readonly WorkbookKind kind;
        public Schedule Data { get; private set; }=Schedule.Empty;
        public string Error { get; private set; }="";
        public DateTime? LastRead { get; private set; }
        public string LastLoadedPath { get; private set; }
        public event Action Changed;
        private readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
        private readonly DispatcherTimer settle=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(270) };
        private readonly DispatcherTimer poll=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(1100) };
        private string file;
        private FileSystemWatcher watch;
        private long stamp;
        private int revision;
        private bool disposed;
        private int retry;

        internal WorkbookSource(WorkbookKind kind)
        {
            this.kind=kind;
            settle.Tick+=(s,e)=>{ settle.Stop(); Refresh(); };
            poll.Tick+=(s,e)=>{
                long now=Stamp();
                // Also catch replacement on filesystems where rename events are unreliable.
                if(now!=stamp) { stamp=now; if(!settle.IsEnabled) Refresh(); }
                else if(retry>0 && --retry==0) Refresh();
            };
        }
        internal void Observe(string path)
        {
            watch?.Dispose();
            watch=null;
            file=path;
            try {
                watch=new FileSystemWatcher(Path.GetDirectoryName(file), Path.GetFileName(file)){
                    NotifyFilter=NotifyFilters.FileName|NotifyFilters.LastWrite|NotifyFilters.Size
                };
                watch.Changed+=Touched;
                watch.Created+=Touched;
                watch.Renamed+=Touched;
                watch.Deleted+=Touched;
                watch.EnableRaisingEvents=true;
            } catch(Exception) { watch?.Dispose(); watch=null; } // Polling still works if the directory is missing.
            poll.Start();
            Refresh();
        }
        private void Touched(object sender, FileSystemEventArgs args)
        {
            ui.BeginInvoke((Action)(()=>{
                if(disposed || sender!=watch) return;
                ++revision;
                settle.Stop();
                settle.Start();
            }));
        }
        private long Stamp()
        {
            try {
                var f=new FileInfo(file);
                return f.Exists ? f.LastWriteTimeUtc.Ticks ^ f.Length : 0;
            } catch(Exception) { return 0; }
        }
        internal async void Refresh()
        {
            if(disposed || file==null) return;
            settle.Stop();
            var tag=++revision;
            string path=file;
            stamp=Stamp();
            retry=0;
            for(int attempt=0;attempt<4;attempt++)
            {
                try
                {
                    var updated=await Task.Run(()=>ExcelScheduleReader.Load(path,kind));
                    if(disposed || tag!=revision) return;
                    Data=updated;
                    LastLoadedPath=path;
                    Error="";
                    LastRead=DateTime.Now;
                    break;
                }
                catch(Exception e)
                {
                    if(disposed || tag!=revision) return;
                    if(attempt<3)
                    {
                        await Task.Delay(140*(attempt+1));
                        if(disposed || tag!=revision) return;
                        continue;
                    }
                    Error=Preferences.Title(kind)+" · "+Describe(e);
                    if(!(e is InvalidDataException)) retry=6;
                }
            }
            Changed?.Invoke();
        }
        internal static string Describe(Exception e)
        {
            if(e is FileNotFoundException || e is DirectoryNotFoundException) return "找不到排期表，请在设置中重新选择 Excel 文件。";
            if(e is UnauthorizedAccessException) return "无法访问排期表，请检查读取权限。";
            if(e is InvalidDataException) return e.Message;
            if(e is IOException) return "排期表正在保存或被占用，稍后会自动重试。";
            return "排期表读取失败。"+e.Message;
        }
        public void Dispose()
        {
            disposed=true;
            ++revision;
            watch?.Dispose();
            poll.Stop();
            settle.Stop();
        }
    }
}
