using System;
using System.Globalization;

namespace ProjectCalendar.Core
{
    public static class LunarCalendar
    {
        private static readonly ChineseLunisolarCalendar Calendar = new ChineseLunisolarCalendar();
        private static readonly string[] Months =
            { "正月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "十一月", "腊月" };
        private static readonly string[] Days =
        {
            "初一", "初二", "初三", "初四", "初五", "初六", "初七", "初八", "初九", "初十",
            "十一", "十二", "十三", "十四", "十五", "十六", "十七", "十八", "十九", "二十",
            "廿一", "廿二", "廿三", "廿四", "廿五", "廿六", "廿七", "廿八", "廿九", "三十"
        };

        public static string Full(DateTime date) => Format(date, false);
        public static string Short(DateTime date) => Format(date, true);

        private static string Format(DateTime date, bool compact)
        {
            if (date < Calendar.MinSupportedDateTime || date > Calendar.MaxSupportedDateTime)
                return "";
            int day = Calendar.GetDayOfMonth(date);
            if (compact && day != 1) return Days[day - 1];

            int month = Calendar.GetMonth(date);
            // .NET numbers months consecutively, treating a leap month as an additional month.
            int leap = Calendar.GetLeapMonth(Calendar.GetYear(date));
            string prefix = month == leap ? "闰" : "";
            if (leap != 0 && month >= leap) month--;
            return prefix + Months[month - 1] + (compact ? "" : Days[day - 1]);
        }
    }
}
