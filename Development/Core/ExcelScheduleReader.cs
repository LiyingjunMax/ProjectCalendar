using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace ProjectCalendar.Core
{
    public enum WorkbookKind { Team, Personal }

    public sealed class ExcelScheduleReader
    {
        private readonly WorkbookPart workbook;
        private readonly string[] sharedStrings;
        private readonly bool date1904;
        private const int HeaderRow = 5;
        private const string TeamNodes = "自定义节点", PersonalNodes = "其他节点";
        private static readonly string[] BackgroundColors =
            { "橙色", "蓝色", "青色", "红色", "紫色", "绿色", "粉色", "黄色", "无底色" };
        private static readonly Dictionary<string, string> StageHeaders = new Dictionary<string, string>
        {
            { "美术截止", "美术" }, { "切分支", "分支" }, { "开灰度", "灰度" }, { "正式上线", "正式" }
        };

        // The original three-sheet file is only used for migration and compatibility.
        public static Schedule Load(string path) => ReadFile(path, null);

        public static Schedule Load(string path, WorkbookKind kind)
        {
            if (kind != WorkbookKind.Team && kind != WorkbookKind.Personal)
                throw new ArgumentOutOfRangeException(nameof(kind), "请选择团队排期或个人节点。");
            return ReadFile(path, kind);
        }

        private static Schedule ReadFile(string path, WorkbookKind? kind)
        {
            // Take a short-lived snapshot. Excel can save by renaming a new file over the old one.
            using (var snapshot = new MemoryStream())
            {
                using (var source = new FileStream(path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                    source.CopyTo(snapshot);
                snapshot.Position = 0;
                try
                {
                    using (var document = SpreadsheetDocument.Open(snapshot, false))
                    {
                        var reader = new ExcelScheduleReader(document.WorkbookPart, kind);
                        if (kind == WorkbookKind.Team) return reader.ReadTeam();
                        if (kind == WorkbookKind.Personal) return reader.ReadPersonal();
                        return Schedule.Merge(reader.ReadTeam(), reader.ReadPersonal());
                    }
                }
                catch (InvalidDataException) { throw; }
                catch (Exception e) when (e is OpenXmlPackageException || e is FileFormatException ||
                    e is System.Xml.XmlException || e is FormatException || e is ArgumentException)
                {
                    throw new InvalidDataException("无法读取排期表，请确认工作簿为未加密的 .xlsx 文件且已保存完整。", e);
                }
            }
        }

        private ExcelScheduleReader(WorkbookPart part, WorkbookKind? kind)
        {
            if (part?.Workbook?.Sheets == null)
                throw new InvalidDataException("排期表中找不到工作表。");
            workbook = part;
            if (kind.HasValue) CheckSheets(kind.Value);
            date1904 = part.Workbook.WorkbookProperties?.Date1904?.Value ?? false;
            sharedStrings = part.SharedStringTablePart?.SharedStringTable?
                .Elements<SharedStringItem>().Select(RichText).ToArray() ?? Array.Empty<string>();
        }

        private void CheckSheets(WorkbookKind kind)
        {
            // Hidden tabs count too. Check the complete set before reading any cells
            // so a misplaced personal worksheet cannot be mistaken for a team file.
            var names = workbook.Workbook.Sheets.Elements<Sheet>().Select(s => s.Name?.Value?.Trim()).ToList();
            bool hasTeam = names.Contains("版本排期") || names.Contains("休假调班") || names.Contains(TeamNodes);
            bool hasPersonal = names.Contains(PersonalNodes);
            if (hasTeam && hasPersonal)
                throw new InvalidDataException("工作簿混合了团队排期和个人节点。请将「版本排期」「休假调班」和可选的「自定义节点」放在团队排期表，将「其他节点」单独放在个人节点表。");
            if (kind == WorkbookKind.Team && hasPersonal)
                throw new InvalidDataException("选到了个人节点表「其他节点」。请选择含「版本排期」和「休假调班」的团队排期表。");
            if (kind == WorkbookKind.Personal && hasTeam)
                throw new InvalidDataException("选到了团队排期表。请选择含「其他节点」的个人节点表。");

            string[] required = kind == WorkbookKind.Team ? new[] { "版本排期", "休假调班" } : new[] { PersonalNodes };
            var missing = required.Where(name => !names.Contains(name)).ToList();
            if (missing.Count > 0)
                throw new InvalidDataException("缺少工作表「" + string.Join("」「", missing) + "」，请核对工作表名称。");
            foreach (var name in required.Concat(new[] { TeamNodes }))
                if (names.Count(n => n == name) > 1)
                    throw new InvalidDataException("工作表「" + name + "」重复，请只保留一个同名工作表。");
        }

        private Schedule ReadPersonal()
        {
            var milestones = new List<Milestone>();
            var backgrounds = new Dictionary<DateTime, string>();
            ReadNodes(MilestoneKind.Custom, milestones, backgrounds);
            return new Schedule(new List<ProjectVersion>(), milestones, new Dictionary<DateTime, DayInfo>(), backgrounds);
        }

        private void ReadNodes(MilestoneKind kind, List<Milestone> milestones, Dictionary<DateTime, string> backgrounds)
        {
            string sheet = kind == MilestoneKind.Team ? TeamNodes : PersonalNodes;
            foreach (var row in Rows(sheet, "日期", "节点名称", "所属版本", "负责人", "备注"))
            {
                var date = row.Date("日期");
                string color = row["日期底色"];
                if (color.Length > 0)
                {
                    bool isHex = color.Length == 7 && color[0] == '#' && color.Skip(1).All(Uri.IsHexDigit);
                    if (!isHex && !BackgroundColors.Contains(color))
                        throw row.Error("日期底色请使用下拉选项或 #RRGGBB 颜色值，例如 #3478FF。");
                    // Last explicit value wins. A date and color alone are not an event.
                    backgrounds[date] = isHex ? color.ToUpperInvariant() : color;
                    if (row.Values.Count == 2) continue;
                }
                milestones.Add(new Milestone(date, row.Required("节点名称"),
                    kind, row["所属版本"], row["负责人"], row["备注"]));
            }
        }

        private Schedule ReadTeam()
        {
            var versions = new List<ProjectVersion>();
            var milestones = new List<Milestone>();
            var overrides = new Dictionary<DateTime, DayInfo>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var row in Rows("版本排期", "版本名称", "开始日期", "美术", "分支", "灰度", "正式"))
            {
                string name = row.Required("版本名称");
                if (!names.Add(name))
                    throw row.Error("版本名称「" + name + "」重复，请使用不同的版本名称。");
                var start = row.Date("开始日期");
                var release = row.Date("正式");
                if (release < start) throw row.Error("正式日期早于开始日期。");
                var stages = new List<Milestone>();
                void AddStage(string title, MilestoneKind kind)
                {
                    if (row[title].Length != 0)
                        stages.Add(new Milestone(row.Date(title), title, kind, name));
                }
                AddStage("美术", MilestoneKind.Art);
                AddStage("分支", MilestoneKind.Branch);
                AddStage("灰度", MilestoneKind.Preview);
                stages.Add(new Milestone(release, "正式", MilestoneKind.Release, name));
                milestones.AddRange(stages);
                versions.Add(new ProjectVersion(name, start, release, stages));
            }

            foreach (var row in Rows("休假调班", "日期", "类型", "名称"))
            {
                var date = row.Date("日期");
                if (overrides.ContainsKey(date)) throw row.Error("同一天只能填写一次休假调班。");
                string type = row.Required("类型");
                if (type != "上班" && type != "休息") throw row.Error("类型请填写「上班」或「休息」。");
                overrides.Add(date, new DayInfo(type == "上班", row["名称"], isOverride: true));
            }
            var backgrounds = new Dictionary<DateTime, string>();
            // Existing team workbooks have just the versions and work calendar sheets.
            if (FindSheet(TeamNodes) != null) ReadNodes(MilestoneKind.Team, milestones, backgrounds);
            return new Schedule(versions, milestones, overrides, teamBackgrounds: backgrounds);
        }

        private Sheet FindSheet(string name) =>
            workbook.Workbook.Sheets.Elements<Sheet>().FirstOrDefault(s => s.Name?.Value?.Trim() == name);

        private IEnumerable<Record> Rows(string sheetName, params string[] fields)
        {
            var sheet = FindSheet(sheetName);
            if (sheet?.Id == null || !workbook.TryGetPartById(sheet.Id.Value, out var part)
                || !(part is WorksheetPart worksheet))
                throw new InvalidDataException("排期表缺少工作表「" + sheetName + "」。");
            var data = worksheet.Worksheet.GetFirstChild<SheetData>();
            var rows = data?.Elements<Row>() ?? Enumerable.Empty<Row>();
            var header = rows.FirstOrDefault(r => r.RowIndex?.Value == HeaderRow);
            if (header == null) throw new InvalidDataException($"「{sheetName}」第 {HeaderRow} 行缺少表头。");

            // Match by header so users can rearrange columns. Side notes and styled empty
            // cells are not part of the input and cannot create a phantom event.
            var columns = new Dictionary<string, string>();
            var headerRecord = new Record(sheetName, HeaderRow, date1904);
            foreach (var cell in header.Elements<Cell>())
            {
                string title = Value(cell, headerRecord);
                if (sheetName == "版本排期" && StageHeaders.TryGetValue(title, out string stage))
                    title = stage;
                bool optional = (sheetName == PersonalNodes || sheetName == TeamNodes) && title == "日期底色";
                if (!optional && !fields.Contains(title)) continue;
                if (columns.ContainsValue(title)) throw headerRecord.Error("表头「" + title + "」重复。");
                columns.Add(Column(cell), title);
            }
            // Legacy personal rows keep the owner in their saved completion key.
            // New personal sheets omit the column. Team nodes still require it.
            string missing = fields.FirstOrDefault(f => !columns.ContainsValue(f) &&
                !(sheetName == PersonalNodes && f == "负责人"));
            if (missing != null) throw headerRecord.Error("缺少表头「" + missing + "」。");

            foreach (var row in rows)
            {
                if (row.RowIndex == null || row.RowIndex.Value <= HeaderRow) continue;
                var item = new Record(sheetName, row.RowIndex.Value, date1904);
                foreach (var cell in row.Elements<Cell>())
                {
                    if (!columns.TryGetValue(Column(cell), out string key)) continue;
                    string value = Value(cell, item);
                    if (value.Length == 0) continue;
                    item.Values[key] = value;
                    if (cell.DataType == null || cell.DataType.Value == CellValues.Number)
                        item.Numeric.Add(key);
                }
                if (item.Values.Count > 0) yield return item;
            }
        }

        private static string Column(Cell cell)
        {
            string address = cell.CellReference?.Value ?? "";
            int len = 0;
            while (len < address.Length && char.IsLetter(address[len])) len++;
            return address.Substring(0, len);
        }

        private static string RichText(OpenXmlElement container)
        {
            // Do not append Excel's phonetic guides to Chinese titles.
            return container?.GetFirstChild<Text>()?.Text ??
                (container == null ? "" : string.Concat(container.Elements<Run>().Select(r => r.InnerText)));
        }

        private string Value(Cell cell, Record row)
        {
            string value = cell.CellValue?.Text ?? "";
            switch (cell.DataType?.Value)
            {
                case CellValues.SharedString:
                    if (!int.TryParse(value, out int index) || index < 0 || index >= sharedStrings.Length)
                        throw row.Error(cell.CellReference + " 的文本索引无效，请重新保存工作簿。");
                    return sharedStrings[index].Trim();
                case CellValues.InlineString:
                    return RichText(cell.InlineString).Trim();
                case CellValues.Error:
                    throw row.Error(cell.CellReference + " 有 Excel 错误 " + value + "。");
                default:
                    if (cell.CellFormula != null && cell.CellValue == null)
                        throw row.Error(cell.CellReference + " 的公式没有结果，请在 Excel 中重新计算并保存。");
                    return value.Trim();
            }
        }

        private sealed class Record
        {
            internal readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            internal readonly HashSet<string> Numeric = new HashSet<string>();
            private readonly string location;
            private readonly bool date1904;
            private static readonly string[] DateFormats =
                { "yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "yyyy年M月d日", "yyyyMMdd" };

            internal Record(string sheet, uint row, bool date1904)
            {
                location = $"「{sheet}」第 {row} 行";
                this.date1904 = date1904;
            }

            internal InvalidDataException Error(string message) => new InvalidDataException(location + "，" + message);
            internal string this[string key] => Values.TryGetValue(key, out string value) ? value : "";
            internal string Required(string key) => Values.TryGetValue(key, out string value)
                ? value : throw Error("请填写「" + key + "」。");

            internal DateTime Date(string key)
            {
                string value = Required(key);
                if (DateTime.TryParseExact(value, DateFormats, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out DateTime parsed) && parsed.Year >= 1900)
                    return parsed;
                // ISO cells may carry a time and offset. Preserve the written calendar day.
                if (value.Length > 10 && value[10] == 'T' &&
                    DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal,
                        out DateTimeOffset timestamp) && timestamp.Year >= 1900)
                    return timestamp.Date;
                if (Numeric.Contains(key) && double.TryParse(value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double serial))
                {
                    serial = Math.Floor(serial);
                    // Standard Excel includes the fictitious 1900-02-29, serial 60.
                    if (date1904 && serial >= 0) serial += 1462;
                    if (serial >= 1 && serial != 60 && serial < 2958466)
                        return DateTime.FromOADate(serial < 60 ? serial + 1 : serial);
                }
                throw Error("「" + key + "」日期无效，请使用 Excel 日期或 yyyy-MM-dd 格式。");
            }
        }
    }
}
