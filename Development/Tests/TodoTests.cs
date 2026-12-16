using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCalendar.Core;

namespace ProjectCalendar.Tests
{
    internal static class TodoTests
    {
        private static void Check(bool pass, string message)
        {
            if (!pass) throw new InvalidOperationException("Weekly todos: " + message);
        }

        internal static void Run()
        {
            string storage = Path.Combine(Path.GetTempPath(), "calendar-todos-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                TestWeek(storage);
                TestCarryover(storage);
                TestRemaining(storage);
                TestPersistence(storage);
                TestFailedWrite(storage);
                File.WriteAllText(storage, "");
                var empty = new WeeklyTodos(storage);
                empty.Sync(null, null, DateTime.Today);
                Check(empty.Items.Count == 0 && empty.Remaining.Count == 0 && empty.DoneCount == 0 &&
                    !empty.Done(null), "empty state");
            }
            finally { File.Delete(storage); }
            Console.WriteLine("OK  Weekly, overdue and upcoming todos, sorting, undo, persistence and rollback");
        }

        private static readonly DateTime Monday = new DateTime(2026, 12, 28);

        private static Milestone TaskAt(int offset, string title, string owner = "") =>
            new Milestone(Monday.AddDays(offset), title, MilestoneKind.Custom, "示例 1.0", owner, "示例备注");

        private static Schedule Sheet(params Milestone[] rows) =>
            new Schedule(new List<ProjectVersion>(), rows.ToList(), new Dictionary<DateTime, DayInfo>());

        private static void TestWeek(string storage)
        {
            var prior = TaskAt(-1, "上周");
            var first = TaskAt(0, "周一");
            var last = TaskAt(6, "周日");
            var next = TaskAt(7, "下周");
            var holiday = TaskAt(4, "元旦值班");
            var schedule = Sheet(last, next, holiday, prior, first, TaskAt(2, "   "),
                new Milestone(Monday, "团队活动", MilestoneKind.Team, "示例 1.0"),
                new Milestone(Monday, "美术", MilestoneKind.Art, "示例 1.0"));
            var todos = new WeeklyTodos(storage);
            todos.Sync("Weekly.xlsx", schedule, Monday);
            Check(todos.Items.SequenceEqual(new[] { prior, first, holiday, last }), "unfinished work before Monday to Sunday");
            todos.Sync("Weekly.xlsx", schedule, Monday.AddDays(7).AddSeconds(-1));
            Check(todos.Items.SequenceEqual(new[] { prior, first, holiday, last }), "Sunday before midnight");
            todos.Sync("Weekly.xlsx", schedule, Monday.AddDays(7));
            Check(todos.Items.SequenceEqual(new[] { prior, first, holiday, last, next }) && todos.Remaining.Count == 0 &&
                todos.IsCarryover(last) && !todos.IsCarryover(next), "unfinished tasks carried over across New Year");
            todos.Toggle(TaskAt(6, "周日"));
            Check(!File.Exists(storage), "stale task ignored");
            todos.Sync("Weekly.xlsx", schedule, Monday.AddSeconds(-1));
            Check(todos.Items.Single() == prior, "previous Sunday");
        }

        private static void TestCarryover(string storage)
        {
            const string path = "Carry.xlsx";
            var older = TaskAt(-10, "归档清单");
            var first = TaskAt(-1, "整理材料");
            var duplicate = TaskAt(-1, "整理材料");
            var current = TaskAt(0, "本周会议");
            var next = TaskAt(7, "下周计划");
            var schedule = Sheet(first, next, older, current, duplicate, TaskAt(-2, " "),
                new Milestone(Monday.AddDays(-2), "团建", MilestoneKind.Team, ""),
                new Milestone(Monday.AddDays(-2), "上线", MilestoneKind.Release, ""));
            var todos = new WeeklyTodos(storage);
            todos.Sync(path, schedule, Monday.AddDays(-1));
            todos.Toggle(duplicate);
            Check(todos.Items.SequenceEqual(new[] { older, first, duplicate }) && todos.DoneCount == 1,
                "completion is visible until Monday");
            todos.Sync(path, schedule, Monday);
            Check(todos.Items.SequenceEqual(new[] { older, first, current }) && todos.DoneCount == 0 &&
                todos.Remaining.Single() == next, "only unfinished older rows are carried, once per occurrence");
            todos.Toggle(current);
            todos.Toggle(older);
            Check(todos.Items.SequenceEqual(new[] { first, current }) && todos.DoneCount == 1 && todos.Done(older),
                "prior completion disappears and current completion remains");
            todos.Toggle(older);
            Check(todos.Items.SequenceEqual(new[] { older, first, current }), "undo restores original position");
            todos.Toggle(older);
            var reopened = new WeeklyTodos(storage);
            reopened.Sync(path, schedule, Monday.AddDays(7));
            Check(reopened.Items.SequenceEqual(new[] { first, next }) && reopened.Done(duplicate) &&
                reopened.Done(older) && reopened.Done(current) && reopened.DoneCount == 0,
                "prior completions stay hidden on restart and subsequent rollover");
            reopened.Toggle(first);
            reopened.Sync(path, schedule, Monday.AddDays(7));
            Check(reopened.Items.Single() == next, "only current tasks after clearing carryover");
        }

        private static void TestRemaining(string storage)
        {
            const string path = "Upcoming.xlsx";
            var current = TaskAt(6, "本周日");
            var first = TaskAt(7, "下周一");
            var second = TaskAt(7, "同日第二项");
            var later = TaskAt(35, "下月");
            var prior = TaskAt(-1, "已过期");
            var schedule = Sheet(later, current, first, prior, TaskAt(10, " "),
                new Milestone(Monday.AddDays(8), "团建日", MilestoneKind.Team, ""),
                new Milestone(Monday.AddDays(9), "正式上线", MilestoneKind.Release, "示例 1.0"), second);
            var todos = new WeeklyTodos(storage);
            todos.Sync(path, schedule, Monday.AddDays(7).AddTicks(-1));
            Check(todos.Items.SequenceEqual(new[] { prior, current }) && todos.Remaining.SequenceEqual(new[] { first, second, later }),
                "future personal tasks only, chronological and stable for tied dates");
            todos.Toggle(first);
            Check(todos.Done(first) && todos.DoneCount == 0 && todos.Remaining.SequenceEqual(new[] { second, later }),
                "completing ahead of time hides the task without changing weekly progress");
            var reopened = new WeeklyTodos(storage);
            reopened.Sync(path, schedule, Monday);
            Check(reopened.Remaining.SequenceEqual(new[] { second, later }), "future completion survives restart");
            reopened.Sync(path, schedule, Monday.AddDays(7));
            Check(reopened.Items.SequenceEqual(new[] { prior, current, first, second }) && reopened.DoneCount == 1 &&
                reopened.Done(first) && reopened.Remaining.Single() == later, "advance completion follows week rollover");
            reopened.Sync(path, schedule, Monday);
            reopened.Toggle(first);
            Check(!reopened.Done(first) && reopened.Remaining.SequenceEqual(new[] { first, second, later }),
                "undo restores date order");
        }

        private static void TestPersistence(string storage)
        {
            var one = TaskAt(1, "提交评审", "设计组");
            var two = TaskAt(1, "提交评审", "测试组");
            var three = TaskAt(1, "提交评审", "设计组");
            var todos = new WeeklyTodos(storage);
            todos.Sync("PrivateBook.xlsx", Sheet(one, two, three), Monday);
            todos.Toggle(two);
            todos.Toggle(three);
            Check(todos.DoneCount == 2 && !todos.Done(one) && todos.Done(two) && todos.Done(three),
                "same title and identical rows are independent");
            var xml = File.ReadAllText(storage);
            Check(!xml.Contains("提交评审") && !xml.Contains("设计组") && !xml.Contains("示例备注")
                && !xml.Contains("PrivateBook") && !xml.Contains("示例 1.0"), "hash-only storage");

            var reopened = new WeeklyTodos(storage);
            var refreshed = Sheet(TaskAt(1, "提交评审", "测试组"), TaskAt(1, "新增"),
                TaskAt(1, "提交评审", "设计组"), TaskAt(1, "提交评审", "设计组"));
            reopened.Sync("privatebook.xlsx", refreshed, Monday.AddDays(3));
            Check(reopened.DoneCount == 2 && reopened.Done(reopened.Items[0]) && reopened.Done(reopened.Items[3]),
                "restart, inserted rows, case-insensitive path, reordering");
            reopened.Sync("OtherBook.xlsx", refreshed, Monday);
            Check(reopened.DoneCount == 0, "workbooks isolated");
            reopened.Toggle(reopened.Items[1]);
            reopened.Sync("PrivateBook.xlsx", refreshed, Monday);
            Check(reopened.DoneCount == 2, "switching preserves completed tasks");
            reopened.Toggle(reopened.Items[0]);
            var restored = new WeeklyTodos(storage);
            restored.Sync("PrivateBook.xlsx", refreshed, Monday);
            Check(restored.DoneCount == 1 && restored.Done(restored.Items[3]), "uncheck persisted");
            restored.Sync("OtherBook.xlsx", refreshed, Monday);
            Check(restored.DoneCount == 1 && restored.Done(restored.Items[1]), "other workbook preserved");
        }

        private static void TestFailedWrite(string storage)
        {
            var row = TaskAt(-1, "锁定测试");
            var todos = new WeeklyTodos(storage);
            todos.Sync("Locked.xlsx", Sheet(row), Monday);
            var previous = File.ReadAllBytes(storage);
            bool failed = false;
            using (File.Open(storage, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try { todos.Toggle(row); }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
            }
            Check(failed && !todos.Done(row) && todos.Items.Single() == row && todos.DoneCount == 0 &&
                File.ReadAllBytes(storage).SequenceEqual(previous),
                "storage failure leaves memory and disk intact");
            Check(!Directory.EnumerateFiles(Path.GetDirectoryName(storage), Path.GetFileName(storage) + ".*.tmp").Any(),
                "failed temporary write cleaned up");
            todos.Toggle(row);
            Check(todos.Done(row) && todos.Items.Count == 0, "retry after unlock");
        }
    }
}
