using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectCalendar.Core
{
    public sealed class Holiday
    {
        public DateTime Start { get; }
        public DateTime End { get; }
        public int Length => (End - Start).Days + 1;
        public string Name { get; }

        internal Holiday(DateTime start, DateTime end, string name)
        {
            Start = start;
            End = end;
            Name = name;
        }
    }

    public sealed class DayInfo
    {
        public bool IsWorkday { get; }
        public bool IsOverride { get; }
        public bool IsEstimated { get; }
        public string Name { get; }
        public string Badge { get; }

        internal DayInfo(bool workday, string name = "", bool isOverride = false,
            bool isEstimated = false, bool special = true)
        {
            IsWorkday = workday;
            IsOverride = isOverride;
            IsEstimated = isEstimated;
            Name = name;
            Badge = special ? (workday ? "班" : "休") : "";
        }
    }

    internal sealed class WorkCalendar
    {
        private const int FirstYear = 2026;
        private const int LastYear = 2027;
        private static readonly Dictionary<DateTime, DayInfo> Official = OfficialSchedule();
        private readonly Dictionary<DateTime, DayInfo> exceptions;
        private readonly List<Holiday> holidays;

        internal WorkCalendar(Dictionary<DateTime, DayInfo> overrides)
        {
            exceptions = new Dictionary<DateTime, DayInfo>(Official);
            foreach (var item in overrides)
                exceptions[item.Key] = item.Value;
            holidays = HolidayPeriods().ToList();
        }

        // Build periods from explicit rest days only. An ordinary weekend cannot start
        // or extend one, and a company workday can shorten or split a national holiday.
        private IEnumerable<Holiday> HolidayPeriods()
        {
            var dates = exceptions.Where(pair => !pair.Value.IsWorkday)
                .Select(pair => pair.Key).OrderBy(date => date).ToArray();
            int i = 0;
            while (i < dates.Length)
            {
                DateTime start = dates[i];
                string name = "";
                do
                {
                    var date = dates[i++];
                    if (name == "") name = exceptions[date].Name;
                    if (name == "" && Official.TryGetValue(date, out var official) && !official.IsWorkday)
                        name = official.Name;
                }
                while (i < dates.Length && (dates[i] - dates[i - 1]).Days == 1);
                yield return new Holiday(start, dates[i - 1], name == "" ? "公司休假" : name);
            }
        }

        internal Holiday NextHoliday(DateTime today) => holidays.FirstOrDefault(h => h.Start > today);

        private static bool IsWeekday(DateTime date) =>
            date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday;

        internal DayInfo Day(DateTime date)
        {
            if (exceptions.TryGetValue(date, out var rule))
                return rule;
            return new DayInfo(IsWeekday(date), isEstimated: date.Year < FirstYear || date.Year > LastYear,
                special: false);
        }

        // Half-open interval [start, end). Count complete weeks in bulk so even a mistyped
        // distant date cannot turn a refresh into a loop over millions of days.
        internal int Workdays(DateTime start, DateTime end)
        {
            int days = (end - start).Days;
            if (days <= 0) return 0;
            int total = days / 7 * 5;
            for (int i = 0; i < days % 7; i++)
                if (IsWeekday(start.AddDays(i))) total++;
            foreach (var item in exceptions)
                if (item.Key >= start && item.Key < end && item.Value.IsWorkday != IsWeekday(item.Key))
                    total += item.Value.IsWorkday ? 1 : -1;
            return total;
        }

        internal bool IsEstimated(DateTime start, DateTime end)
        {
            if (end <= start) return false;
            var last = end.AddDays(-1);
            while (start <= last && start.Year < FirstYear)
            {
                if (!exceptions.ContainsKey(start)) return true;
                start = start.AddDays(1);
            }
            while (start <= last && last.Year > LastYear)
            {
                if (!exceptions.ContainsKey(last)) return true;
                last = last.AddDays(-1);
            }
            return false;
        }

        private static Dictionary<DateTime, DayInfo> OfficialSchedule()
        {
            var days = new Dictionary<DateTime, DayInfo>();
            void Holiday(int year, int month, int first, int last, string name)
            {
                for (int day = first; day <= last; day++)
                    days.Add(new DateTime(year, month, day), new DayInfo(false, name));
            }
            void Work(int year, int month, int day, string name) =>
                days.Add(new DateTime(year, month, day), new DayInfo(true, name + "补班"));

            // 国务院办公厅关于2026年部分节假日安排的通知
            // https://www.beijing.gov.cn/cs/gncs/zcwj/202603/t20260327_4568275.html
            Holiday(2026, 1, 1, 3, "元旦");
            Work(2026, 1, 4, "元旦");
            Holiday(2026, 2, 15, 23, "春节");
            Work(2026, 2, 14, "春节");
            Work(2026, 2, 28, "春节");
            Holiday(2026, 4, 4, 6, "清明节");
            Holiday(2026, 5, 1, 5, "劳动节");
            Work(2026, 5, 9, "劳动节");
            Holiday(2026, 6, 19, 21, "端午节");
            Holiday(2026, 9, 25, 27, "中秋节");
            Holiday(2026, 10, 1, 7, "国庆节");
            Work(2026, 9, 20, "国庆节");
            Work(2026, 10, 10, "国庆节");

            // 国务院办公厅关于2027年部分节假日安排的通知
            // https://www.dxh.gov.cn/ZWGK/zc_zwgk/ZFWJ/TZGG/202611/t20261106_2875104.shtml
            Holiday(2027, 1, 1, 3, "元旦");
            Holiday(2027, 2, 5, 13, "春节");
            Work(2027, 1, 31, "春节");
            Work(2027, 2, 14, "春节");
            Holiday(2027, 4, 3, 5, "清明节");
            Holiday(2027, 5, 1, 5, "劳动节");
            Work(2027, 5, 8, "劳动节");
            Holiday(2027, 6, 9, 9, "端午节");
            Holiday(2027, 9, 15, 15, "中秋节");
            Holiday(2027, 10, 1, 7, "国庆节");
            Work(2027, 9, 26, "国庆节");
            Work(2027, 10, 9, "国庆节");
            return days;
        }
    }
}
