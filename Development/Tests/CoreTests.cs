using System;
using System.Globalization;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using ProjectCalendar.Core;

namespace ProjectCalendar.Tests
{
    public static class CoreTests
    {
        private static void Check(bool condition, string reason)
        {
            if (!condition) throw new InvalidOperationException("Core test failed: " + reason);
        }

        public static void Run()
        {
            TestCalendar();
            TestFestivals();
            var path = Path.Combine(Path.GetTempPath(), "calendar-" + Guid.NewGuid().ToString("N") + ".xlsx");
            try
            {
                TestSchedule(path);
                TestVersionHeaders(path);
                TestHolidayPeriods(path);
                TestBackgrounds(path);
                TestErrors(path);
            }
            finally
            {
                File.Delete(path);
            }
            Console.WriteLine("OK  Core calendar, Excel, validation, festivals and holiday periods");
        }

        private static void TestCalendar()
        {
            var schedule = Schedule.Empty;
            var from = new DateTime(2026, 12, 11);
            var today = new DateTime(2026, 12, 15, 9, 30, 0);
            var art = new DateTime(2027, 1, 8);
            var release = new DateTime(2027, 1, 22);
            Check(schedule.Workdays(from, release) == 29, "跨年可用工作日");
            Check((art - today.Date).Days == 24 && schedule.Workdays(today, art) == 17, "含当日的美术倒计时");
            Check(schedule.Workdays(art, art.AddDays(1)) == 1, "包含开始、不含周六发布日");
            Check(schedule.Workdays(art, art) == 0 && schedule.Workdays(art, today) == 0, "零天或已过期");
            Check(schedule.Workdays(new DateTime(2026, 1, 1), new DateTime(2027, 1, 1)) == 248, "2026 全年");
            Check(schedule.Workdays(new DateTime(2027, 1, 1), new DateTime(2028, 1, 1)) == 248, "2027 全年");
            Check(schedule.Day(new DateTime(2026, 2, 28)).Badge == "班", "春节周六补班");
            Check(schedule.Day(new DateTime(2027, 1, 31)).IsWorkday, "春节周日补班");
            Check(schedule.Day(new DateTime(2027, 2, 5)).Badge == "休", "除夕放假");
            Check(!schedule.Day(new DateTime(2027, 1, 10)).IsWorkday, "普通周末");
            var nextYear = new DateTime(2028, 1, 1);
            Check(!schedule.IsEstimated(release, nextYear) && schedule.IsEstimated(release, nextYear.AddDays(1)),
                "未公布年份的边界");
            Check(schedule.Day(nextYear).IsEstimated && !schedule.Day(nextYear).IsWorkday, "未公布时默认双休");
            Check(LunarCalendar.Full(today) == "十一月初七" && LunarCalendar.Short(today) == "初七", "公历转农历");
            Check(LunarCalendar.Full(new DateTime(2027, 2, 6)) == "正月初一", "农历新年");
            Check(LunarCalendar.Short(new DateTime(2025, 7, 25)) == "闰六月", "闰月");
            Check(LunarCalendar.Full(new DateTime(2025, 8, 23)) == "七月初一", "闰月之后");
            Check(LunarCalendar.Full(DateTime.MaxValue) == "", "农历有效范围之外");
        }

        private static void TestFestivals()
        {
            Check(FestivalCalendar.Name(new DateTime(2026, 12, 22)) == "冬至", "冬至");
            Check(FestivalCalendar.Name(new DateTime(2028, 12, 21)) == "冬至", "闰年冬至");
            Check(FestivalCalendar.Name(new DateTime(2026, 12, 25)) == "圣诞节", "公历节日");
            Check(FestivalCalendar.Name(new DateTime(2027, 1, 1)) == "元旦", "元旦");
            Check(FestivalCalendar.Name(new DateTime(2027, 2, 5, 23, 30, 0)) == "除夕", "腊月二十九除夕");
            Check(FestivalCalendar.Name(new DateTime(2024, 2, 9)) == "除夕", "腊月三十除夕");
            Check(FestivalCalendar.Name(new DateTime(2027, 2, 6)) == "春节", "春节");
            Check(FestivalCalendar.Name(new DateTime(2027, 2, 20)) == "元宵节", "元宵节");
            Check(FestivalCalendar.Name(new DateTime(2027, 4, 5)) == "清明节", "清明节");
            Check(FestivalCalendar.Name(new DateTime(2027, 6, 9)) == "端午节", "端午节");
            Check(FestivalCalendar.Name(new DateTime(2027, 9, 15)) == "中秋节", "中秋节");
            Check(FestivalCalendar.Name(new DateTime(2025, 10, 6)) == "中秋节", "闰月后的中秋节");
            Check(FestivalCalendar.Name(new DateTime(2027, 5, 9)) == "母亲节", "母亲节");
            Check(FestivalCalendar.Name(DateTime.MaxValue) == "", "超出农历范围");
            Check(Schedule.Empty.Day(new DateTime(2026, 12, 22)).IsWorkday, "节气与工休独立");
            for (int year = 2020; year <= 2040; year++)
            {
                for (int month = 1; month <= 12; month++)
                {
                    int count = Enumerable.Range(1, DateTime.DaysInMonth(year, month))
                        .Count(day => FestivalCalendar.SolarTerm(new DateTime(year, month, day)) != "");
                    Check(count == 2, "每月两个节气");
                }
            }
        }

        private static void TestSchedule(string path)
        {
            Fixture(path, (versions, tasks, days) =>
            {
                versions.Append(Input(6, "示例 1.0", 46367, "2027/1/8", "2027-1-13", "2027年1月18日",
                    "2027-01-22", 100, "示例备注"));
                versions.Append(Input(7, "1.20", "2027-01-01", null, null, null, "2027-01-09", 0));
                tasks.Append(Input(6, "2027-01-08", "提测", "示例 1.0", "测试组", "下午"));
                tasks.Append(Input(7, "2027-01-08T23:00:00-08:00", "周会"));
                tasks.Append(Input(8, null, null, null, null, null, null, "表外内容"));
                days.Append(Input(6, "2027-01-01", "上班", "值班"));
                days.Append(Input(7, "2027-01-10", "上班"));
                days.Append(Input(8, "2027-01-11", "休息", "调休"));
            });
            Schedule schedule;
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                schedule = ExcelScheduleReader.Load(path);
            var release = new DateTime(2027, 1, 22);
            var version = schedule.Current(release);
            var day = new DateTime(2027, 1, 8, 18, 0, 0);
            Check(schedule.Versions.Count == 2 && schedule.Milestones.Count == 7, "总条数，忽略表外提示");
            Check(version.Name == "示例 1.0" && version.Start == new DateTime(2026, 12, 11)
                && version.TotalDays == 42, "Excel 日期序列和版本周期");
            Check(version.Milestones.Where(m => m.Kind != MilestoneKind.Custom).All(m => m.Note == ""),
                "旧版备注不复制到节点");
            Check(schedule.Current(day).Name == "1.20", "重叠版本与文本版本号");
            Check(schedule.Current(day.AddDays(1)).Name == "1.20" && schedule.Current(day.AddDays(2)) == version,
                "正式发布次日切换");
            Check(schedule.Current(release.AddDays(1)) == null && schedule.Next(release.AddDays(1)) == null, "无在研或后续节点");
            Check(schedule.On(day).Count == 3 && schedule.On(day.AddDays(-1)).Count == 0, "同日多节点");
            Check(schedule.Background(day) == "", "兼容旧模板中的自动底色");
            Check(version.Milestones.Count == 5 && schedule.Next(day, version).Kind == MilestoneKind.Art &&
                schedule.Next(day.AddDays(1), version).Title == "分支", "版本节点合并与排序");
            Check(version.Milestones.Any(m => m.Title == "提测" && m.Owner == "测试组" && m.Note == "下午"), "负责人和备注");
            var linked = new ProjectVersion(version.Name,version.Start,release,version.Milestones.Concat(new[] {
                new Milestone(day.AddDays(-1),"文档",MilestoneKind.Custom,version.Name),
                new Milestone(release.AddDays(1),"复盘",MilestoneKind.Custom,version.Name)
            }));
            Check(linked.NextStage(day.AddDays(-1)).Kind==MilestoneKind.Art &&
                linked.NextStage(day).Kind==MilestoneKind.Art &&
                linked.NextStage(day.AddDays(1)).Kind==MilestoneKind.Branch &&
                linked.NextStage(release).Kind==MilestoneKind.Release &&
                linked.NextStage(release.AddDays(1))==null, "版本倒计时只看版本表，跳过关联事项");
            var holiday = schedule.Day(new DateTime(2027, 1, 1));
            Check(holiday.IsOverride && holiday.IsWorkday && holiday.Badge == "班" && holiday.Name == "值班",
                "公司补班覆盖官方节假日");
            Check(schedule.Workdays(version.Start, release) == 30, "覆盖后重新计算");
            Check(schedule.Day(new DateTime(2027, 1, 11)).Badge == "休", "自定义休息日");

            Fixture(path, (versions, tasks, days) => tasks.Append(Input(6, 44905, "检查日期")), true);
            var mac = ExcelScheduleReader.Load(path);
            Check(mac.Versions.Count == 0 && mac.Milestones.Single().Date == version.Start, "1904 日期系统");
            Check(schedule.Milestones.Count == 7, "旧快照独立");
        }

        private static void TestVersionHeaders(string path)
        {
            Fixture(path, (versions, tasks, days) =>
            {
                versions.ReplaceChild(Input(5, "版本名称", "开始日期", "美术截止", "切分支", "开灰度", "正式上线"),
                    versions.GetFirstChild<Row>());
                versions.Append(Input(6, "示例 1.0", "2026-12-11", "2027-01-08", "2027-01-13",
                    "2027-01-18", "2027-01-22"));
            });
            var version = ExcelScheduleReader.Load(path).Versions.Single();
            Check(version.TotalDays == 42, "六列版本排期");
            Check(version.Milestones.Select(m => m.Title).SequenceEqual(new[] { "美术", "分支", "灰度", "正式" })
                && version.Milestones.Select(m => m.Kind).SequenceEqual(new[] { MilestoneKind.Art,
                    MilestoneKind.Branch, MilestoneKind.Preview, MilestoneKind.Release }), "新表头映射原节点名称及类别");

            Fixture(path, (versions, tasks, days) =>
            {
                versions.ReplaceChild(Input(5, "版本名称", "开始日期", "美术", "分支", "灰度", "正式",
                    "旧版计数", "备注", "计划工作日"), versions.GetFirstChild<Row>());
                versions.Append(Input(6, "示例 2.0", "2028-01-20", "2028-02-18", "2028-02-22",
                    "2028-02-24", "2028-03-02", -1, "示例备注", 99));
                versions.Append(Input(7, null, null, null, null, null, null, "无效", "仅含旧字段", -1));
            });
            var schedule = ExcelScheduleReader.Load(path);
            var candidate = schedule.Versions.Single();
            Check(schedule.IsEstimated(candidate.Start, candidate.Release)
                && schedule.Workdays(candidate.Start, candidate.Release) == 30,
                "忽略旧表额外字段");
        }

        private static void TestHolidayPeriods(string path)
        {
            var empty = Schedule.Empty;
            var newYear = empty.NextHoliday(new DateTime(2026, 12, 15, 15, 0, 0));
            Check(newYear.Name == "元旦" && newYear.Start == new DateTime(2027, 1, 1)
                && newYear.End == new DateTime(2027, 1, 3), "跨年查假期，不把普通周末作为假期");
            var spring = empty.NextHoliday(newYear.Start);
            Check(spring.Name == "春节" && spring.Start == new DateTime(2027, 2, 5)
                && spring.End == new DateTime(2027, 2, 13), "假期首日跳过整个假期及补班日");
            Check(empty.NextHoliday(newYear.Start.AddDays(1)).Start == spring.Start
                && empty.NextHoliday(newYear.End).Start == spring.Start, "假期中间及最后一天");
            Check(empty.NextHoliday(new DateTime(2027, 10, 7)) == null, "没有后续假期时返回空");

            Fixture(path, (versions, tasks, days) =>
            {
                days.Append(Input(6, "2027-01-01", "上班"));
                days.Append(Input(7, "2027-02-10", "上班", "值班"));
                days.Append(Input(8, "2028-03-08", "休息", "公司年假"));
                days.Append(Input(9, "2028-03-09", "休息"));
                days.Append(Input(10, "2028-03-11", "上班"));
                days.Append(Input(11, "2028-03-13", "休息"));
            });
            var schedule = ExcelScheduleReader.Load(path);
            Check(schedule.NextHoliday(newYear.Start).Start == newYear.Start.AddDays(1), "公司上班覆盖放假首日");
            Check(schedule.NextHoliday(newYear.End).End == new DateTime(2027, 2, 9)
                && schedule.NextHoliday(spring.Start).Start == new DateTime(2027, 2, 11), "公司值班分隔假期");
            var company = schedule.NextHoliday(new DateTime(2028, 1, 1));
            Check(company.Start == new DateTime(2028, 3, 8) && company.End == new DateTime(2028, 3, 9)
                && company.Name == "公司年假", "自定义连续假期");
            var single = schedule.NextHoliday(company.End);
            Check(single.Name == "公司休假" && single.Start == new DateTime(2028, 3, 13)
                && single.End == single.Start && schedule.NextHoliday(single.Start) == null, "未命名公司休息日");
        }

        private static void AddBackgroundHeader(SheetData tasks)
        {
            var fields = Input(5, "日期", "节点名称", "所属版本", "负责人", "备注", "日期底色", null, "填写提示");
            tasks.ReplaceChild(fields, tasks.GetFirstChild<Row>());
        }

        private static void TestBackgrounds(string path)
        {
            string[] colors = { "橙色", "蓝色", "青色", "红色", "紫色", "绿色", "粉色", "黄色", "无底色" };
            Fixture(path, (versions, tasks, days) =>
            {
                AddBackgroundHeader(tasks);
                for (int i = 0; i < colors.Length; i++)
                    tasks.Append(Input((uint)(i + 6), 46366 + i, null, null, null, null, colors[i]));
                tasks.Append(Input(15, 46375, "提测", "1.20", "测试组", "下午", "紫色"));
                tasks.Append(Input(16, 46375, "周会", null, null, null, "#ff02Db"));
                tasks.Append(Input(17, 46375, "聚餐"));
                tasks.Append(Input(18, 46376, "评审", null, null, null, "红色"));
                tasks.Append(Input(19, 46376, null, null, null, null, "无底色"));
                tasks.Append(Input(20, null, null, null, null, null, null, null, "表外提示"));
            });
            var schedule = ExcelScheduleReader.Load(path);
            var start = new DateTime(2026, 12, 10, 9, 0, 0);
            for (int i = 0; i < colors.Length; i++)
                Check(schedule.Background(start.AddDays(i)) == colors[i], "日期底色 " + colors[i]);
            Check(schedule.Milestones.Count == 4 && schedule.Next(start).Title == "提测", "独立底色不生成节点");
            Check(schedule.Background(start.AddDays(9)) == "#FF02DB" && schedule.On(start.AddDays(9)).Count == 3,
                "同日最后一个非空底色覆盖并保留节点");
            Check(schedule.Background(start.AddDays(10)) == "无底色" && schedule.Background(start.AddDays(11)) == "",
                "无底色与未设置区分");
            Check(schedule.Workdays(start, start.AddDays(7)) == 5, "日期底色不影响工作日");
        }

        private static void TestErrors(string path)
        {
            void Invalid(Action<SheetData, SheetData, SheetData> input, string sheet, int row, string detail)
            {
                Fixture(path, input);
                try { ExcelScheduleReader.Load(path); }
                catch (InvalidDataException e)
                {
                    Check(e.Message.Contains(sheet) && e.Message.Contains("第 " + row + " 行") &&
                        e.Message.Contains(detail), "输入错误定位 " + e.Message);
                    return;
                }
                throw new InvalidOperationException("未发现错误 " + detail);
            }

            Invalid((v, t, d) => v.Append(Input(9, "A", "2026-01-01")), "版本排期", 9, "正式");
            Invalid((v, t, d) => t.Append(Input(7, "2027-02-29", "评审")), "其他节点", 7, "日期无效");
            Invalid((v, t, d) => t.Append(Input(7, "2027-01-08Tbad", "评审")), "其他节点", 7, "日期无效");
            Invalid((v, t, d) => d.Append(Input(12, "2027-01-01", "出差")), "休假调班", 12, "类型");
            Invalid((v, t, d) => d.Append(Input(6, "2027-01-02", "休息"), Input(8, "2027-01-02", "上班")),
                "休假调班", 8, "一次");
            Invalid((v, t, d) => t.GetFirstChild<Row>().Elements<Cell>().Last().Remove(),
                "其他节点", 5, "备注");
            Invalid((v, t, d) => v.Append(Input(6, "A", 46366, null, null, null, 46365)),
                "版本排期", 6, "早于");
            void InvalidBackground(string message, params object[] values) => Invalid((v, t, d) =>
            {
                AddBackgroundHeader(t);
                t.Append(Input(10, values));
            }, "其他节点", 10, message);
            InvalidBackground("日期底色", 46366, null, null, null, null, "玫瑰红");
            InvalidBackground("日期底色", 46366, "提测", null, null, null, "#ABCDGH");
            InvalidBackground("日期底色", 46366, "提测", null, null, null, "#ABC");
            InvalidBackground("节点名称", 46366, null, "1.20", null, null, "青色");
            InvalidBackground("节点名称", 46366, null, null, "测试组", null, "青色");
            InvalidBackground("节点名称", 46366, null, null, null, "备注", "青色");
            InvalidBackground("日期", null, null, null, null, null, "青色");
        }

        private static Row Input(uint index, params object[] values)
        {
            var row = new Row { RowIndex = index };
            for (int i = 0; i < values.Length; i++)
            {
                if (values[i] == null) continue;
                var cell = new Cell { CellReference = ((char)('B' + i)).ToString() + index };
                if (values[i] is string value)
                {
                    cell.DataType = CellValues.InlineString;
                    cell.InlineString = new InlineString(new Text(value));
                }
                else cell.CellValue = new CellValue(Convert.ToString(values[i], CultureInfo.InvariantCulture));
                row.Append(cell);
            }
            return row;
        }

        private static void Fixture(string path, Action<SheetData, SheetData, SheetData> populate, bool date1904 = false)
        {
            using (var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite,
                FileShare.ReadWrite | FileShare.Delete))
            using (var doc = SpreadsheetDocument.Create(file, SpreadsheetDocumentType.Workbook))
            {
                var book = doc.AddWorkbookPart();
                var sheets = new Sheets();
                book.Workbook = new Workbook(new WorkbookProperties { Date1904 = date1904 }, sheets);
                SheetData Table(string name, params string[] fields)
                {
                    var part = book.AddNewPart<WorksheetPart>();
                    var table = new SheetData(Input(5, fields));
                    part.Worksheet = new Worksheet(table);
                    sheets.Append(new Sheet { Name = name, SheetId = (uint)sheets.ChildElements.Count + 1U,
                        Id = book.GetIdOfPart(part) });
                    return table;
                }
                populate(Table("版本排期", "版本名称", "开始日期", "美术", "分支", "灰度", "正式", "旧版计数", "备注"),
                    Table("其他节点", "日期", "节点名称", "所属版本", "负责人", "备注"),
                    Table("休假调班", "日期", "类型", "名称"));
            }
        }
    }
}
