using System;
using System.IO;

namespace ProjectCalendar.Tests
{
    internal static class RunLogTests
    {
        private static void Check(bool ok,string scenario)
        {
            if(!ok) throw new InvalidOperationException("Run log: "+scenario);
        }

        internal static void Run()
        {
            string folder=Path.Combine(Path.GetTempPath(),"calendar-log-"+Guid.NewGuid().ToString("N"));
            var log=new RunLog(folder);
            const string incomplete="上次运行未记录退出";
            try
            {
                log.Start();
                log.Finish("正常退出");
                log.Start();
                string text=File.ReadAllText(log.FileName);
                Check(text.Contains("PID=") && text.Contains("正常退出") && !text.Contains(incomplete),"clean exit");
                // Simulate loss of the primary process without changing the real session.
                log=new RunLog(folder);
                log.Start();
                Check(File.ReadAllText(log.FileName).Contains(incomplete),"unfinished run");
                try { throw new InvalidOperationException("private task text",new IOException("private path")); }
                catch(Exception ex) { Check(log.Write("界面异常",ex),"exception saved"); }
                text=File.ReadAllText(log.FileName);
                Check(text.Contains("InvalidOperationException") && text.Contains("IOException") &&
                    text.Contains("RunLogTests") && !text.Contains("private") && !text.Contains(folder),"stack without data");
                File.WriteAllText(log.FileName,new string('a',1024*1024));
                log.Finish("异常退出");
                Check(File.Exists(log.FileName+".old") && File.ReadAllText(log.FileName).Contains("异常退出"),"rotation");
                var blocked=new RunLog(log.FileName);
                blocked.Start();
                Check(!blocked.Write("启动完成"),"unwritable folder does not crash");
                blocked.Finish("正常退出");
            }
            finally { if(Directory.Exists(folder)) Directory.Delete(folder,true); }
            Console.WriteLine("OK  Run log, clean and interrupted sessions, safe exception details, rotation and fallback");
        }
    }
}
