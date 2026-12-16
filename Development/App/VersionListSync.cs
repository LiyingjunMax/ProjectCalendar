using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using ProjectCalendar.Core;

namespace ProjectCalendar
{
    // Keep a local Excel validation list. Only use successful snapshots for the selected files.
    internal sealed class VersionListSync : IDisposable
    {
        private readonly ScheduleStore store;
        private readonly Preferences prefs;
        private readonly DispatcherTimer retry=new DispatcherTimer { Interval=TimeSpan.FromSeconds(2) };
        private bool disposed,queued;
        internal Task Pending { get; private set; }=Task.CompletedTask;
        internal string Notice { get; private set; }="";
        internal event Action StatusChanged;

        internal VersionListSync(ScheduleStore store,Preferences prefs)
        {
            this.store=store;
            this.prefs=prefs;
            store.Changed+=Queue;
            retry.Tick+=(s,e)=>Queue();
        }

        private void Queue()
        {
            retry.Stop();
            if(disposed) return;
            queued=true;
            if(Pending.IsCompleted) Pending=Update();
        }

        private bool Current(WorkbookKind kind) =>
            string.Equals(store.Source(kind).LastLoadedPath,prefs.Workbook(kind),StringComparison.OrdinalIgnoreCase);

        private void ShowNotice(string value)
        {
            if(Notice==value) return;
            Notice=value;
            StatusChanged?.Invoke();
        }

        private async Task Update()
        {
            // Deliver new requests in order, coalescing changes that arrive while saving.
            while(queued && !disposed)
            {
                queued=false;
                if(store.Error!="" || !Current(WorkbookKind.Team) || !Current(WorkbookKind.Personal))
                {
                    ShowNotice("");
                    continue;
                }
                string file=store.Personal.LastLoadedPath;
                var names=store.Team.Data.Versions.Select(v=>v.Name).ToArray();
                string message="";
                bool busy=false;
                try { await Task.Run(()=>PersonalVersionList.Update(file,names)); }
                catch(InvalidDataException e) { message="版本下拉未更新。"+e.Message; }
                catch(UnauthorizedAccessException) { message="版本下拉未更新，请检查个人表的写入权限。"; }
                catch(IOException) { busy=true; message="请保存并关闭个人表，日历将自动重试更新版本下拉。"; }
                catch(Exception) { message="版本下拉未更新，请检查个人表的格式。"; }
                if(disposed || queued || !Current(WorkbookKind.Team) || !Current(WorkbookKind.Personal)) continue;
                if(busy) retry.Start();
                ShowNotice(message);
            }
        }

        public void Dispose()
        {
            disposed=true;
            store.Changed-=Queue;
            retry.Stop();
        }
    }
}
