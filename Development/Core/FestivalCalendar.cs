using System;
using System.Globalization;

namespace ProjectCalendar.Core
{
    // Labels only. Holiday periods and actual workdays are resolved by WorkCalendar.
    public static class FestivalCalendar
    {
        private static readonly ChineseLunisolarCalendar Lunar = new ChineseLunisolarCalendar();

        public static string Name(DateTime date)
        {
            // A date cell has room for one label. Prefer the traditional festival.
            string lunar = LunarFestival(date.Date);
            if (lunar != "") return lunar;

            switch (date.Month * 100 + date.Day)
            {
                case 101: return "元旦";
                case 214: return "情人节";
                case 308: return "妇女节";
                case 312: return "植树节";
                case 401: return "愚人节";
                case 501: return "劳动节";
                case 504: return "青年节";
                case 601: return "儿童节";
                case 701: return "建党节";
                case 801: return "建军节";
                case 910: return "教师节";
                case 1001: return "国庆节";
                case 1224: return "平安夜";
                case 1225: return "圣诞节";
            }
            if (date.DayOfWeek == DayOfWeek.Sunday)
            {
                if (date.Month == 5 && date.Day >= 8 && date.Day <= 14) return "母亲节";
                if (date.Month == 6 && date.Day >= 15 && date.Day <= 21) return "父亲节";
            }
            return SolarTerm(date);
        }

        // https://www.beijing.gov.cn/tsbj/zjhd/202010/t20201022_2117746.html
        private static string LunarFestival(DateTime date)
        {
            if (date < Lunar.MinSupportedDateTime || date > Lunar.MaxSupportedDateTime) return "";
            int year = Lunar.GetYear(date);
            if (Lunar.GetDayOfYear(date) == Lunar.GetDaysInYear(year)) return "除夕";
            int month = Lunar.GetMonth(date);
            int leap = Lunar.GetLeapMonth(year);
            if (month == leap) return "";
            if (leap > 0 && month > leap) month--;
            switch (month * 100 + Lunar.GetDayOfMonth(date))
            {
                case 101: return "春节";
                case 115: return "元宵节";
                case 202: return "龙抬头";
                case 303: return "上巳节";
                case 505: return "端午节";
                case 707: return "七夕节";
                case 715: return "中元节";
                case 815: return "中秋节";
                case 909: return "重阳节";
                case 1001: return "寒衣节";
                case 1015: return "下元节";
                case 1208: return "腊八节";
                case 1223: return "北小年";
                case 1224: return "南小年";
                default: return "";
            }
        }

        internal static string SolarTerm(DateTime date)
        {
            int row = date.Year - FirstYear;
            if (row < 0 || row >= TermDays.GetLength(0)) return "";
            int index = (date.Month - 1) * 2 + (date.Day >= 15 ? 1 : 0);
            return TermDays[row, index] == date.Day ? Terms[index] : "";
        }

        private static readonly string[] Terms =
        {
            "小寒", "大寒", "立春", "雨水", "惊蛰", "春分", "清明节", "谷雨", "立夏", "小满", "芒种", "夏至",
            "小暑", "大暑", "立秋", "处暑", "白露", "秋分", "寒露", "霜降", "立冬", "小雪", "大雪", "冬至"
        };

        // 香港天文台《公历与农历日期对照表》，按北京时间列出每个月两个节气的日期。
        // https://www.hko.gov.hk/tc/gts/time/calendar/pdf/files/{year}.pdf
        private const int FirstYear = 2020;
        private static readonly byte[,] TermDays =
        {
            { 6, 20, 4, 19, 5, 20, 4, 19, 5, 20, 5, 21, 6, 22, 7, 22, 7, 22, 8, 23, 7, 22, 7, 21 }, // 2020
            { 5, 20, 3, 18, 5, 20, 4, 20, 5, 21, 5, 21, 7, 22, 7, 23, 7, 23, 8, 23, 7, 22, 7, 21 }, // 2021
            { 5, 20, 4, 19, 5, 20, 5, 20, 5, 21, 6, 21, 7, 23, 7, 23, 7, 23, 8, 23, 7, 22, 7, 22 }, // 2022
            { 5, 20, 4, 19, 6, 21, 5, 20, 6, 21, 6, 21, 7, 23, 8, 23, 8, 23, 8, 24, 8, 22, 7, 22 }, // 2023
            { 6, 20, 4, 19, 5, 20, 4, 19, 5, 20, 5, 21, 6, 22, 7, 22, 7, 22, 8, 23, 7, 22, 6, 21 }, // 2024
            { 5, 20, 3, 18, 5, 20, 4, 20, 5, 21, 5, 21, 7, 22, 7, 23, 7, 23, 8, 23, 7, 22, 7, 21 }, // 2025
            { 5, 20, 4, 18, 5, 20, 5, 20, 5, 21, 5, 21, 7, 23, 7, 23, 7, 23, 8, 23, 7, 22, 7, 22 }, // 2026
            { 5, 20, 4, 19, 6, 21, 5, 20, 6, 21, 6, 21, 7, 23, 8, 23, 8, 23, 8, 23, 7, 22, 7, 22 }, // 2027
            { 6, 20, 4, 19, 5, 20, 4, 19, 5, 20, 5, 21, 6, 22, 7, 22, 7, 22, 8, 23, 7, 22, 6, 21 }, // 2028
            { 5, 20, 3, 18, 5, 20, 4, 20, 5, 21, 5, 21, 7, 22, 7, 23, 7, 23, 8, 23, 7, 22, 7, 21 }, // 2029
            { 5, 20, 4, 18, 5, 20, 5, 20, 5, 21, 5, 21, 7, 23, 7, 23, 7, 23, 8, 23, 7, 22, 7, 22 }, // 2030
            { 5, 20, 4, 19, 6, 21, 5, 20, 6, 21, 6, 21, 7, 23, 8, 23, 8, 23, 8, 23, 7, 22, 7, 22 }, // 2031
            { 6, 20, 4, 19, 5, 20, 4, 19, 5, 20, 5, 21, 6, 22, 7, 22, 7, 22, 8, 23, 7, 22, 6, 21 }, // 2032
            { 5, 20, 3, 18, 5, 20, 4, 20, 5, 21, 5, 21, 7, 22, 7, 23, 7, 23, 8, 23, 7, 22, 7, 21 }, // 2033
            { 5, 20, 4, 18, 5, 20, 5, 20, 5, 21, 5, 21, 7, 23, 7, 23, 7, 23, 8, 23, 7, 22, 7, 22 }, // 2034
            { 5, 20, 4, 19, 6, 21, 5, 20, 5, 21, 6, 21, 7, 23, 7, 23, 8, 23, 8, 23, 7, 22, 7, 22 }, // 2035
            { 6, 20, 4, 19, 5, 20, 4, 19, 5, 20, 5, 21, 6, 22, 7, 22, 7, 22, 8, 23, 7, 22, 6, 21 }, // 2036
            { 5, 20, 3, 18, 5, 20, 4, 20, 5, 21, 5, 21, 7, 22, 7, 23, 7, 23, 8, 23, 7, 22, 7, 21 }, // 2037
            { 5, 20, 4, 18, 5, 20, 5, 20, 5, 21, 5, 21, 7, 23, 7, 23, 7, 23, 8, 23, 7, 22, 7, 22 }, // 2038
            { 5, 20, 4, 19, 6, 21, 5, 20, 5, 21, 6, 21, 7, 23, 7, 23, 8, 23, 8, 23, 7, 22, 7, 22 }, // 2039
            { 6, 20, 4, 19, 5, 20, 4, 19, 5, 20, 5, 21, 6, 22, 7, 22, 7, 22, 8, 23, 7, 22, 6, 21 }, // 2040
        };
    }
}
